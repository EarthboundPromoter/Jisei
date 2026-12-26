using System;
using System.Collections.Generic;
using System.Linq;
using AgentEnums;
using CombatEnums;
using HarmonyLib;
using Jisei.Core;
using UnityEngine;
using Utils;

namespace Jisei
{
    /// <summary>Reads the board as it stands. Only what the game is showing: nobody who hasn't appeared yet, no
    /// numbers for a bar without numbers, no tile an enemy hasn't revealed.</summary>
    internal static class Board
    {
        private static readonly AccessTools.FieldRef<EnemyActionPreview, SpriteRenderer> OrderPicture =
            AccessTools.FieldRefAccess<EnemyActionPreview, SpriteRenderer>("attackOrderSpriteRenderer");
        private static readonly AccessTools.FieldRef<EnemyActionPreview, Sprite[]> OrderPictures =
            AccessTools.FieldRefAccess<EnemyActionPreview, Sprite[]>("attackOrderSprites");
        private static readonly AccessTools.FieldRef<CorruptedSoulBoss, GameObject> UpArrow =
            AccessTools.FieldRefAccess<CorruptedSoulBoss, GameObject>("moveUpPreview");
        private static readonly AccessTools.FieldRef<NobunagaBoss, List<Cell>> LitCells =
            AccessTools.FieldRefAccess<NobunagaBoss, List<Cell>>("vulnerableCells");
        private static readonly AccessTools.FieldRef<CorruptionAttackCombatTask, List<GameObject>> TaskWarnings =
            AccessTools.FieldRefAccess<CorruptionAttackCombatTask, List<GameObject>>("cellWarnings");
        private static readonly AccessTools.FieldRef<Bomb, Cell> BombCell = AccessTools.FieldRefAccess<Bomb, Cell>("cell");
        private static readonly AccessTools.FieldRef<Bomb, int> BombTurns = AccessTools.FieldRefAccess<Bomb, int>("nTurnsLeft");
        private static readonly AccessTools.FieldRef<Trap, bool> TrapArmed = AccessTools.FieldRefAccess<Trap, bool>("armed");
        private static readonly AccessTools.FieldRef<Trap, bool> TrapSprung = AccessTools.FieldRefAccess<Trap, bool>("alreadyTriggered");

        public static Room Room => CombatSceneManager.Instance == null ? null : CombatSceneManager.Instance.Room;

        /// <summary>The camp also counts as combat to the game.</summary>
        public static bool InFight =>
            CombatManager.Instance != null && CombatManager.Instance.CombatInProgress && Room is CombatRoom;

        public static bool TurnInProgress => CombatManager.Instance.TurnInProgress;

        // ---- places ----

        public static Cell[] Cells => Room.Grid.Cells;

        /// <summary>Counted from 1. A boss that floats over the board is in a cell of its own off the grid, so it is
        /// placed by where it is drawn.</summary>
        public static int Number(Cell cell, Vector3 position)
        {
            int index = cell == null ? -1 : Array.IndexOf(Cells, cell);
            return index >= 0 ? index + 1 : NumberAt(position);
        }

        public static int NumberAt(Vector3 position)
        {
            int nearest = 0;
            for (int i = 1; i < Cells.Length; i++)
                if (Mathf.Abs(Cells[i].transform.position.x - position.x) < Mathf.Abs(Cells[nearest].transform.position.x - position.x))
                    nearest = i;
            return nearest + 1;
        }

        public static int Number(Agent agent) => Number(agent.Cell, agent.transform.position);

        // ---- fighters ----

        public static Fighter Who(Agent agent) => Who(agent, Number(agent));

        public static Fighter Who(Agent agent, int cell) => new Fighter
        {
            Id = agent, Name = agent.Name, Cell = cell, IsPlayer = agent is Hero,
        };

        /// <summary>The game places an enemy a moment before it shows it.</summary>
        public static bool IsShown(Agent agent) =>
            agent != null && agent.AgentGraphics != null && agent.AgentGraphics.gameObject.activeSelf;

        /// <summary>Left to right. The boss that floats is not in the game's own list while it does. Any other boss
        /// missing from the list is off the stage.</summary>
        public static List<Enemy> Enemies()
        {
            var list = CombatManager.Instance.Enemies.Where(e => e != null && e.IsAlive && IsShown(e)).ToList();
            if (Room is BossRoom room && room.Boss is CorruptedSoulBoss && room.Boss.IsAlive && IsShown(room.Boss) && !list.Contains(room.Boss))
                list.Add(room.Boss);
            return list.OrderBy(Number).ToList();
        }

        /// <summary>From the player outward. At the same distance the one on the left goes first.</summary>
        public static List<Enemy> EnemiesNearestFirst()
        {
            int you = Number(Globals.Hero);
            return Enemies().OrderBy(e => System.Math.Abs(Number(e) - you)).ToList();
        }

        public static FighterState Read(Agent agent)
        {
            var stats = agent.AgentStats;
            var state = new FighterState
            {
                Who = Who(agent),
                FacingRight = agent.FacingDir == Dir.Right,
                Shield = stats.shield,
                Poisoned = stats.poison > 0,
                Cursed = stats.curse,
                Frozen = stats.ice > 1,     // the ice is gone from the screen on its last turn
            };
            if (agent is Boss boss) state.HealthPercent = BossHealth();
            else if (stats.maxHP > 0)
            {
                state.Health = stats.HP;
                state.MaxHealth = stats.maxHP;
            }
            if (agent is Enemy enemy) ReadEnemy(enemy, state);
            return state;
        }

        /// <summary>To the nearest twentieth, about as well as the bar can be read. Null while the bar is hidden.</summary>
        public static int? BossHealth()
        {
            if (!(Room is BossRoom room) || room.bossHealthBar == null || !room.bossHealthBar.gameObject.activeInHierarchy) return null;
            // Twins share the bar, which follows this one.
            if (room.Boss == null) return null;
            var stats = room.Boss.AgentStats;
            if (stats.maxHP <= 0 || stats.HP <= 0) return 0;
            return Mathf.Max(5, Mathf.RoundToInt(20f * stats.HP / stats.maxHP) * 5);
        }

        private static void ReadEnemy(Enemy enemy, FighterState state)
        {
            if (enemy.EliteType != EliteTypeEnum.None)
            {
                // "Heavy: cannot be moved." The icon stands for the word before the colon.
                var text = AgentEnumsUtils.EliteDescription(enemy.EliteType);
                int colon = text.IndexOfAny(new[] { ':', '\uff1a' });
                state.Traits.Add(colon > 0 ? text.Substring(0, colon) : text);
            }
            state.Above = Array.IndexOf(Cells, enemy.Cell) < 0;
            state.Armored = enemy is NobunagaBoss nobunaga && !LitCells(nobunaga).Contains(enemy.Cell);
            foreach (var tile in enemy.AttackQueue.TCC.Tiles) state.Queue.Add(TileReader.Short(tile));
            if (TurnInProgress) return;

            state.Intent = IntentOf(enemy);
            var preview = enemy.EnemyActionPreview;
            foreach (var warning in preview.CellWarnings)
                if (warning != null) state.Aimed.Add(NumberAt(warning.transform.position));
            var picture = OrderPicture(preview);
            if (state.Attacks && picture != null && picture.gameObject.activeSelf)
                state.Order = Array.IndexOf(OrderPictures(preview), picture.sprite) + 1;
        }

        private static Intent IntentOf(Enemy enemy)
        {
            if (enemy is CorruptedSoulBoss soul && UpArrow(soul).activeSelf) return Intent.MovingUp;
            switch (enemy.Action)
            {
                case ActionEnum.MoveLeft: return Intent.MovingLeft;
                case ActionEnum.MoveRight: return Intent.MovingRight;
                case ActionEnum.FlipLeft: return Intent.TurningLeft;
                case ActionEnum.FlipRight: return Intent.TurningRight;
                case ActionEnum.PlayTile: return Intent.Preparing;
                case ActionEnum.Attack: return enemy.FacingDir == Dir.Right ? Intent.AttackingRight : Intent.AttackingLeft;
                default: return Intent.Waiting;
            }
        }

        // ---- cells ----

        public static CellRead ReadCell(int number)
        {
            var read = new CellRead { Number = number };
            if (Globals.Hero != null && Number(Globals.Hero) == number) read.Fighters.Add(Read(Globals.Hero));
            foreach (var enemy in Enemies())
                if (Number(enemy) == number) read.Fighters.Add(Read(enemy));

            read.Trap = Room.GetComponentsInChildren<Trap>()
                .Any(t => TrapArmed(t) && !TrapSprung(t) && NumberAt(t.transform.position) == number);
            foreach (var bomb in Bombs())
            {
                if (Number(BombCell(bomb), bomb.transform.position) != number) continue;
                if (BombTurns(bomb) == 0) read.BombReady = true;
                else read.Bomb = true;
            }
            read.Warned = WarnedCells().Contains(number) || !TurnInProgress && Enemies()
                .SelectMany(e => e.EnemyActionPreview.CellWarnings).Any(w => w != null && NumberAt(w.transform.position) == number);
            read.Lit = Lights().Contains(number);
            foreach (var pickup in Room.Pickups)
            {
                if (pickup == null || Number(pickup.Cell, pickup.transform.position) != number) continue;
                if (pickup is PotionPickup potion) read.Potions.Add(potion.Name);
                else read.Coins++;
            }
            read.Marker = TutorialReader.MarkerAt(number);
            return read;
        }

        private static IEnumerable<Bomb> Bombs() => CombatManager.Instance.EndOfTurnTasks.OfType<Bomb>().Where(b => b != null);

        public static List<int> BombsAboutToExplode() => Bombs().Where(b => BombTurns(b) == 0)
            .Select(b => Number(BombCell(b), b.transform.position)).ToList();

        /// <summary>Marks left on cells by attacks that go on by themselves. An enemy's own aim belongs to its intent.</summary>
        public static List<int> WarnedCells() => CombatManager.Instance.EndOfTurnTasks.OfType<CorruptionAttackCombatTask>()
            .Where(t => t != null).SelectMany(t => TaskWarnings(t)).Where(w => w != null)
            .Select(w => NumberAt(w.transform.position)).ToList();

        public static List<int> Lights() => Enemies().OfType<NobunagaBoss>()
            .SelectMany(n => LitCells(n)).Select(c => Number(c, c.transform.position)).ToList();
    }
}

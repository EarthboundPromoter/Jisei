using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Jisei.Core;
using Utils;

namespace Jisei
{
    /// <summary>The start of a fight and of each of the player's turns, waves, and what falls or is picked up.</summary>
    internal static class Turn
    {
        private static readonly HashSet<Enemy> NotYetSeen = new HashSet<Enemy>();
        private static readonly HashSet<Enemy> JustArrived = new HashSet<Enemy>();
        private static bool _intentsDue;
        private static bool _placeDue;      // a fight or a wave began, and where the player stands is yet to be told

        // ---- the anchors ----

        private static void FightBegins() => Hook.Run("fight", () =>
        {
            if (!Board.InFight) return;
            Review.NewFight();
            _placeDue = true;
            PlayerTurnBegins();
        });

        private static void PlayerTurnBegins()
        {
            Recorder.Close();
            if (!Board.InFight) return;
            Review.NewTurn();
            Focus.Settle();
            if (_restaged != null)
            {
                var report = _restaged;
                _restaged = null;
                Speech.Raise(() => report);
            }
            _intentsDue = true;
            TellIntents();
        }

        private static void TurnIsUsed()
        {
            _intentsDue = false;
            _blocked = _blockedThisTurn;
            _blockedThisTurn = false;
        }

        /// <summary>Enemies are placed a moment before the game shows them. Intents wait for the last of them.</summary>
        private static void TellIntents()
        {
            NotYetSeen.RemoveWhere(e => e == null);
            if (!_intentsDue || NotYetSeen.Count > 0) return;
            _intentsDue = false;
            if (_placeDue)
            {
                _placeDue = false;
                Speech.Raise(() => new PlayerPlaced
                {
                    Cell = Board.Number(Globals.Hero), FacingRight = Globals.Hero.FacingDir == Dir.Right,
                });
            }
            Speech.Raise(() => new DangerShown { Warned = Board.WarnedCells(), Bombs = Board.BombsAboutToExplode() });
            Speech.Raise(() =>
            {
                var shown = new IntentsShown { Mode = Settings.Intents };
                foreach (var enemy in Board.EnemiesNearestFirst())
                {
                    var state = Board.Read(enemy);
                    state.New = JustArrived.Contains(enemy);
                    shown.Enemies.Add(state);
                }
                JustArrived.Clear();
                return shown;
            });
        }

        public static void Coming(Enemy enemy) => NotYetSeen.Add(enemy);

        public static void Arrived(Enemy enemy)
        {
            NotYetSeen.Remove(enemy);
            if (enemy != null && enemy.IsAlive) JustArrived.Add(enemy);
            if (!Board.InFight) return;
            // Someone who turns up after the turn began is told then.
            if (!Board.TurnInProgress) _intentsDue = true;
            TellIntents();
        }

        /// <summary>The game builds a new EventsManager with each scene, and the subscriptions die with it.</summary>
        [HarmonyPatch(typeof(EventsManager), "Awake")]
        private static class Subscribe
        {
            private static void Postfix(EventsManager __instance)
            {
                if (EventsManager.Instance != __instance) return;
                Recorder.Reset();
                NotYetSeen.Clear();
                JustArrived.Clear();
                _intentsDue = _placeDue = false;
                _blocked = _blockedThisTurn = false;
                _dropped = _taken = null;
                _restaged = null;
                _mirrors = 0;
                Recorder.Quiet = 0;

                __instance.EndOfCombatTurn.AddListener(() => Hook.Run("turn", PlayerTurnBegins));
                __instance.BeginningOfCombatTurn.AddListener(() => Hook.Run("turn", TurnIsUsed));
                __instance.HeroPerformedSpecialMove.AddListener(ActionHooks.SpecialMoveBegins);
                __instance.HeroPerformedCombatAction.AddListener(action => Hook.Run("turn", Recorder.Close));
                __instance.EndOfCombat.AddListener(() => Hook.Run("turn", Recorder.Close));
                __instance.GameOver.AddListener(won => Hook.Run("turn", () =>
                {
                    Recorder.Close();
                    Focus.Leave();
                }));
                __instance.HeroRevived.AddListener(FactHooks.Revived);
                __instance.SkillTriggered.AddListener(ActionHooks.SkillFired);
                __instance.PickupCreated.AddListener(pickup => Hook.Run("pickup", () => Dropped(pickup)));
                __instance.PickupPickedUp.AddListener(pickup => Hook.Run("pickup", () => Taken(pickup)));
            }
        }

        /// <summary>EndOfCombatTurn doesn't come before the first turn. A room is ready when its own Begin is over,
        /// with the first enemies placed and decided. Begin calls its base, so only the outermost counts.</summary>
        [HarmonyPatch]
        private static class RoomBegins
        {
            private static int _depth;

            private static IEnumerable<MethodBase> TargetMethods() => ActionHooks.Overrides(typeof(Room), nameof(Room.Begin));

            private static void Prefix() => _depth++;

            private static void Finalizer(Room __instance)
            {
                // The tutorial starts its fight later, from a coroutine.
                if (--_depth == 0 && !(__instance is TutorialRoom)) FightBegins();
            }
        }

        [HarmonyPatch(typeof(CombatManager), nameof(CombatManager.BeginCombat))]
        private static class TutorialFight
        {
            private static void Postfix()
            {
                if (Board.Room is TutorialRoom) FightBegins();
            }
        }

        /// <summary>The dice potion changes what an enemy is about to do in the middle of the player's turn.</summary>
        [HarmonyPatch(typeof(Enemy), nameof(Enemy.Confuse))]
        private static class Confused
        {
            private static void Postfix() => Hook.Run("intents", TellAgain);
        }

        private static void TellAgain()
        {
            if (!Board.InFight || _intentsDue) return;
            _intentsDue = true;
            Pump.AtFrameEnd(TellIntents);
        }

        /// <summary>So does the mirror potion, with one mirror for each enemy. Each ends with an EndArtificialTurn.</summary>
        private static int _mirrors;

        [HarmonyPatch(typeof(RainOfMirrorsEffect), nameof(RainOfMirrorsEffect.Initialize))]
        private static class MirrorBegins
        {
            private static void Prefix() => _mirrors++;
        }

        [HarmonyPatch(typeof(CombatManager), nameof(CombatManager.EndArtificialTurn))]
        private static class MirrorEnds
        {
            private static void Postfix()
            {
                if (_mirrors > 0 && --_mirrors == 0) Hook.Run("intents", TellAgain);
            }
        }

        // ---- fighters put in place out of sight ----

        private static ActionReport _restaged;

        /// <summary>Two bosses set the board up anew behind a curtain or a flash. That is no movement: who is new is
        /// marked in the intents, and where the player ended up is told as the next turn starts.</summary>
        [HarmonyPatch]
        private static class Restaged
        {
            private sealed class Before
            {
                public HashSet<Enemy> Enemies;
                public Fighter Player;
                public Dir Facing;
            }

            private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
            {
                AccessTools.DeclaredMethod(typeof(SatoBoss), "SetUpNewAct"),
                AccessTools.DeclaredMethod(typeof(ShogunPhase1Boss), "InstantiateShogunPhase2"),
            };

            private static void Prefix(out object __state)
            {
                Before before = null;
                Recorder.Quiet++;
                Hook.Run("new act", () => before = new Before
                {
                    Enemies = new HashSet<Enemy>(CombatManager.Instance.Enemies),
                    Player = Board.Who(Globals.Hero),
                    Facing = Globals.Hero.FacingDir,
                });
                __state = before;
            }

            private static void Finalizer(object __state)
            {
                Recorder.Quiet--;
                Hook.Run("new act", () =>
                {
                    if (!(__state is Before before)) return;
                    foreach (var enemy in CombatManager.Instance.Enemies)
                        if (enemy != null && !before.Enemies.Contains(enemy)) JustArrived.Add(enemy);
                    var hero = Globals.Hero;
                    var report = new ActionReport { Category = Category.PlayerAction, Actor = before.Player };
                    int cell = Board.Number(hero);
                    if (cell != before.Player.Cell) report.Facts.Add(new MoveFact { Who = before.Player, To = cell });
                    if (hero.FacingDir != before.Facing)
                        report.Facts.Add(new TurnFact { Who = before.Player, Right = hero.FacingDir == Dir.Right });
                    if (report.Facts.Count > 0) _restaged = report;
                });
            }
        }

        [HarmonyPatch(typeof(NobunagaBoss), "AddVulnerableCells")]
        private static class LightsMoved
        {
            private static void Postfix() => Speech.Raise(() =>
            {
                var cells = Board.InFight ? Board.Lights() : new List<int>();
                return cells.Count == 0 ? null : new LightsShown { Cells = cells };
            });
        }

        // ---- waves ----

        private static bool _blocked, _blockedThisTurn;

        private static readonly AccessTools.FieldRef<WaveRoom, int> TurnsToNextWave =
            AccessTools.FieldRefAccess<WaveRoom, int>("nTurnsBeforeNextWave");

        [HarmonyPatch(typeof(WaveProgressBar))]
        private static class Waves
        {
            [HarmonyPatch(nameof(WaveProgressBar.WaveBegins)), HarmonyPostfix]
            private static void Begins(WaveProgressBar __instance)
            {
                _placeDue = true;
                Speech.Raise(() => new WaveShown { Text = __instance.text.text });
            }

            [HarmonyPatch(nameof(WaveProgressBar.WaveAboutToSpawn)), HarmonyPostfix]
            private static void Soon() => Hook.Run("wave", () =>
            {
                // On its last turn the game gives the sign and sends the wave at once.
                if (Board.Room is WaveRoom room && (TurnsToNextWave(room) <= 0 || CombatManager.Instance.Enemies.Count == 0)) return;
                Speech.Raise(() => new ModNotice { Category = Category.Wave, Key = "wave.soon" });
            });

            /// <summary>The sign is given again every turn the wave is held back. The first is news.</summary>
            [HarmonyPatch(nameof(WaveProgressBar.NextWaveBlocked)), HarmonyPostfix]
            private static void Blocked()
            {
                _blockedThisTurn = true;
                if (!_blocked) Speech.Raise(() => new ModNotice { Category = Category.Wave, Key = "wave.blocked" });
            }
        }

        // ---- pickups ----

        private static PickupsChanged _dropped, _taken;

        private static void Dropped(Pickup pickup)
        {
            if (!Board.InFight) return;
            if (_dropped == null)
            {
                _dropped = new PickupsChanged();
                Recorder.After(() => { var all = _dropped; _dropped = null; return all; });
            }
            _dropped.Items.Add(new KeyValuePair<string, int>(
                (pickup as PotionPickup)?.Name, Board.Number(pickup.Cell, pickup.transform.position)));
        }

        private static void Taken(Pickup pickup)
        {
            if (_taken == null)
            {
                _taken = new PickupsChanged { Taken = true };
                Recorder.After(() => { var all = _taken; _taken = null; return all; });
            }
            // With no room for a potion the game gives a coin instead.
            var potion = PotionsManager.Instance.CanPickUpPotion ? pickup as PotionPickup : null;
            _taken.Items.Add(new KeyValuePair<string, int>(potion?.Name, 0));
        }
    }
}

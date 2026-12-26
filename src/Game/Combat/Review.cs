using System;
using System.Collections.Generic;
using System.Linq;
using Jisei.Core;
using UnityEngine.InputSystem;
using WrathAccess.UI.Graph;

namespace Jisei
{
    /// <summary>What the player can ask about: the board, in a fight or the camp, one enemy at a time, what
    /// stands on the screen without focus, and what was said earlier.</summary>
    internal static class Review
    {
        // The board is one row with one stop for each cell. A stop is known by its cell, so the cursor stays where it
        // was put while fighters move past it. A new board starts from the player.
        private static KeyGraph _board = NewBoard();
        private static int _campCell;
        private static int _intent = -1;
        private static int _readout = -1;
        private static long _message;       // its number in the transcript, or 0 before the first is asked for

        public static void Register()
        {
            void Combat(string id, string bindings, Action run) =>
                Commands.Register(id, Commands.Layer.Combat, bindings, run);

            Combat("BoardLeft", "key:Ctrl+LeftArrow, pad:rightStick/left, legacy:leftTrigger+rightStick/left", () => Step(GraphDir.Left));
            Combat("BoardRight", "key:Ctrl+RightArrow, pad:rightStick/right, legacy:leftTrigger+rightStick/right", () => Step(GraphDir.Right));
            Combat("BoardFarLeft", "key:Ctrl+Shift+LeftArrow, pad:leftShoulder+rightStick/left", () => Jump(GraphDir.Left));
            Combat("BoardFarRight", "key:Ctrl+Shift+RightArrow, pad:leftShoulder+rightStick/right", () => Jump(GraphDir.Right));
            Combat("BoardPlayer", "key:P, pad:leftStickPress, legacy:leftStickPress, legacy:leftTrigger+leftStickPress", ToPlayer);
            Combat("NextReadout", "key:Tab, pad:leftShoulder+rightStick/down", () => ReadOut(1));
            Combat("PreviousReadout", "key:Shift+Tab, pad:leftShoulder+rightStick/up", () => ReadOut(-1));
            Combat("OlderMessage", "key:Comma", () => ReadMessage(older: true));
            Combat("NewerMessage", "key:Period", () => ReadMessage(older: false));

            // Each list starts over once the player does anything else, so the first press always means the same.
            Commands.Ran += id =>
            {
                if (!id.EndsWith("Readout")) _readout = -1;
                if (!id.EndsWith("Message")) _message = 0;
            };
            InputSystem.onActionChange += (source, change) =>
            {
                // The UI map repeats what the others do, and hears the review stick too.
                if (change == InputActionChange.ActionPerformed && source is InputAction action && action.name != "AnyKey"
                    && !action.name.StartsWith("Mouse") && action.actionMap?.name != "UI") Restart();
            };
        }

        public static void NewFight() => _board = NewBoard();

        public static void NewTurn()
        {
            _intent = -1;
            if (Settings.ReviewFromYou) _board = NewBoard();
            Restart();
        }

        /// <summary>The next readout asked for is the first, and the next message the newest.</summary>
        public static void Restart()
        {
            _readout = -1;
            _message = 0;
        }

        // ---- the board ----

        private static KeyGraph NewBoard() => new KeyGraph(BuildBoard, new GraphState());

        private static readonly NodeVtable Stop = new NodeVtable { Announcements = new[] { NodeAnnouncement.Static("") } };

        private static GraphRender BuildBoard()
        {
            var row = new GraphBuilder().StartRow();
            for (int cell = 1; cell <= Board.Cells.Length; cell++) row.AddItem(ControlId.Structural(cell), Stop);
            return row.EndRow().SetStart(ControlId.Structural(Board.Number(Globals.Hero))).Build();
        }

        private static void Step(GraphDir direction) => OnBoard(() => _board.Move(direction));
        private static void Jump(GraphDir direction) => OnBoard(() => _board.MoveToEdge(direction));

        private static void ToPlayer() => OnBoard(() =>
        {
            _board.Rerender();
            _board.Focus(ControlId.Structural(Board.Number(Globals.Hero)));
        });

        /// <summary>At either end the cell is said again, so the key press is still answered.</summary>
        private static void OnBoard(Action move)
        {
            if (!Camp.Here && !InFight()) return;
            // The camp has no turns. A step there counts as one.
            int stood = Camp.Here ? Board.Number(Globals.Hero) : 0;
            if (Settings.ReviewFromYou && stood != _campCell && stood > 0) _board = NewBoard();
            _campCell = stood;
            move();
            int cell = (int)_board.CurrentNode.Id.StructuralKey;
            Speech.Raise(() => Camp.Here ? Camp.ReadCell(cell) : Board.ReadCell(cell));
        }

        private static bool InFight()
        {
            if (Board.InFight) return true;
            Notice("board.none");
            return false;
        }

        private static void Notice(string key) => Speech.Raise(() => new ModNotice { Key = key, AnswersKeyPress = true });

        // ---- one enemy at a time ----

        // Not bound for now. Register("NextIntent") with ReadIntent(1) and "PreviousIntent" with -1 bring it back.
        private static void ReadIntent(int step)
        {
            if (!InFight()) return;
            var enemies = Board.EnemiesNearestFirst();
            _intent = Math.Max(0, Math.Min(_intent + step, enemies.Count - 1));
            var enemy = enemies.Count == 0 ? null : enemies[_intent];
            Speech.Raise(() => new IntentRead { Enemy = enemy == null ? null : Board.Read(enemy) });
        }

        // ---- readouts ----

        /// <summary>Only what is on the screen now. At either end the line is said again.</summary>
        private static void ReadOut(int step)
        {
            var standing = Standing();
            if (standing.Count == 0)
            {
                Notice("readout.none");
                return;
            }
            _readout = Math.Max(0, Math.Min(_readout + step, standing.Count - 1));
            var read = standing[_readout];
            Speech.Raise(() => read);
        }

        /// <summary>The order is the same everywhere: the place, health, money, what is on offer, the rest.</summary>
        private static List<SpeechEvent> Standing()
        {
            var list = new List<SpeechEvent>();
            if (Board.Room == null) return list;
            if (!Board.InFight) return Readouts.List();
            var room = Board.Room;
            if (room is WaveRoom waves)
                list.Add(new WaveShown { Text = waves.waveProgressBar.text.text, Room = room.Name, AnswersKeyPress = true });
            else if (room is BossRoom bosses && bosses.Boss != null)
                list.Add(new BossRead { Name = bosses.Boss.Name, HealthPercent = Board.BossHealth(), Room = room.Name });
            // The row of dots is hidden while a boss is fought.
            var number = room is BossRoom ? null : Readouts.RoomNumber();
            if (number != null) list.Add(new Told(number) { AnswersKeyPress = true });
            if (Globals.Hero.AgentCombatInfo.gameObject.activeInHierarchy) list.Add(new Told(Readouts.Health()) { AnswersKeyPress = true });
            // The tutorial hides the coin counter.
            if (!Globals.Tutorial) list.Add(new CoinsRead { Coins = Globals.Coins });
            var move = Globals.Hero.SpecialMove;
            if (move.IsEnabled)
                list.Add(new SpecialMoveRead
                {
                    Name = Globals.Hero.SpecialAbilityName, Charge = move.Cooldown.Charge, Cooldown = move.Cooldown.Cooldown,
                });
            var scores = Readouts.Scores();
            if (scores != null) list.Add(scores);
            return list;
        }

        // ---- what was said ----

        /// <summary>What happened and what the game told, by its number, so new messages don't shift the place. Focus,
        /// replies and buttons are left out: they were about that moment, and heard later they mislead.</summary>
        private static void ReadMessage(bool older)
        {
            var kept = Speech.Transcript.Newest(2000).Where(e => e.Value.Category != Category.Review && e.Value.Category != Category.Focus
                && e.Value.Category != Category.Description && e.Value.Category != Category.Prompt).ToList();
            if (kept.Count == 0)
            {
                Notice("message.none");
                return;
            }
            int at = _message == 0 ? -1 : kept.FindIndex(e => e.Number == _message);
            at = at < 0 ? kept.Count - 1 : Math.Max(0, Math.Min(at + (older ? -1 : 1), kept.Count - 1));
            _message = kept[at].Number;
            var text = kept[at].Value.Text;
            Speech.Raise(() => new MessageRead { Text = text });
        }
    }
}

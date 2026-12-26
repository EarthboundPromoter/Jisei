using System;
using System.Collections.Generic;
using Jisei.Core;
using UnityEngine;

namespace Jisei
{
    /// <summary>Collects what happens in a fight into one report per action. A fact goes to the cause being worked
    /// out right now (poison, a trap), else to the tile or special move in progress, else to a report for the frame.
    /// Reports are worded at the end of the frame they are raised in, so one raised early still gets the rest of
    /// what happens in that frame.</summary>
    internal static class Recorder
    {
        private sealed class Cause
        {
            public ActionReport Report;
            public Agent Actor;
            public bool Published;
            public int Frame;
        }

        private static ActionReport _action;
        private static Agent _actor;
        private static bool _played;
        private static readonly List<Func<SpeechEvent>> AfterAction = new List<Func<SpeechEvent>>();

        private static readonly Stack<Cause> Causes = new Stack<Cause>();
        private static Cause _lastCause;

        private static ActionReport _loosePlayer, _looseEnemies;
        private static int _looseFrame;

        /// <summary>Above zero while the game is only setting something up.</summary>
        public static int Quiet;

        // ---- actions that take time ----

        public static void Open(Agent actor, string what, bool attacks)
        {
            Close();
            if (!Board.InFight) return;
            _actor = actor;
            _played = false;
            _action = new ActionReport
            {
                Category = actor is Hero ? Category.PlayerAction : Category.EnemyAction,
                Actor = Board.Who(actor),
                What = what,
                Attacks = attacks,
            };
        }

        public static bool IsOpen => _action != null;
        public static bool IsActor(Agent agent) => _action != null && _actor == agent;
        public static string OpenName => _action?.What;
        public static bool IsAction(string what) => _action != null && _action.What == what;

        /// <summary>A double strike plays twice. It failed only if both did.</summary>
        public static void Played(Tile tile, bool successfully)
        {
            if (_action == null || _actor == null || _actor.TileInProgress != tile) return;
            _action.Failed = !successfully && (!_played || _action.Failed);
            _played = true;
        }

        /// <summary>What it does comes later, so hitting nobody now is no miss.</summary>
        public static void NotAnAttack()
        {
            if (_action != null) _action.Attacks = false;
        }

        public static void Close()
        {
            if (_action == null) return;
            Raise(_action);
            foreach (var read in AfterAction) Speech.Raise(read);
            AfterAction.Clear();
            _action = null;
            _actor = null;
        }

        /// <summary>A fighter who dies or freezes in the middle of its own action never reaches the end of it. The rest
        /// of this frame still belongs to the action.</summary>
        public static void CutShort(Agent actor)
        {
            if (!IsActor(actor)) return;
            var action = _action;
            Pump.AtFrameEnd(() => { if (_action == action) Close(); });
        }

        public static void Reset()
        {
            _action = null;
            _actor = null;
            AfterAction.Clear();
            Causes.Clear();
            _lastCause = null;
            _loosePlayer = _looseEnemies = null;
        }

        // ---- causes, which are over within one call ----

        /// <param name="always">It is said even when it turns out to have done nothing.</param>
        public static void BeginCause(string what, Agent actor, Category category, bool always = false)
        {
            // Poison is worked out fighter by fighter, all in one frame. That is one line.
            if (_lastCause != null && _lastCause.Frame == Time.frameCount && what != null
                && _lastCause.Report.What == what && _lastCause.Actor == actor && !Causes.Contains(_lastCause))
            {
                Causes.Push(_lastCause);
                return;
            }
            var cause = new Cause
            {
                Actor = actor,
                Frame = Time.frameCount,
                Report = new ActionReport
                {
                    Category = category,
                    What = what,
                    Actor = ReferenceEquals(actor, null) || actor == null ? null : Board.Who(actor),
                },
            };
            Causes.Push(cause);
            if (always) Publish(cause);
        }

        /// <summary>How many causes are being worked out. Taken before one begins, and given back to end it.</summary>
        public static int Depth => Causes.Count;

        public static void EndCause(int depth)
        {
            while (Causes.Count > depth) _lastCause = Causes.Pop();
        }

        public static bool IsCause(string what) => Causes.Count > 0 && Causes.Peek().Report.What == what;

        private static void Publish(Cause cause)
        {
            if (cause.Published) return;
            cause.Published = true;
            After(() => cause.Report);
        }

        /// <summary>Something an action brought about, told once the action has been.</summary>
        public static void After(Func<SpeechEvent> read)
        {
            if (_action != null) AfterAction.Add(read);
            else Speech.Raise(read);
        }

        // ---- facts ----

        public static void Add(Agent agent, Fact fact)
        {
            if (Quiet > 0 || !Board.InFight || !Board.IsShown(agent)) return;
            if (fact.Who == null) fact.Who = Board.Who(agent);
            if (Causes.Count > 0)
            {
                Causes.Peek().Report.Facts.Add(fact);
                Publish(Causes.Peek());
            }
            else (_action ?? Loose(agent)).Facts.Add(fact);
        }

        /// <summary>Whether a hit is the doing of what the current report is about.</summary>
        public static bool IsDealtBy(Agent attacker) =>
            Causes.Count > 0 || _action != null && attacker != null && attacker == _actor;

        public static void AddPlaced(int cell)
        {
            if (_action == null || !Board.InFight) return;
            _action.Facts.Add(new PlacedFact { Cell = cell });
            NotAnAttack();
        }

        private static ActionReport Loose(Agent agent)
        {
            if (_looseFrame != Time.frameCount)
            {
                _loosePlayer = _looseEnemies = null;
                _looseFrame = Time.frameCount;
            }
            if (agent is Hero)
            {
                if (_loosePlayer == null)
                    Raise(_loosePlayer = new ActionReport { Category = Category.PlayerAction, Actor = Board.Who(agent) });
                return _loosePlayer;
            }
            if (_looseEnemies == null) Raise(_looseEnemies = new ActionReport { Category = Category.EnemyAction });
            return _looseEnemies;
        }

        private static void Raise(ActionReport report) => Speech.Raise(() => report);
    }
}

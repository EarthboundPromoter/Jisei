using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Jisei.Core;
using UnityEngine;
using Utils;

namespace Jisei
{
    /// <summary>What happens to a fighter, taken from the few methods every cause goes through.</summary>
    internal static class FactHooks
    {
        // ---- hits ----

        private sealed class Before
        {
            public HitFact Fact;
            public bool Shield, Curse, Alive;
        }

        private static readonly Stack<Agent> Receiving = new Stack<Agent>();
        private static int _received;
        private static ThornsEnemy _thorns;
        private static bool _retaliating;

        /// <summary>The fact is put in place before the hit lands, so that whatever the hit sets off comes after it,
        /// and is filled in when the hit is over.</summary>
        [HarmonyPatch(typeof(Agent), nameof(Agent.ReceiveAttack))]
        private static class HitReceived
        {
            private static void Prefix(Agent __instance, Hit hit, Agent attacker, out object __state)
            {
                _received++;
                Receiving.Push(__instance);
                var before = new Before
                {
                    Shield = __instance.AgentStats.shield, Curse = __instance.AgentStats.curse, Alive = __instance.IsAlive,
                };
                __state = before;
                Hook.Run("hit", () =>
                {
                    if (_thorns != null && !_retaliating && attacker == null && __instance != _thorns)
                    {
                        _retaliating = true;
                        Recorder.BeginCause(null, _thorns, Category.Hazard);
                    }
                    before.Fact = new HitFact
                    {
                        Damage = hit.Damage,
                        ByActor = Recorder.IsDealtBy(attacker),
                        Collided = hit.IsCollision && attacker != null ? Board.Who(attacker) : null,
                    };
                    Recorder.Add(__instance, before.Fact);
                });
            }

            private static void Finalizer(Agent __instance, Hit hit, object __state)
            {
                if (Receiving.Count > 0) Receiving.Pop();
                if (!(__state is Before before) || before.Fact == null) return;
                before.Fact.Damage = hit.Damage;
                before.Fact.Died = before.Alive && !__instance.IsAlive;
                if (before.Fact.Died) Hook.Run("hit", () => Recorder.CutShort(__instance));
                if (before.Shield) before.Fact.Result = HitResult.ShieldBroke;
                else before.Fact.CurseSpent = before.Curse && hit.Damage > 0;
                if (__instance is Hero && __instance.IsAlive && !before.Shield && hit.Damage > 0) before.Fact.Left = __instance.AgentStats.HP;
            }
        }

        /// <summary>Some fighters turn a hit away before it reaches the shared method above.</summary>
        [HarmonyPatch]
        private static class HitTurnedAway
        {
            private static IEnumerable<MethodBase> TargetMethods() => ActionHooks.Overrides(typeof(Agent), nameof(Agent.ReceiveAttack));

            private static void Prefix(out int __state) => __state = _received;

            private static void Postfix(Agent __instance, object[] __args, int __state)
            {
                if (_received != __state) return;
                _received++;
                Hook.Run("hit", () => Recorder.Add(__instance, new HitFact
                {
                    ByActor = Recorder.IsDealtBy(__args[1] as Agent),
                    Result = __instance is DummyEnemy ? HitResult.Landed : HitResult.Blocked,
                }));
            }
        }

        [HarmonyPatch(typeof(ThornsEnemy), nameof(ThornsEnemy.ReceiveAttack))]
        private static class Thorns
        {
            private sealed class Outer
            {
                public ThornsEnemy Thorns;
                public bool Retaliating;
                public int Depth;
            }

            private static void Prefix(ThornsEnemy __instance, out object __state)
            {
                __state = new Outer { Thorns = _thorns, Retaliating = _retaliating, Depth = Recorder.Depth };
                _thorns = __instance;
                _retaliating = false;
            }

            private static void Finalizer(object __state)
            {
                var outer = (Outer)__state;
                Recorder.EndCause(outer.Depth);
                _thorns = outer.Thorns;
                _retaliating = outer.Retaliating;
            }
        }

        // ---- health that changes without a hit ----

        [HarmonyPatch(typeof(Agent), nameof(Agent.AddToHealth))]
        private static class HealthChanged
        {
            private static void Prefix(Agent __instance, out int[] __state) =>
                __state = new[] { __instance.AgentStats.HP, __instance.IsAlive ? 1 : 0 };

            private static void Postfix(Agent __instance, int[] __state) => Hook.Run("health", () =>
            {
                if (Receiving.Contains(__instance)) return;
                int delta = __instance.AgentStats.HP - __state[0];
                // Twins pass each other every change to the health they share. It was told where it happened.
                bool shared = __instance is TwinBaseBoss && Receiving.Any(a => a is TwinBaseBoss);
                if (delta != 0 && !shared && !__instance.CommittedSeppuku) 
                    Recorder.Add(__instance, new HealthFact
                    {
                        Delta = delta,
                        Left = delta < 0 && __instance is Hero && __instance.IsAlive ? __instance.AgentStats.HP : (int?)null,
                    });
                if (__state[1] == 0 || __instance.IsAlive) return;
                if (!(__instance is Hero && __instance.CommittedSeppuku)) Recorder.Add(__instance, new ChangeFact { Change = Change.Died });
                Recorder.CutShort(__instance);
            });
        }

        /// <summary>Giving up a run ends the fight before the health change is over, so it is noted beforehand.</summary>
        [HarmonyPatch(typeof(Agent), nameof(Agent.CommitSeppuku))]
        private static class GivenUp
        {
            private static void Prefix(Agent __instance)
            {
                if (__instance is Hero && __instance.IsAlive)
                    Hook.Run("health", () => Recorder.Add(__instance, new ChangeFact { Change = Change.Died }));
            }
        }

        internal static void Revived() => Hook.Run("health", () =>
            Recorder.Add(Globals.Hero, new ChangeFact { Change = Change.Revived }));

        // ---- movement ----

        [HarmonyPatch(typeof(Agent), nameof(Agent.Cell), MethodType.Setter)]
        private static class CellChanged
        {
            private static void Prefix(Agent __instance, out Cell __state) => __state = __instance.Cell;

            private static void Postfix(Agent __instance, Cell __state) => Hook.Run("movement", () =>
            {
                if (__state == null || __instance.Cell == __state || !Board.InFight) return;
                int from = Board.Number(__state, __instance.transform.position);
                int to = Board.Number(__instance.Cell, __instance.transform.position);
                if (from == to) return;
                Recorder.Add(__instance, new MoveFact
                {
                    Who = Board.Who(__instance, from), To = to,
                    FacingRight = __instance is Hero && Settings.FacingOnMove ? __instance.FacingDir == Dir.Right : (bool?)null,
                });
            });
        }

        /// <summary>While it floats, this boss keeps its place on the board to itself.</summary>
        [HarmonyPatch(typeof(CorruptedSoulBoss), nameof(CorruptedSoulBoss.Move))]
        private static class Floats
        {
            private static void Prefix(CorruptedSoulBoss __instance, out Cell __state) => __state = __instance.PseudoCell;

            private static void Postfix(CorruptedSoulBoss __instance, Cell __state) => Hook.Run("movement", () =>
            {
                var cell = __instance.PseudoCell;
                if (__state == null || cell == __state || !Board.InFight) return;
                var from = __state.transform.position;
                Recorder.Add(__instance, new MoveFact
                {
                    Who = Board.Who(__instance, Board.Number(__state, from)), To = Board.Number(cell, cell.transform.position),
                });
            });
        }

        [HarmonyPatch(typeof(Agent), nameof(Agent.FacingDir), MethodType.Setter)]
        private static class FacingChanged
        {
            private static void Prefix(Agent __instance, out Dir __state) => __state = __instance.FacingDir;

            private static void Postfix(Agent __instance, Dir __state) => Hook.Run("facing", () =>
            {
                if (__instance.FacingDir == __state || __instance.Cell == null || !Board.InFight) return;
                Recorder.Add(__instance, new TurnFact { Right = __instance.FacingDir == Dir.Right });
            });
        }

        // ---- shields, poison, ice, curses ----

        [HarmonyPatch(typeof(Agent), nameof(Agent.AddShield))]
        private static class Shielded
        {
            private static void Prefix(Agent __instance, out bool __state) => __state = __instance.AgentStats.shield;
            private static void Postfix(Agent __instance, bool __state) => Gained(__instance, __state, Change.Shielded);
        }

        [HarmonyPatch(typeof(Agent), nameof(Agent.ApplyPoisonStatus))]
        private static class Poisoned
        {
            private static void Prefix(Agent __instance, out bool __state) => __state = __instance.AgentStats.poison > 0;
            private static void Postfix(Agent __instance, bool __state) => Gained(__instance, __state, Change.Poisoned);
        }

        [HarmonyPatch(typeof(Agent), nameof(Agent.ApplyCurseStatus))]
        private static class Cursed
        {
            private static void Prefix(Agent __instance, out bool __state) => __state = __instance.AgentStats.curse;
            private static void Postfix(Agent __instance, bool __state) => Gained(__instance, __state, Change.Cursed);
        }

        [HarmonyPatch(typeof(Enemy), nameof(Enemy.ApplyIceStatus))]
        private static class Frozen
        {
            private static void Prefix(Enemy __instance, int duration)
            {
                if (!__instance.Freezable) Gained(__instance, false, Change.IceImmune);
                else if (duration > 1) Gained(__instance, __instance.AgentStats.ice > 1, Change.Frozen);
                // The game stops an attack that is under way.
                if (__instance.Freezable && __instance.AttackInProgress) Hook.Run("tile", () => Recorder.CutShort(__instance));
            }
        }

        private static void Gained(Agent agent, bool already, Change change)
        {
            if (!already) Hook.Run("status", () => Recorder.Add(agent, new ChangeFact { Change = change }));
        }

        // ---- enemies' tiles, and new arrivals ----

        /// <summary>Its tiles from a saved fight were ready long ago.</summary>
        [HarmonyPatch(typeof(Enemy), "LoadSaveDataInStart")]
        private static class TilesLoaded
        {
            private static void Prefix() => Recorder.Quiet++;
            private static void Finalizer() => Recorder.Quiet--;
        }

        [HarmonyPatch(typeof(Enemy), "CreateAndAddTileToAttackQueue")]
        private static class TileReadied
        {
            private static void Postfix(Enemy __instance) => Hook.Run("enemy tile", () =>
            {
                var tile = __instance.AttackQueue.TCC.Tiles.LastOrDefault();
                if (tile != null) Recorder.Add(__instance, new ReadyFact { Tile = TileReader.Short(tile) });
            });
        }

        [HarmonyPatch(typeof(Spawner))]
        private static class Arrivals
        {
            [HarmonyPatch(nameof(Spawner.Spawn)), HarmonyPrefix]
            private static void Placing() => Recorder.Quiet++;

            [HarmonyPatch(nameof(Spawner.Spawn)), HarmonyFinalizer]
            private static void Placed(Cell cell, Enemy ___enemy)
            {
                Recorder.Quiet--;
                Hook.Run("arrival", () =>
                {
                    if (___enemy == null) return;
                    Turn.Coming(___enemy);
                    // An elite's death also brings someone, but that is not where the tile was aimed.
                    if (Board.InFight && !(___enemy is CorruptedProgenyEnemy))
                        Recorder.AddPlaced(Board.Number(cell, cell.transform.position));
                });
            }

            [HarmonyPatch(nameof(Spawner.EnemyAppears)), HarmonyPostfix]
            private static void Appeared(Enemy ___enemy) => Hook.Run("arrival", () => Turn.Arrived(___enemy));
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Jisei.Core;
using TileEnums;
using UnityEngine;
using Utils;

namespace Jisei
{
    /// <summary>Where each action begins and ends, and what counts as a cause of its own.</summary>
    internal static class ActionHooks
    {
        /// <summary>Every fighter's own version of a method, so a new kind of fighter is covered too.</summary>
        internal static IEnumerable<MethodBase> Overrides(System.Type root, string method) =>
            AccessTools.GetTypesFromAssembly(root.Assembly).Where(t => root.IsAssignableFrom(t) && t != root)
                .Select(t => t.GetMethod(method, AccessTools.allDeclared)).Where(m => m != null && !m.IsAbstract);

        // Despite its name, the game calls this just before the tile does anything.
        [HarmonyPatch]
        private static class TileBegins
        {
            private static IEnumerable<MethodBase> TargetMethods() => Overrides(typeof(Agent), nameof(Agent.AttackHasBeenPlayed));

            private static void Prefix(Agent __instance, Attack attack) =>
                Hook.Run("tile", () => Recorder.Open(__instance, attack.Name, Strikes(attack)));

            /// <summary>Whether hitting nobody would be a miss. An empty crossbow only reloads, and the pulse's work is
            /// done by its own marks on the board.</summary>
            private static bool Strikes(Attack attack) =>
                attack.HasValue && !(attack is CrossbowAttack && attack.Value == 0) && !(attack is CorruptedPulseAttack);
        }

        [HarmonyPatch(typeof(Tile), nameof(Tile.Played))]
        private static class TilePlayed
        {
            private static void Prefix(Tile __instance, bool successfully) =>
                Hook.Run("tile", () => Recorder.Played(__instance, successfully));
        }

        [HarmonyPatch(typeof(AttackQueue), nameof(AttackQueue.TileInContainer_0_Played))]
        private static class TileEnds
        {
            private static void Prefix() => Hook.Run("tile", Recorder.Close);
        }

        /// <summary>Whatever cut an action short, it is over by the time enemies ready tiles or a turn ends.</summary>
        [HarmonyPatch]
        private static class LaterPhases
        {
            private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
            {
                AccessTools.DeclaredMethod(typeof(Enemy), nameof(Enemy.PlayTileAction)),
                AccessTools.DeclaredMethod(typeof(Agent), nameof(Agent.EndOfTurn)),
            };

            private static void Prefix() => Hook.Run("tile", Recorder.Close);
        }

        /// <summary>The signature move tile performs the special move inside itself, and stays one action.</summary>
        internal static void SpecialMoveBegins(Hero hero, Dir direction) => Hook.Run("special move", () =>
        {
            if (!Recorder.IsOpen) Recorder.Open(hero, hero.SpecialAbilityName, false);
        });

        // ---- causes ----

        private static string AttackName(string key) => LocalizationUtils.LocalizedString("TileAttacks", key + "_Name");

        [HarmonyPatch(typeof(Trap), "OnTriggerEnter2D")]
        private static class TrapSprings
        {
            private static void Prefix(out int __state)
            {
                __state = Recorder.Depth;
                Hook.Run("trap", () => Recorder.BeginCause(AttackName("Trap"), null, Category.Hazard));
            }

            private static void Finalizer(int __state) => Recorder.EndCause(__state);
        }

        [HarmonyPatch(typeof(Trap), nameof(Trap.Initialize))]
        private static class TrapPlaced
        {
            private static void Postfix(Vector3 cellPosition) =>
                Hook.Run("trap", () => { if (Board.InFight) Recorder.AddPlaced(Board.NumberAt(cellPosition)); });
        }

        private static readonly AccessTools.FieldRef<Bomb, Agent> BombOwner =
            AccessTools.FieldRefAccess<Bomb, Agent>("agentWhoPlacedTheBomb");

        [HarmonyPatch(typeof(Bomb), "Explode")]
        private static class BombExplodes
        {
            private static void Prefix(Bomb __instance, out int __state)
            {
                __state = Recorder.Depth;
                Hook.Run("bomb", () =>
                {
                    var owner = BombOwner(__instance);
                    Recorder.BeginCause(AttackName("Bomb"), owner != null && owner.IsAlive ? owner : null, Category.Hazard, always: true);
                });
            }

            private static void Finalizer(int __state) => Recorder.EndCause(__state);
        }

        [HarmonyPatch(typeof(Bomb), nameof(Bomb.Initialize))]
        private static class BombPlaced
        {
            private static void Postfix(Cell cell) =>
                Hook.Run("bomb", () => { if (Board.InFight) Recorder.AddPlaced(Board.Number(cell, cell.transform.position)); });
        }

        [HarmonyPatch(typeof(ShockwaveEffect), nameof(ShockwaveEffect.Initialize))]
        private static class Shockwave
        {
            private static void Prefix(out int __state)
            {
                __state = Recorder.Depth;
                Hook.Run("shockwave", () => Recorder.BeginCause(
                    TileEnumsUtils.LocalizedAttackEffectName(AttackEffectEnum.Shockwave), null, Category.Hazard));
            }

            private static void Finalizer(int __state) => Recorder.EndCause(__state);
        }

        [HarmonyPatch(typeof(Agent), "ProcessPoisonStatus")]
        private static class Poison
        {
            private static void Prefix(out int __state)
            {
                __state = Recorder.Depth;
                Hook.Run("poison", () =>
                    Recorder.BeginCause(Plugin.Strings.Get("cause.poison"), null, Category.Hazard));
            }

            private static void Finalizer(int __state) => Recorder.EndCause(__state);
        }

        [HarmonyPatch(typeof(WardenEnemy), "Explode")]
        private static class Explosion
        {
            private static void Prefix(WardenEnemy __instance, out int __state)
            {
                __state = Recorder.Depth;
                Hook.Run("explosion", () =>
                    Recorder.BeginCause(Plugin.Strings.Get("cause.explosion"), __instance, Category.Hazard));
            }

            private static void Finalizer(int __state) => Recorder.EndCause(__state);
        }

        [HarmonyPatch(typeof(KarmaSkill), "OnHeroIsHit")]
        private static class Karma
        {
            private static void Prefix(KarmaSkill __instance, out int __state)
            {
                __state = Recorder.Depth;
                Hook.Run("skill", () =>
                    Recorder.BeginCause(__instance.Name, null, Category.Skill));
            }

            private static void Finalizer(int __state) => Recorder.EndCause(__state);
        }

        /// <summary>An attack that goes on by itself for some turns after its tile was played.</summary>
        [HarmonyPatch(typeof(CorruptionAttackCombatTask))]
        private static class Corruption
        {
            private static readonly Dictionary<CorruptionAttackCombatTask, string> Names =
                new Dictionary<CorruptionAttackCombatTask, string>();

            [HarmonyPatch("SharedInitializations"), HarmonyPrefix]
            private static void Begins(CorruptionAttackCombatTask __instance) => Hook.Run("corruption", () =>
            {
                foreach (var gone in Names.Keys.Where(k => k == null).ToList()) Names.Remove(gone);
                Names[__instance] = Recorder.OpenName ?? AttackName("CorruptedPulse");
                Recorder.NotAnAttack();
            });

            [HarmonyPatch("AttackInCell"), HarmonyPrefix]
            private static void Strikes(CorruptionAttackCombatTask __instance, out int __state)
            {
                __state = Recorder.Depth;
                Hook.Run("corruption", () =>
                {
                    var name = Names.TryGetValue(__instance, out var known) ? known : AttackName("CorruptedPulse");
                    if (!Recorder.IsAction(name)) Recorder.BeginCause(name, null, Category.Hazard);
                });
            }

            [HarmonyPatch("AttackInCell"), HarmonyFinalizer]
            private static void Struck(int __state) => Recorder.EndCause(__state);
        }

        [HarmonyPatch(typeof(Potion), nameof(Potion.Submit))]
        private static class PotionUsed
        {
            private static void Prefix(Potion __instance, out int __state)
            {
                __state = Recorder.Depth;
                Hook.Run("potion", () =>
                {
                    if (__instance.AlreadyUsed || !Board.InFight) return;
                    if (__instance.CanBeUsed)
                        Recorder.BeginCause(__instance.Name, Globals.Hero, Category.PlayerAction, always: true);
                    else Speech.Raise(() => new ModNotice { Key = "potion.unusable", AnswersKeyPress = true });
                });
            }

            private static void Finalizer(int __state) => Recorder.EndCause(__state);
        }

        /// <summary>With the keyboard, a potion that can't be used is never asked, so it can't answer.</summary>
        [HarmonyPatch(typeof(PotionsContainerUI), nameof(PotionsContainerUI.SubmitCurrentTarget))]
        private static class PotionRefused
        {
            private static void Prefix(PotionsContainerUI __instance) => Hook.Run("potion", () =>
            {
                if (__instance.SelectedTarget is Potion potion && potion != null && !potion.AlreadyUsed && !potion.CanBeUsed)
                    Speech.Raise(() => new ModNotice { Key = "potion.unusable", AnswersKeyPress = true });
            });
        }

        internal static void SkillFired(SkillEnums.SkillEnum which) => Hook.Run("skill", () =>
        {
            var skill = SkillsManager.Instance.Skills.Find(s => s.SkillEnum == which);
            // A skill that is already telling what it did needs no second line.
            if (skill == null || Recorder.IsCause(skill.Name)) return;
            var name = skill.Name;
            Recorder.After(() => new SkillTriggered { Name = name });
        });
    }
}

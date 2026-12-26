using CombatEnums;
using HarmonyLib;
using Jisei.Core;

namespace Jisei
{
    /// <summary>Key presses the game answers only with a picture or a shake of the screen, or with nothing at all.</summary>
    internal static class KeyAnswers
    {
        [HarmonyPatch(typeof(HandTileContainer), nameof(HandTileContainer.UponTileSubmit))]
        private static class TileRefused
        {
            private static void Prefix(HandTileContainer __instance) => Hook.Run("tile", () =>
            {
                if (CombatSceneManager.Instance.CurrentMode == CombatSceneManager.Mode.reward)
                {
                    RefusedUpgrade(__instance.Tile);
                    return;
                }
                if (!Board.InFight || Board.TurnInProgress || !TilesManager.Instance.CanInteractWithTiles) return;
                var tile = __instance.Tile;
                if (tile == null) return;
                if (!tile.TileIsEnabled)
                {
                    int turns = tile.TurnsBeforeCharged;
                    Speech.Raise(() => new ModNotice { Key = "tile.cooling", Args = new object[] { turns }, AnswersKeyPress = true });
                }
                else if (!Globals.Hero.AttackQueue.CanAddTile)
                    Speech.Raise(() => new ModNotice { Key = "tile.queue-full", AnswersKeyPress = true });
            });
        }

        /// <summary>The tile can't take the upgrade on offer, or the shop's price can't be paid.</summary>
        private static void RefusedUpgrade(Tile tile)
        {
            if (tile == null) return;
            var price = Shops.UpgradePrice;
            if (price != null && !price.CanAfford)
            {
                var state = Prompts.Read(price);
                Speech.Raise(() => new Told(state) { AnswersKeyPress = true });
            }
            else if (!tile.TileIsEnabled && !string.IsNullOrEmpty(tile.ExtraInfo))
            {
                var reason = tile.ExtraInfo;
                Speech.Raise(() => new Told(reason) { AnswersKeyPress = true });
            }
        }

        [HarmonyPatch(typeof(HeroAttackQueue), nameof(HeroAttackQueue.TileAdded))]
        private static class TileQueued
        {
            private static void Postfix(HeroAttackQueue __instance, Tile tile) => Hook.Run("tile", () =>
            {
                // The game also calls this as tiles change places within the queue.
                if (!Board.InFight || !(tile.TileContainerOrigin is HandTileContainer)) return;
                var name = tile.Attack.Name;
                int place = __instance.TCC.Containers.IndexOf(tile.TileContainer) + 1;
                Speech.Raise(() => new Core.TileQueued { Name = name, Place = place });
                Focus.Follow();
            });
        }

        /// <summary>Back to the hand. The tile is named here because the focus moves on to another.</summary>
        [HarmonyPatch(typeof(AttackQueueTileContainer), nameof(AttackQueueTileContainer.UponTileSubmit))]
        private static class TileRemoved
        {
            private static void Prefix(AttackQueueTileContainer __instance) => Hook.Run("tile", () =>
            {
                var tile = __instance.Tile;
                if (!__instance.isHero || tile == null || !tile.TileIsEnabled) return;
                var name = tile.Attack.Name;
                Speech.Raise(() => new ModNotice { Key = "tile.removed", Args = new object[] { name }, AnswersKeyPress = true });
                Focus.Follow();
            });
        }

        [HarmonyPatch(typeof(SpecialMoveCooldown), nameof(SpecialMoveCooldown.CannotPerformSpecialMoveEffect))]
        private static class SpecialMoveRefused
        {
            private static void Postfix(SpecialMoveCooldown __instance)
            {
                _reasonGiven = true;
                Speech.Raise(() => new SpecialMoveRead
                {
                    Name = Globals.Hero.SpecialAbilityName, Charge = __instance.Charge, Cooldown = __instance.Cooldown,
                });
            }
        }

        private static bool _reasonGiven;

        /// <summary>A step into someone or off the end. The game only shakes the screen.</summary>
        [HarmonyPatch(typeof(CombatManager), "HeroActionAllowed")]
        private static class StepRefused
        {
            private static void Prefix() => _reasonGiven = false;

            private static void Postfix(ActionEnum heroAction, bool __result) => Hook.Run("step", () =>
            {
                if (__result || _reasonGiven || !Board.InFight) return;
                if (heroAction != ActionEnum.MoveLeft && heroAction != ActionEnum.MoveRight) return;
                int cell = Board.Number(Globals.Hero);
                Speech.Raise(() => new ModNotice { Key = "move.blocked", Args = new object[] { cell }, AnswersKeyPress = true });
            });
        }
    }
}

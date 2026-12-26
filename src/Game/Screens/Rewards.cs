using HarmonyLib;
using Jisei.Core;

namespace Jisei
{
    /// <summary>A new tile to take, or an upgrade to put one in for. Shops offer upgrades the same way.</summary>
    internal static class Rewards
    {
        private static readonly AccessTools.FieldRef<NewTilePedestal, InputActionButtonBinder> TakeButton =
            AccessTools.FieldRefAccess<NewTilePedestal, InputActionButtonBinder>("inputActionButtonBinder");
        private static readonly AccessTools.FieldRef<TileUpgradeReward, EventTileContainer> Altar =
            AccessTools.FieldRefAccess<TileUpgradeReward, EventTileContainer>("cc");

        private static readonly AccessTools.FieldRef<NewTileReward, NewTilePedestal[]> Pedestals =
            AccessTools.FieldRefAccess<NewTileReward, NewTilePedestal[]>("newTilePedestals");

        public static void Describe(NewTilePedestal pedestal, FocusChanged e)
        {
            if (pedestal.Tile == null)
            {
                e.Parts.Add(new Phrase("cell.empty"));
                return;
            }
            e.Tile = TileReader.Read(pedestal.Tile);
            e.Details.Add(Prompts.Read(TakeButton(pedestal), new Phrase("prompt.take")));
        }

        /// <summary>The upgrade on offer: a line for what it does, longer text for some, and the price in a shop.</summary>
        public static void Offered(TileUpgrade upgrade) => Focus.Heading(Offer(upgrade, true));

        /// <summary>Says which kind of reward this is. An upgrade says so itself.</summary>
        public static void Ready()
        {
            if (Board.Room is RewardRoom room && room.Reward is NewTileReward) Focus.Heading(new Phrase("reward.new-tile"));
        }

        private static object[] Offer(TileUpgrade upgrade, bool slotEmpty)
        {
            var price = Shops.UpgradePrice;
            return new object[]
            {
                new Phrase("reward.upgrade", upgrade.Description), upgrade.Details,
                price != null && price.Value > 0 ? Prompts.Read(price) : null,
                slotEmpty ? new Phrase("reward.slot-empty") : null,
            };
        }

        /// <summary>The same, asked for. Null when none is on offer.</summary>
        public static Told OnOffer()
        {
            // The map covers it, and the game takes the text away.
            if (MapManager.Instance.mapScreen.enabled) return null;
            if (Board.Room is RewardRoom tiles && tiles.Reward is NewTileReward choice)
            {
                var offered = new Several();
                foreach (var pedestal in Pedestals(choice))
                    if (pedestal.Tile != null) offered.Parts.Add(pedestal.Tile.Attack.Name);
                return !choice.InProgress || offered.Parts.Count == 0 ? null
                    : new Told(new Phrase("reward.new-tiles", offered)) { AnswersKeyPress = true };
            }
            var reward = Board.Room is ShopRoom shop ? Shops.UpgradeOpen ? shop.TileUpgradeReward : null
                : Board.Room is RewardRoom room ? room.Reward as TileUpgradeReward : null;
            if (reward == null || reward.TileUpgrade == null || !(reward.InProgress || Board.Room is ShopRoom)) return null;
            return new Told(Offer(reward.TileUpgrade, Altar(reward).Tile == null)) { Sentences = true, AnswersKeyPress = true };
        }

        public static void Taken(Tile tile)
        {
            var name = tile.Attack.Name;
            Speech.Raise(() => new Told(new Phrase("tile.taken", name)) { AnswersKeyPress = true });
        }

        [HarmonyPatch(typeof(HandTileContainer), "TryMovingTileToEventTargetContainer")]
        private static class Placed
        {
            private static void Prefix(HandTileContainer __instance) => Hook.Run("upgrade", () =>
            {
                if (TilesManager.Instance.EventTargetContainer != null && __instance.Tile != null) Answer("tile.placed", __instance.Tile);
            });
        }

        [HarmonyPatch(typeof(EventTileContainer), nameof(EventTileContainer.UponTileSubmit))]
        private static class TakenBack
        {
            private static void Prefix(EventTileContainer __instance) => Hook.Run("upgrade", () =>
            {
                if (__instance.Tile != null) Answer("tile.removed", __instance.Tile);
            });
        }

        private static void Answer(string key, Tile tile)
        {
            var name = tile.Attack.Name;
            Speech.Raise(() => new ModNotice { Key = key, Args = new object[] { name }, AnswersKeyPress = true });
            Focus.Follow();
        }

        /// <summary>Bought something else, and the upgrade costs more than what is left. The game hands the tile back.</summary>
        [HarmonyPatch(typeof(TileUpgradeReward), nameof(TileUpgradeReward.EndEvent))]
        private static class TooDear
        {
            private static void Prefix(TileUpgradeReward __instance) => Hook.Run("upgrade", () =>
            {
                var tile = Altar(__instance).Tile;
                var price = Shops.UpgradePrice;
                if (tile == null || __instance.UpgradeAnimationInProgress || price == null || price.CanAfford) return;
                var name = tile.Attack.Name;
                var cost = Prompts.Read(price);
                Speech.Raise(() => new Told(new Phrase("tile.removed", name), cost) { Category = Category.PlayerAction });
            });
        }

        /// <summary>The upgrade is done within this call. It can change the tile, turn it into another, or use it up.
        /// Shops take money for it, and a sacrifice brings some.</summary>
        [HarmonyPatch(typeof(TileUpgradeReward), nameof(TileUpgradeReward.DecisionTaken))]
        private static class Upgraded
        {
            private static void Prefix(TileUpgradeReward __instance, out (string Name, int Coins) __state) =>
                __state = (Altar(__instance).Tile?.Attack.Name, Globals.Coins);

            private static void Postfix(TileUpgradeReward __instance, (string Name, int Coins) __state) => Hook.Run("upgrade", () =>
            {
                if (__state.Name == null) return;
                var tile = Altar(__instance).Tile;
                Speech.Raise(() => new Told(
                    tile != null ? (object)TileReader.Read(tile) : new Phrase("tile.gone", __state.Name),
                    Shops.CoinsSince(__state.Coins)) { AnswersKeyPress = true });
            });
        }

        /// <summary>Healed by a potion or a service, or paid with.</summary>
        public static void HealthChanged(int change)
        {
            if (change == 0 || !(Board.Room is ShopRoom || Board.Room is RewardRoom)
                || CombatSceneManager.Instance.CurrentMode != CombatSceneManager.Mode.reward) return;
            Speech.Raise(() => new Told(Readouts.Health()) { Category = Category.PlayerAction });
        }
    }
}

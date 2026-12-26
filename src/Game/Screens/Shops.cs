using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Jisei.Core;
using ShopStuff;
using TMPro;

namespace Jisei
{
    /// <summary>The shops along the way and the one in the camp.</summary>
    internal static class Shops
    {
        private static readonly AccessTools.FieldRef<ShopRoom, TileUpgradeInShop> UpgradeOf =
            AccessTools.FieldRefAccess<ShopRoom, TileUpgradeInShop>("tileUpgradeInShop");
        private static readonly AccessTools.FieldRef<Shop, TextMeshProUGUI> SignOf =
            AccessTools.FieldRefAccess<Shop, TextMeshProUGUI>("shopNameTextMesh");
        private static readonly AccessTools.FieldRef<Shop, List<ShopItemSlotUI>> SlotsOf =
            AccessTools.FieldRefAccess<Shop, List<ShopItemSlotUI>>("shopItemSlotUIs");
        private static readonly AccessTools.FieldRef<ShopItemUI, bool> IsBought =
            AccessTools.FieldRefAccess<ShopItemUI, bool>("alreadyBought");

        public static Price UpgradePrice => Board.Room is ShopRoom room && UpgradeOf(room) != null ? UpgradeOf(room).price : null;

        private static readonly AccessTools.FieldRef<TileUpgradeInShop, bool> InProgress =
            AccessTools.FieldRefAccess<TileUpgradeInShop, bool>("inProgress");

        public static bool UpgradeOpen => Board.Room is ShopRoom room && UpgradeOf(room) != null && InProgress(UpgradeOf(room));

        /// <summary>What there is now, or null when it is the same as before.</summary>
        public static object CoinsSince(int before) => Globals.Coins == before ? null
            : Globals.Coins < before ? (object)new Phrase("shop.left", Money(Currency.Coins)) : Money(Currency.Coins);

        public static void Begins()
        {
            var place = Progression.Instance.CurrentLocation;
            Focus.HeadingFirst(place is ShopLocation ? place.Name : SignOf(((ShopRoom)Board.Room).Shop).text, Money(Currency.Coins));
        }

        public static void CampShopBegins()
        {
            if (Board.Room is CampRoom camp) Focus.HeadingFirst(SignOf(camp.UnlocksShop).text, Money(Currency.Skulls));
        }

        public static Amount Money(Currency currency) => new Amount
        {
            Currency = currency, Value = currency == Currency.Skulls ? Globals.KillCount : Globals.Coins,
        };

        public static void Describe(ShopItemUI item, FocusChanged e)
        {
            var data = item.shopItemData;
            e.Parts.Add(data.Name);
            e.Parts.Add(data.ItemTypeName);
            if (item.price.Value >= 0) e.Parts.Add(Prompts.Read(item.price));
            e.Details.Add(data.Description);
        }

        /// <summary>Slots with a lock on them, of the shop the player is in.</summary>
        public static int LockedSlots()
        {
            var shop = Board.Room is ShopRoom room ? room.Shop : Camp.Here ? ((CampRoom)Board.Room).UnlocksShop : null;
            return shop == null ? 0 : SlotsOf(shop).Count(s => s.spirteRenderer.enabled && s.spirteRenderer.sprite == s.locked);
        }

        [HarmonyPatch(typeof(ShopItemUI), nameof(ShopItemUI.Submit))]
        private static class Refused
        {
            private static void Prefix(ShopItemUI __instance) => Hook.Run("shop", () =>
            {
                if (!__instance.Interactable || IsBought(__instance) || __instance.price.CanAfford) return;
                var price = Prompts.Read(__instance.price);
                Speech.Raise(() => new Told(price) { AnswersKeyPress = true });
            });
        }

        [HarmonyPatch(typeof(ShopItemUI), "Buy")]
        private static class Bought
        {
            private static void Prefix(ShopItemUI __instance, out (Currency Paid, int Coins) __state) =>
                __state = (Prompts.Kind(__instance.price.Currency), Globals.Coins);

            private static void Postfix(ShopItemUI __instance, (Currency Paid, int Coins) __state) => Hook.Run("shop", () =>
            {
                var name = __instance.shopItemData.Name;
                Speech.Raise(() =>
                {
                    var told = new Told(new Phrase("shop.bought", name)) { AnswersKeyPress = true };
                    // Health paid is told as a change of health.
                    if (__state.Paid == Currency.MaxHealth) told.Parts.Add(Readouts.Health());
                    else if (__state.Paid != Currency.Health) told.Parts.Add(new Phrase("shop.left", Money(__state.Paid)));
                    // Some services pay in coins.
                    if (__state.Paid != Currency.Coins) told.Parts.Add(CoinsSince(__state.Coins));
                    return told;
                });
            });
        }

        [HarmonyPatch(typeof(Potion), nameof(Potion.SellConsumable))]
        private static class Sold
        {
            private static void Prefix(Potion __instance, out bool __state) => __state = __instance.AlreadyUsed;

            private static void Postfix(Potion __instance, bool __state) => Hook.Run("shop", () =>
            {
                if (__state) return;
                var name = __instance.Name;
                Speech.Raise(() => new Told(new Phrase("shop.sold", name), Money(Currency.Coins)) { AnswersKeyPress = true });
                Focus.Follow();
            });
        }
    }
}

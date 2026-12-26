using HarmonyLib;
using Jisei.Core;

namespace Jisei
{
    /// <summary>The game's own events outside fights. It builds a new EventsManager with each scene, and the
    /// subscriptions die with it.</summary>
    [HarmonyPatch(typeof(EventsManager), "Awake")]
    internal static class Listen
    {
        private static void Postfix(EventsManager __instance)
        {
            if (EventsManager.Instance != __instance) return;
            __instance.RoomBegin.AddListener(room => Review.Restart());
            __instance.ArchiveClosed.AddListener(Review.Restart);
            __instance.BeginHeroSelection.AddListener(Review.Restart);
            __instance.EndHeroSelection.AddListener(Review.Restart);
            __instance.NewHeroSelected.AddListener(Camp.HeroChosen);
            __instance.NewDifficultySelected.AddListener(Camp.DayChosen);
            __instance.MapOpened.AddListener(() => Hook.Run("map", MapReader.Opened));
            __instance.MapClosed.AddListener(MapReader.Closed);
            __instance.MapCurrentLocationCleared.AddListener(MapReader.PlaceCleared);
            __instance.BeginTileUpgradeMode.AddListener(upgrade => Hook.Run("upgrade", () => Rewards.Offered(upgrade)));
            __instance.RewardReady.AddListener(() => Hook.Run("reward", Rewards.Ready));
            __instance.NewTilePicked.AddListener(tile => Hook.Run("reward", () => Rewards.Taken(tile)));
            __instance.HeroHPUpdateDetailed.AddListener(change => Hook.Run("health", () => Rewards.HealthChanged(change.actualDeltaHP)));
            __instance.ShopBegin.AddListener(() => Hook.Run("shop", Shops.Begins));
            __instance.UnlocksShopBegin.AddListener(() => Hook.Run("shop", Shops.CampShopBegins));
            __instance.HeroStampObtained.AddListener(stamp => Hook.Run("stamp", () => EndOfRun.StampObtained(stamp)));
            __instance.InfoModeEnabled.AddListener(() => Hook.Run("info", () =>
            {
                Focus.Heading(Camp.Term("Info"));
                Focus.ByPlayer();
            }));
        }
    }
}

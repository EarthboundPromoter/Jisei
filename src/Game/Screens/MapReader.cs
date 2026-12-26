using System.Linq;
using HarmonyLib;
using Jisei.Core;

namespace Jisei
{
    /// <summary>The map between places. What lies under a cloud is never named.</summary>
    internal static class MapReader
    {
        public static void Describe(MapLocation place, FocusChanged e)
        {
            _told = Facts(place);
            var map = MapManager.Instance.map;
            e.Parts.Add(place.location.Name);
            if (place == map.CurrentMapLocation) e.Parts.Add(new Phrase("map.here"));
            if (place.Reachable) e.Parts.Add(new Phrase("map.reachable"));
            if (place.Cleared) e.Parts.Add(Camp.Term("Cleared"));

            var next = new Several();
            bool covered = false;
            foreach (var path in map.Connections.Where(c => c.start == place && c.IsWalkable))
            {
                if (path.end.Uncovered) next.Parts.Add(path.end.location.Name);
                else covered = true;
            }
            if (covered) next.Parts.Add(new Phrase("map.covered"));
            if (next.Parts.Count > 0) e.Parts.Add(new Phrase("map.leads-to", next));
        }

        private static bool _asked;

        public static void Opened()
        {
            Focus.Heading(Camp.Term("Map"));
            if (_asked) Focus.ByPlayer();
        }

        public static void Closed()
        {
            if (_asked) Focus.ByPlayer();
        }

        /// <summary>The focus may already be on the next place when the clouds lift.</summary>
        public static void PlaceCleared() => Focus.Retell(target => target is MapLocation place && Facts(place) != _told, cuts: false);

        private static string _told;

        /// <summary>What a description of the place depends on, to tell whether it would come out different now.</summary>
        private static string Facts(MapLocation place) => place.name + place.Reachable + place.Cleared + string.Concat(
            MapManager.Instance.map.Connections.Where(c => c.start == place && c.IsWalkable).Select(c => c.end.Uncovered));

        /// <summary>The player opens the map only to look. When a place is done, the game opens it. The key can also do
        /// nothing, as it does during a turn.</summary>
        [HarmonyPatch(typeof(MapManager), nameof(MapManager.OpenOrCloseMap))]
        private static class Asked
        {
            private static void Prefix() => _asked = true;

            private static void Finalizer() => _asked = false;
        }

        [HarmonyPatch(typeof(MapLocation), nameof(MapLocation.Submit))]
        private static class Refused
        {
            private static void Prefix(MapLocation __instance) => Hook.Run("map", () =>
            {
                if (!__instance.Reachable && !MapManager.Instance.map.MovingInProgress)
                    Speech.Raise(() => new ModNotice { Key = "map.not-reachable", AnswersKeyPress = true });
            });
        }

        [HarmonyPatch(typeof(Map), nameof(Map.SelectLocation))]
        private static class Leaves
        {
            private static void Postfix(MapLocation mapLocation, bool __result)
            {
                if (__result) Speech.Raise(() => new Told(new Phrase("map.going", mapLocation.location.Name)) { AnswersKeyPress = true });
            }
        }
    }
}

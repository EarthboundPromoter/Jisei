using System;
using System.Collections.Generic;
using AgentEnums;
using HarmonyLib;
using Jisei.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Jisei
{
    /// <summary>The camp's record of quests, tiles, skills and numbers.</summary>
    internal static class Archive
    {
        private static readonly AccessTools.FieldRef<MetaProgressionUIPage, TextMeshProUGUI> TitleOf =
            AccessTools.FieldRefAccess<MetaProgressionUIPage, TextMeshProUGUI>("pageNameTMPro");
        private static readonly AccessTools.FieldRef<MetaProgressionUIPage, TextMeshProUGUI> ProgressOf =
            AccessTools.FieldRefAccess<MetaProgressionUIPage, TextMeshProUGUI>("progressTMPro");
        private static readonly Func<TileArchiveSlot, Tile> TileIn =
            AccessTools.MethodDelegate<Func<TileArchiveSlot, Tile>>(AccessTools.PropertyGetter(typeof(TileArchiveSlot), "Tile"));
        private static readonly AccessTools.FieldRef<QuestUI, Quest> QuestOf = AccessTools.FieldRefAccess<QuestUI, Quest>("quest");
        private static readonly AccessTools.FieldRef<StatsEntryUI, TextMeshProUGUI> EntryName =
            AccessTools.FieldRefAccess<StatsEntryUI, TextMeshProUGUI>("nameTMPro");
        private static readonly AccessTools.FieldRef<StatsEntryUI, TextMeshProUGUI> EntryValue =
            AccessTools.FieldRefAccess<StatsEntryUI, TextMeshProUGUI>("valueTMPro");
        private static readonly AccessTools.FieldRef<StatsHeroMaxDay, HeroEnum> DayHero =
            AccessTools.FieldRefAccess<StatsHeroMaxDay, HeroEnum>("heroEnum");
        private static readonly AccessTools.FieldRef<StatsHeroMaxDay, TextMeshProUGUI> DayValue =
            AccessTools.FieldRefAccess<StatsHeroMaxDay, TextMeshProUGUI>("valueTMPro");
        private static readonly AccessTools.FieldRef<StatsHeroMaxDay, Image> DayPicture =
            AccessTools.FieldRefAccess<StatsHeroMaxDay, Image>("image");

        /// <summary>The page is already the one in front: choosing a tab opens it.</summary>
        public static void Describe(TabsButton tab, FocusChanged e)
        {
            var page = tab.tabsGroup.objectsToSwap[tab.transform.GetSiblingIndex()].GetComponent<MetaProgressionUIPage>();
            e.Parts.Add(MenuReader.Shown(TitleOf(page)));
            if (ProgressOf(page).gameObject.activeInHierarchy) e.Parts.Add(new Counted { Text = ProgressOf(page).text });
            if (page.NumberOfPages > 1) e.Parts.Add(PageNumber(page));
            Review.Restart();
            if (!(page is StatsPage stats)) return;
            foreach (var line in Lines(stats)) e.Details.Add(line);
        }

        public static void Describe(TileArchiveSlot slot, FocusChanged e)
        {
            var tile = TileIn(slot);
            if (tile == null)
            {
                e.Parts.Add(Camp.Term("Locked"));
                return;
            }
            e.Tile = TileReader.Read(tile);
            e.Tile.ShowsLevel = false;
        }

        public static void Describe(QuestUI shown, FocusChanged e)
        {
            var quest = QuestOf(shown);
            e.Parts.Add(quest.Unveiled ? (object)quest.Name : new Phrase("quest.hidden"));
            e.Parts.Add(new Phrase(quest.IsCompleted ? "quest.completed" : "quest.open"));
            if (quest.Unveiled) e.Details.Add(quest.Description);
        }

        private static Phrase PageNumber(MetaProgressionUIPage page) =>
            new Phrase("archive.page", new Counted { Text = page.CurrentPage + 1 + "/" + page.NumberOfPages });

        /// <summary>The focus lands on the new page a moment later.</summary>
        [HarmonyPatch(typeof(MetaProgressionUIPage), nameof(MetaProgressionUIPage.CallOnEntryAfterWaitingForAFewUpdates))]
        private static class PageTurned
        {
            private static void Postfix(MetaProgressionUIPage __instance) =>
                Hook.Run("archive", () => Focus.HeadingForNextLanding(PageNumber(__instance)));
        }

        // ---- the page of numbers ----

        /// <summary>The Stats page's lines from the top, or nothing when it isn't open.</summary>
        public static List<object> StatsLines()
        {
            var page = Camp.Here ? Board.Room.GetComponentInChildren<StatsPage>() : null;
            return page == null ? new List<object>() : Lines(page);
        }

        private static List<object> Lines(StatsPage page)
        {
            var lines = new List<object>();
            Walk(page.transform.Find("Content"), lines);
            return lines;
        }

        private static void Walk(Transform parent, List<object> lines)
        {
            foreach (Transform child in parent)
            {
                if (!child.gameObject.activeSelf) continue;
                var entry = child.GetComponent<StatsEntryUI>();
                var day = child.GetComponent<StatsHeroMaxDay>();
                var text = child.GetComponent<TextMeshProUGUI>();
                if (entry != null) lines.Add(new Phrase("stats.entry", EntryName(entry).text, EntryValue(entry).text));
                else if (day != null)
                {
                    // A hero not yet unlocked is a black shape.
                    var name = DayPicture(day).color == Color.black
                        ? Camp.Term("Locked") : ((CampRoom)Board.Room).HeroSelection.HeroName(DayHero(day));
                    lines.Add(new Phrase("stats.entry", name, DayValue(day).text));
                }
                else if (text != null) lines.Add(MenuReader.Shown(text));
                else Walk(child, lines);
            }
        }
    }
}

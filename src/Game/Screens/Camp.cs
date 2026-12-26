using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Jisei.Core;
using ProgressionEnums;
using TMPro;
using UnityEngine.UI;
using Utils;

namespace Jisei
{
    /// <summary>The camp: a board of its own, where some cells open something, and the choice of hero, day and deck.</summary>
    internal static class Camp
    {
        private static readonly AccessTools.FieldRef<InteractiveCell, TextMeshProUGUI> NameUnder =
            AccessTools.FieldRefAccess<InteractiveCell, TextMeshProUGUI>("textUnderCell");
        private static readonly AccessTools.FieldRef<DaySelection, TextMeshProUGUI> DayText =
            AccessTools.FieldRefAccess<DaySelection, TextMeshProUGUI>("dayText");
        private static readonly AccessTools.FieldRef<StartingDeckSelection, TextMeshProUGUI> DeckNumber =
            AccessTools.FieldRefAccess<StartingDeckSelection, TextMeshProUGUI>("deckIndexText");
        private static readonly AccessTools.FieldRef<StartingDeckSelection, LockedDeckUI> LockedDeck =
            AccessTools.FieldRefAccess<StartingDeckSelection, LockedDeckUI>("lockedDeckUI");
        private static readonly AccessTools.FieldRef<StartingDeckSelection, MyButton> RerollButton =
            AccessTools.FieldRefAccess<StartingDeckSelection, MyButton>("rerollDeckButton");
        private static readonly AccessTools.FieldRef<HeroStampUI, Hero> StampHero =
            AccessTools.FieldRefAccess<HeroStampUI, Hero>("hero");
        private static readonly AccessTools.FieldRef<HeroStampsDays, Image[]> Medals =
            AccessTools.FieldRefAccess<HeroStampsDays, Image[]>("daysImages");

        public static bool Here => Globals.InCamp && Board.Room is CampRoom;

        public static string Term(string key) => LocalizationUtils.LocalizedString("Terms", key);

        // ---- the cells ----

        private static string NameOf(Cell cell) => cell is InteractiveCell opens
            ? MenuReader.Shown(NameUnder(opens))?.TrimEnd(' ', '>') : null;

        /// <summary>The shop has something new that can be paid for.</summary>
        private static bool HasNews(Cell cell)
        {
            var mark = Board.Room.GetComponentInChildren<ExclamationMark>();
            return mark != null && cell.NofityAgentEnters.Contains(mark.gameObject)
                && mark.GetComponent<UnityEngine.Animator>().GetBool("Visible");
        }

        private static List<object> Describe(int number)
        {
            var cell = Board.Cells[number - 1];
            var name = NameOf(cell);
            var parts = new List<object> { number, string.IsNullOrEmpty(name) ? (object)new Phrase("cell.empty") : name };
            if (HasNews(cell)) parts.Add(new Phrase("camp.news"));
            return parts;
        }

        /// <summary>A cell the player asked about.</summary>
        public static SpeechEvent ReadCell(int number)
        {
            var told = new Told(Describe(number).ToArray()) { AnswersKeyPress = true };
            if (Board.Number(Globals.Hero) == number) told.Parts.Add(new Phrase("fighter.you"));
            return told;
        }

        [HarmonyPatch(typeof(CampRoom), nameof(CampRoom.Begin))]
        private static class Arrives
        {
            private static void Postfix() => Hook.Run("camp", () =>
            {
                Review.NewFight();
                Speech.Raise(() =>
                {
                    if (!Here) return null;
                    var told = new Told(Progression.Instance.CurrentLocation.Name, new Phrase("camp.you-at", Board.Number(Globals.Hero)));
                    for (int i = 0; i < Board.Cells.Length; i++)
                    {
                        var name = NameOf(Board.Cells[i]);
                        if (!string.IsNullOrEmpty(name)) told.Parts.Add(new Phrase("marker.at", name, i + 1));
                        if (HasNews(Board.Cells[i])) told.Parts.Add(new Phrase("marker.at", new Phrase("camp.news"), i + 1));
                    }
                    return told;
                });
            });
        }

        /// <summary>Another hero is put on the same cell when one is chosen. That is no step.</summary>
        [HarmonyPatch(typeof(Agent), nameof(Agent.Cell), MethodType.Setter)]
        private static class Steps
        {
            private static void Prefix(Agent __instance, out Cell __state) => __state = __instance.Cell;

            private static void Postfix(Agent __instance, Cell __state) => Hook.Run("camp", () =>
            {
                if (!Here || __instance != Globals.Hero || __state == null || __instance.Cell == __state) return;
                int index = Array.IndexOf(Board.Cells, __instance.Cell);
                if (index < 0) return;
                Speech.Raise(() => !Here ? null
                    : new Told(Describe(index + 1).ToArray()) { Category = Category.Focus, AnswersKeyPress = true });
            });
        }

        // ---- the choice of hero ----

        public static void DescribeHero(FocusChanged e)
        {
            var hero = Globals.Hero;
            // The game shows a dark shape and no name.
            if (!hero.Unlocked)
            {
                e.Parts.Add(Term("Locked"));
                e.Details.Add(Globals.Demo ? Term("NotAvailableInDemo") : hero.QuestForUnlocking?.Description);
                return;
            }
            e.Parts.Add(hero.Name);
            e.Parts.Add(new Phrase("fighter.health", hero.AgentStats.HP, hero.AgentStats.maxHP));
            if (hero.SpecialMove.IsEnabled) e.Details.Add(hero.SpecialAbilityDescription);
        }

        public static void DescribeDay(DaySelection day, FocusChanged e)
        {
            e.Parts.Add(DayText(day).text);
            if (Globals.Day <= Globals.Hero.CharacterSaveData.bestDay) e.Parts.Add(Term("Cleared"));
            if (Globals.Day > 1) e.Details.Add(day.InfoBoxText);
        }

        public static void DescribeDeck(StartingDeckSelection decks, FocusChanged e)
        {
            var hero = Globals.Hero;
            // The focus can come here although the choice of deck is hidden.
            if (!hero.Unlocked)
            {
                e.Parts.Add(Term("Locked"));
                return;
            }
            e.Parts.Add(new Phrase("deck.number", new Counted { Text = DeckNumber(decks).text }));
            if (hero.IsDeckUnlocked()) e.Parts.Add(DeckTiles());
            else e.Details.Add(LockedDeck(decks).InfoBoxText);
            if (hero.IsDeckUnlocked() && hero.DeckIndex == StartingDeckSelection.iRandomDeck)
                e.Details.Add(TextUitls.ReplaceTags(LocalizationUtils.LocalizedString("Metaprogression", "RandomDeckDescription")));
        }

        private static Several DeckTiles()
        {
            var tiles = new Several();
            foreach (var tile in TilesManager.Instance.Deck) tiles.Parts.Add(tile.Attack.Name);
            return tiles;
        }

        public static void DescribeStamp(HeroStampUI stamp, FocusChanged e)
        {
            var challenge = stamp.stampChallenge;
            var hero = StampHero(stamp);
            var rank = hero == null ? HeroStampRank.noRank : hero.CharacterSaveData.GetHeroStampRank(challenge.HeroStampEnum);
            e.Parts.Add(NameOf(challenge, rank));
            e.Parts.Add(new Phrase(rank == HeroStampRank.noRank ? "stamp.not-earned" : "stamp.earned"));
            e.Details.Add(challenge.Description);
            if (hero != null && challenge.ShowUltimateDescription) e.Details.Add(challenge.UltimateDescription);
        }

        public static string NameOf(HeroStampChallenge challenge, HeroStampRank rank) =>
            rank == HeroStampRank.ultimate ? string.Format(Term("Ultimate"), challenge.StampName) : challenge.StampName;

        /// <summary>The row of medals beside the stamps.</summary>
        public static Phrase DaysCleared(HeroStampsDisplay display) => new Phrase("days.cleared", new Counted
        {
            Text = Math.Max(0, Globals.Hero.CharacterSaveData.bestDay) + "/" + Medals(display.HeroStampsDays).Length,
        });

        [HarmonyPatch(typeof(HeroStampsDisplay), nameof(HeroStampsDisplay.OnEntry))]
        private static class StampsEntered
        {
            private static void Prefix(HeroStampsDisplay __instance) =>
                Hook.Run("stamps", () => Focus.Heading(DaysCleared(__instance)));
        }

        // ---- choices that change what is focused, not where the focus is ----

        public static void HeroChosen() => Focus.Retell(target => target is HeroSelectorFrame);
        public static void DayChosen() => Focus.Retell(target => target is DaySelection);

        [HarmonyPatch(typeof(StartingDeckSelection))]
        private static class DeckChosen
        {
            [HarmonyPatch("UpdateDeck"), HarmonyPostfix]
            private static void Updated() => Focus.Retell(IsDeck);

            [HarmonyPatch(nameof(StartingDeckSelection.RerollDeck)), HarmonyPostfix]
            private static void Rerolled(StartingDeckSelection __instance) => Hook.Run("deck", () =>
            {
                Speech.Raise(() => new Told(DeckTiles()) { AnswersKeyPress = true });
                Prompts.TellAgain(RerollButton(__instance));
            });

            private static bool IsDeck(UINavigation.INavigationTarget target) =>
                target is MyButton button && button != null && button.GetComponentInParent<StartingDeckSelection>() != null;
        }

        /// <summary>The end of the list of days, or a choice that isn't open yet. The press is still answered.</summary>
        [HarmonyPatch(typeof(MyButton), nameof(MyButton.PressFromCode))]
        private static class Refused
        {
            private static void Prefix(MyButton __instance) => Hook.Run("button", () =>
            {
                if (!__instance.Interactable) Focus.Retell(target => true);
            });
        }
    }
}

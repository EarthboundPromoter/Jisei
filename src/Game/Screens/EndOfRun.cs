using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Jisei.Core;
using ProgressionEnums;
using TMPro;

namespace Jisei
{
    /// <summary>Victory or death, piece by piece as the game brings it up.</summary>
    internal static class EndOfRun
    {
        private static readonly AccessTools.FieldRef<GameOverScreen, TextMeshProUGUI> ResultOf =
            AccessTools.FieldRefAccess<GameOverScreen, TextMeshProUGUI>("kanjiMeaningText");
        private static readonly AccessTools.FieldRef<GameOverScreen, TextMeshProUGUI> StoryOf =
            AccessTools.FieldRefAccess<GameOverScreen, TextMeshProUGUI>("mainText");
        private static readonly AccessTools.FieldRef<GameOverScreen, MyButton> CampButton =
            AccessTools.FieldRefAccess<GameOverScreen, MyButton>("campButton");
        private static readonly AccessTools.FieldRef<GameOverScreen, HeroStampsDisplay> StampsOf =
            AccessTools.FieldRefAccess<GameOverScreen, HeroStampsDisplay>("heroStampsDisplay");

        private static GameOverScreen _screen;
        private static bool _resultShown, _storyShown;

        /// <summary>What stands on the screen, or nothing while the run goes on.</summary>
        public static List<object> Lines()
        {
            var lines = new List<object>();
            if (_screen == null) return lines;
            if (_resultShown) lines.Add(ResultOf(_screen).text);
            if (_storyShown && !string.IsNullOrEmpty(StoryOf(_screen).text)) lines.Add(StoryOf(_screen).text);
            return lines;
        }

        [HarmonyPatch(typeof(GameOverScreen), nameof(GameOverScreen.GameOver))]
        private static class Ends
        {
            private static void Postfix(GameOverScreen __instance)
            {
                _screen = __instance;
                _resultShown = _storyShown = false;
                Review.Restart();
            }
        }

        /// <summary>The word is set early and stamped on the screen later. The game's animation calls this as it lands.</summary>
        [HarmonyPatch(typeof(GameOverScreen), nameof(GameOverScreen.KanjiSound))]
        private static class ResultAppears
        {
            private static void Postfix(GameOverScreen __instance)
            {
                _resultShown = true;
                Speech.Raise(() => new TextShown { Text = ResultOf(__instance).text });
            }
        }

        /// <summary>The sentence about how the run ended comes up together with the button that leads out.</summary>
        [HarmonyPatch(typeof(MyButton), nameof(MyButton.Appear))]
        private static class StoryAppears
        {
            private static void Postfix(MyButton __instance) => Hook.Run("end of run", () =>
            {
                if (_screen == null || _storyShown || CampButton(_screen) != __instance) return;
                _storyShown = true;
                Speech.Raise(() => new TextShown { Text = StoryOf(_screen).text });
            });
        }

        /// <summary>The game renames a score only when it is a new record.</summary>
        [HarmonyPatch(typeof(ScoreUI), nameof(ScoreUI.GameOver))]
        private static class NewRecord
        {
            private static void Prefix(ScoreUI __instance, out string __state) => __state = __instance.textTMPro.text;

            private static void Postfix(ScoreUI __instance, string __state)
            {
                if (__instance.textTMPro.text != __state) Speech.Raise(() => new Told(Readouts.Score(__instance)));
            }
        }

        [HarmonyPatch(typeof(HeroStampsDays), nameof(HeroStampsDays.TriggerNewHighestDayEffect))]
        private static class NewDay
        {
            private static void Postfix(int day) =>
                Speech.Raise(() => new Told(string.Format(Camp.Term("Day"), day), Camp.Term("Cleared")));
        }

        public static void StampObtained(HeroStamp stamp)
        {
            if (_screen == null) return;
            var challenge = StampsOf(_screen).stamps.Select(s => s.stampChallenge).FirstOrDefault(c => c.HeroStampEnum == stamp);
            if (challenge == null) return;
            var rank = Globals.Hero.CharacterSaveData.GetHeroStampRank(stamp);
            Speech.Raise(() => new Told(new Phrase("stamp.new", Camp.NameOf(challenge, rank))));
        }
    }
}

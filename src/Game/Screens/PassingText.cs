using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Jisei.Core;
using TMPro;
using UnityEngine;

namespace Jisei
{
    /// <summary>Text that comes up by itself and goes away again.</summary>
    internal static class PassingText
    {
        private static void Announce(string text)
        {
            if (!string.IsNullOrEmpty(text)) Speech.Raise(() => new TextShown { Text = text });
        }

        /// <summary>They wait for each other, so each is told as it slides in and not when it is sent.</summary>
        [HarmonyPatch(typeof(Notifications), "MoveCanvasToPosition")]
        private static class Notified
        {
            private static readonly AccessTools.FieldRef<Notifications, Vector3> ShownAt =
                AccessTools.FieldRefAccess<Notifications, Vector3>("initialLocalPosition");

            private static void Prefix(Notifications __instance, Vector3 targetPosition) => Hook.Run("notification", () =>
            {
                if (targetPosition == ShownAt(__instance)) Announce(__instance.text.text);
            });
        }

        [HarmonyPatch(typeof(FightBanner))]
        private static class Banner
        {
            [HarmonyPatch(nameof(FightBanner.BeginFightTransition)), HarmonyPostfix]
            private static void Begins(Room room) => Hook.Run("banner", () => Announce(room.BannerTextBegin));

            [HarmonyPatch(nameof(FightBanner.EndFightTransition)), HarmonyPostfix]
            private static void Ends(Room room) => Hook.Run("banner", () => Announce(room.BannerTextEnd));
        }

        [HarmonyPatch(typeof(UnlockBanner), nameof(UnlockBanner.Initialize))]
        private static class Unlocked
        {
            private static void Postfix(string text) => Announce(text);
        }

        /// <summary>A boss whose fight is a play has a curtain with the act's title.</summary>
        [HarmonyPatch(typeof(MakuEffect), nameof(MakuEffect.CurtainDown))]
        private static class Curtain
        {
            private static void Postfix(string title) => Announce(title);
        }

        [HarmonyPatch(typeof(MapLocationCompletionEffect), "Start")]
        private static class PlaceDone
        {
            private static readonly AccessTools.FieldRef<MapLocationCompletionEffect, TextMeshProUGUI> TextOf =
                AccessTools.FieldRefAccess<MapLocationCompletionEffect, TextMeshProUGUI>("text");

            private static void Postfix(MapLocationCompletionEffect __instance) => Announce(TextOf(__instance).text);
        }

        [HarmonyPatch(typeof(MetacurrencyRewardEffect), nameof(MetacurrencyRewardEffect.SetValue))]
        private static class SkullsGained
        {
            private static void Postfix(int value) => Hook.Run("skulls", () => Recorder.After(() => new Told(
                new Phrase("pickup.taken", new Amount { Currency = Currency.Skulls, Value = value })) { Category = Category.Pickup }));
        }

        // ---- speech bubbles ----

        private static readonly AccessTools.FieldRef<DioramaCharacters, Transform> LeftSpeaker =
            AccessTools.FieldRefAccess<DioramaCharacters, Transform>("dialogueBoxPosition_L");

        /// <summary>In the scenes between runs two people talk who are never named, so each is known by their side. Every
        /// line there follows a key press.</summary>
        [HarmonyPatch(typeof(DialogueBox), nameof(DialogueBox.Open))]
        private static class Speaks
        {
            private static void Postfix(DialogueBox __instance, string text) => Hook.Run("dialogue", () =>
            {
                var agent = __instance.GetComponentInParent<Agent>();
                var scene = __instance.GetComponentInParent<DioramaCharacters>();
                var speaker = agent != null ? agent.Name
                    : scene != null ? Camp.Term(__instance.transform.IsChildOf(LeftSpeaker(scene)) ? "Left" : "Right") : null;
                Func<SpeechEvent> said = () => new DialogueShown { Speaker = speaker, Text = text, FollowsKeyPress = scene != null };
                // A shopkeeper speaks in the frame the shop opens, and the shop's name goes first.
                if (scene != null) Speech.Raise(said);
                else Speech.RaiseLast(said);
            });
        }

        private static readonly AccessTools.FieldRef<DioramaManager, CanvasGroup> AnyKey =
            AccessTools.FieldRefAccess<DioramaManager, CanvasGroup>("pressAnyKeyCanvasGroup");
        private static DioramaManager _toldAnyKey;

        /// <summary>It comes back after every line. Once is enough.</summary>
        [HarmonyPatch(typeof(DioramaManager), nameof(DioramaManager.SetPressAnyKeyVisible))]
        private static class AnyKeyShown
        {
            private static void Postfix(DioramaManager __instance, bool value) => Hook.Run("scene", () =>
            {
                if (!value || _toldAnyKey == __instance) return;
                _toldAnyKey = __instance;
                Speech.Raise(() => new TextShown { Text = MenuReader.Shown(AnyKey(__instance).GetComponentInChildren<TextMeshProUGUI>()) });
            });
        }

        // ---- the credits ----

        [HarmonyPatch(typeof(CreditsTextBlock), "Start")]
        private static class CreditsRoll
        {
            private static readonly AccessTools.FieldRef<CreditsTextBlock, TextMeshProUGUI> HeaderOf =
                AccessTools.FieldRefAccess<CreditsTextBlock, TextMeshProUGUI>("header");
            private static readonly AccessTools.FieldRef<CreditsTextBlock, TextMeshProUGUI> TextOf =
                AccessTools.FieldRefAccess<CreditsTextBlock, TextMeshProUGUI>("text");
            private static readonly List<CreditsTextBlock> Blocks = new List<CreditsTextBlock>();

            private static void Postfix(CreditsTextBlock __instance)
            {
                if (Blocks.Count == 0) Pump.AtFrameEnd(TellAll);
                Blocks.Add(__instance);
            }

            /// <summary>All of them come at once, in no order. One is for the last day only, and hidden otherwise.</summary>
            private static void TellAll()
            {
                var blocks = Blocks.Where(b => b != null && b.gameObject.activeSelf).OrderBy(b => b.transform.GetSiblingIndex()).ToList();
                Blocks.Clear();
                foreach (var block in blocks)
                    Speech.Raise(() => new Told(HeaderOf(block).text, TextOf(block).text) { Sentences = true });
            }
        }
    }
}

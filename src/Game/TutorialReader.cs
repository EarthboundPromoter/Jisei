using System;
using System.Collections;
using HarmonyLib;
using Jisei.Core;
using TMPro;
using UnityEngine;

namespace Jisei
{
    /// <summary>The tutorial's panels, its teacher's speech bubbles, and the mark on the cell that leads on.</summary>
    internal static class TutorialReader
    {
        private static readonly Func<TutorialRoom, TutorialStep> CurrentStep =
            AccessTools.MethodDelegate<Func<TutorialRoom, TutorialStep>>(AccessTools.PropertyGetter(typeof(TutorialRoom), "CurrentStep"));
        private static readonly Func<ButtonPrompt, string> PromptPath =
            AccessTools.MethodDelegate<Func<ButtonPrompt, string>>(AccessTools.PropertyGetter(typeof(ButtonPrompt), "BindingPath"));
        private static readonly AccessTools.FieldRef<ButtonPrompt, TextMeshProUGUI> PromptText =
            AccessTools.FieldRefAccess<ButtonPrompt, TextMeshProUGUI>("text");

        private static TutorialGoToNextStep _marker;

        /// <summary>The words over the marked cell, if it is this one.</summary>
        public static string MarkerAt(int cell) =>
            _marker != null && Board.NumberAt(_marker.transform.position) == cell ? _marker.InfoBoxText : null;

        [HarmonyPatch(typeof(TutorialRoom), "EnableCurrentStep")]
        private static class StepBegins
        {
            private static void Postfix(TutorialRoom __instance) => Hook.Run("tutorial", () =>
            {
                var step = CurrentStep(__instance);
                if (step.HasPanel) Pump.Run(ReadOnceShown(step));
            });
        }

        /// <summary>A panel holds a version for each kind of control, and those that don't apply hide themselves as
        /// they start, on the next frame.</summary>
        private static IEnumerator ReadOnceShown(TutorialStep step)
        {
            yield return null;
            Speech.Raise(() => step == null ? null : Read(step));
        }

        private static PanelShown Read(TutorialStep step)
        {
            var root = step.transform.Find("Panel");
            if (root == null || !root.gameObject.activeInHierarchy) return null;
            var panel = new PanelShown();
            var header = root.Find("Header");
            if (header != null) panel.Title = MenuReader.Shown(header.GetComponent<TextMeshProUGUI>());
            var content = root.Find("Content");
            if (content != null) ReadParts(content, panel);
            return panel;
        }

        private static void ReadParts(Transform parent, PanelShown panel)
        {
            foreach (Transform child in parent)
            {
                if (!child.gameObject.activeSelf) continue;
                var prompt = child.GetComponent<ButtonPrompt>();
                if (prompt != null)
                {
                    var name = PromptText(prompt);
                    bool named = name != null && name.enabled && name.gameObject.activeInHierarchy;
                    panel.Parts.Add(new PanelPart { Text = named ? name.text : null, Button = MenuReader.Name(PromptPath(prompt)) });
                    continue;
                }
                // A picture of the queue, standing on end, with a word beside each of its tiles.
                var first = child.Find("TextFirst");
                var second = child.Find("TextSecond");
                if (first != null && second != null)
                {
                    panel.Parts.Add(new PanelPart
                    {
                        QueueFirst = MenuReader.Shown(first.GetComponent<TextMeshProUGUI>()),
                        QueueSecond = MenuReader.Shown(second.GetComponent<TextMeshProUGUI>()),
                    });
                    continue;
                }
                var text = child.GetComponent<TextMeshProUGUI>();
                if (text != null) panel.Parts.Add(new PanelPart { Text = MenuReader.Shown(text) });
                ReadParts(child, panel);
            }
        }

        [HarmonyPatch(typeof(TutorialSensei), nameof(TutorialSensei.Talk))]
        private static class Speaks
        {
            private static void Postfix(string text) =>
                Speech.Raise(() => new TextShown { Category = Category.Dialogue, Text = text });
        }

        [HarmonyPatch(typeof(TutorialGoToNextStep))]
        private static class Marker
        {
            [HarmonyPatch(nameof(TutorialGoToNextStep.Show)), HarmonyPostfix]
            private static void Shown(TutorialGoToNextStep __instance)
            {
                _marker = __instance;
                Speech.Raise(() => _marker == null ? null : new MarkerShown
                {
                    Text = _marker.InfoBoxText, Cell = Board.NumberAt(_marker.transform.position),
                });
            }

            [HarmonyPatch(nameof(TutorialGoToNextStep.Hide)), HarmonyPostfix]
            private static void Hidden() => _marker = null;
        }
    }
}

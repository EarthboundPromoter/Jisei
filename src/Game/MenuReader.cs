using System.Collections.Generic;
using HarmonyLib;
using Jisei.Core;
using TMPro;
using UINavigation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Components;
using UnityEngine.UI;
using Utils;

namespace Jisei
{
    /// <summary>Reads menu pages and items into facts for the composer. No wording here.</summary>
    internal static class MenuReader
    {
        private static readonly AccessTools.FieldRef<OptionsMenuItem, TextMeshProUGUI> ItemText =
            AccessTools.FieldRefAccess<OptionsMenuItem, TextMeshProUGUI>("text");
        private static readonly AccessTools.FieldRef<MenuPage, GameObject> PageHeader =
            AccessTools.FieldRefAccess<MenuPage, GameObject>("header");
        private static readonly AccessTools.FieldRef<ButtonPrompt, string> PromptPath =
            AccessTools.FieldRefAccess<ButtonPrompt, string>("bindingPath");
        private static readonly AccessTools.FieldRef<ButtonPrompt, TextMeshProUGUI> PromptText =
            AccessTools.FieldRefAccess<ButtonPrompt, TextMeshProUGUI>("text");

        /// <summary>The title, and any loose text among the items that focus can't reach, such as the warning on the
        /// page that erases save data.</summary>
        public static void ReadPage(MenuPage page, FocusChanged e)
        {
            var header = PageHeader(page);
            if (header != null && header.activeInHierarchy)
                e.PageTitle = Shown(header.GetComponentInChildren<TextMeshProUGUI>());

            if (page is PauseMenuPage pause && pause.HeroStampsDisplay.gameObject.activeSelf)
                e.Headings.Add(Camp.DaysCleared(pause.HeroStampsDisplay));

            var items = page.transform.Find("Canvas/MenuItems");
            if (items == null) return;
            foreach (Transform child in items)
            {
                if (!child.gameObject.activeSelf || child.GetComponent<INavigationTarget>() != null) continue;
                foreach (var text in child.GetComponentsInChildren<TextMeshProUGUI>()) e.PageText.Add(Shown(text));
            }
        }

        public static ItemState ReadItem(OptionsMenuItem item)
        {
            var state = new ItemState { Label = Shown(ItemText(item)) };
            if (item is Base_SliderMenuItem)
            {
                var slider = item.GetComponentInChildren<Slider>();
                state.Value = (int)slider.value;
                state.Maximum = (int)slider.maxValue;
            }
            else if (item is InteractiveRebindMenuItem rebind)
            {
                state.Label = Shown(rebind.RebindActionUI.ActionText);
                state.Binding = BoundTo(rebind.RebindActionUI);
            }
            else if (item is GamepadSchemeMenuItem)
            {
                ReadLayout(item, state.Layout);
            }
            return state;
        }

        /// <summary>The text as it stands on the item itself, for telling whether a key press changed it.</summary>
        public static string RawLabel(OptionsMenuItem item) => ItemText(item)?.text;

        /// <summary>The controller diagram beside the layout setting: each button with an action.</summary>
        private static void ReadLayout(OptionsMenuItem item, List<KeyValuePair<ButtonName, string>> layout)
        {
            var page = item.GetComponentInParent<MenuPage>();
            foreach (var prompt in page.GetComponentsInChildren<ButtonPrompt>())
            {
                var text = PromptText(prompt);
                var path = PromptPath(prompt);
                if (string.IsNullOrEmpty(path) || text == null || !text.enabled || string.IsNullOrEmpty(text.text)) continue;
                layout.Add(new KeyValuePair<ButtonName, string>(Name("<Gamepad>/" + path), text.text));
            }
        }

        private static ButtonName BoundTo(RebindActionUI rebind)
        {
            if (!rebind.ResolveActionAndBinding(out var action, out var index)) return new ButtonName();
            return Name(action.bindings[index].effectivePath);
        }

        public static ButtonName Name(string path)
        {
            if (string.IsNullOrEmpty(path)) return new ButtonName();
            var style = Globals.Options.gamepadGlyphs.ToString().ToLowerInvariant();
            var key = PadNames.KeyFor(path, style, Plugin.Strings);
            if (key != null) return new ButtonName { Key = key };
            return new ButtonName
            {
                Literal = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice),
            };
        }

        /// <summary>A label the game localizes by itself still holds the text of the last language edited into the
        /// scene until its table arrives, so it is asked for directly.</summary>
        public static string Shown(TMP_Text text)
        {
            if (text == null) return null;
            var localizer = text.GetComponentInParent<LocalizeStringEvent>();
            if (localizer != null && !localizer.StringReference.IsEmpty && Writes(localizer, text))
                return localizer.StringReference.GetLocalizedString();
            return text.text;
        }

        private static bool Writes(LocalizeStringEvent localizer, TMP_Text text)
        {
            for (int i = 0; i < localizer.OnUpdateString.GetPersistentEventCount(); i++)
            {
                var target = localizer.OnUpdateString.GetPersistentTarget(i);
                // Some pass through a component beside the text that fills in the game's tags first.
                if (target == text || target is Component helper && helper.gameObject == text.gameObject) return true;
            }
            return false;
        }

        [HarmonyPatch(typeof(MenuPage), nameof(MenuPage.Enable))]
        private static class PageEnabled
        {
            private static void Prefix(MenuPage __instance, out bool __state) => __state = !__instance.gameObject.activeSelf;

            private static void Postfix(MenuPage __instance, bool __state)
            {
                if (__state) Focus.PageOpened(__instance);
            }
        }

        [HarmonyPatch(typeof(PauseMenu), "PauseGame")]
        private static class Paused
        {
            private static void Postfix(PauseMenu __instance)
            {
                if (__instance.menuContainer.activeInHierarchy) Focus.PlaceShown(__instance.currentRoomName.text);
            }
        }

        /// <summary>Left, right and Enter act on the focused item without moving focus.</summary>
        [HarmonyPatch(typeof(MenuPage), nameof(MenuPage.Navigate))]
        private static class SideToSide
        {
            private static void Prefix(MenuPage __instance, out string __state) => __state = Before(__instance);

            private static void Postfix(MenuPage __instance, NavigationDirection navigationDirection, string __state)
            {
                if (navigationDirection == NavigationDirection.Left || navigationDirection == NavigationDirection.Right)
                    After(__instance, __state);
            }
        }

        [HarmonyPatch(typeof(MenuPage), nameof(MenuPage.SubmitCurrentTarget))]
        private static class Submitted
        {
            private static void Prefix(MenuPage __instance, out string __state) => __state = Before(__instance);
            private static void Postfix(MenuPage __instance, string __state) => After(__instance, __state);
        }

        private static string Before(MenuPage page) => page.SelectedTarget is OptionsMenuItem item ? RawLabel(item) : null;

        /// <summary>A slider at its end repeats its value, so the key press is still answered.</summary>
        private static void After(MenuPage page, string before)
        {
            if (page.SelectedTarget is OptionsMenuItem item && (item is Base_SliderMenuItem || RawLabel(item) != before))
                Focus.Changed(item);
        }

        [HarmonyPatch(typeof(PressAnyKey), "Start")]
        private static class TitleScreen
        {
            private static void Postfix(PressAnyKey __instance) =>
                Speech.Raise(() => new TextShown { Text = Shown(__instance.anyKeyText) });
        }

        [HarmonyPatch(typeof(RebindActionUI), "PerformInteractiveRebind")]
        private static class RebindPrompt
        {
            private static void Postfix(RebindActionUI __instance)
            {
                // Switching to the device being rebound makes the game select the same item again.
                Focus.Forget();
                if (__instance.RebindPrompt != null)
                    Speech.Raise(() => new TextShown { Text = __instance.RebindPrompt.text, AnswersKeyPress = true });
            }
        }

        [HarmonyPatch(typeof(RebindMenuPage), "RebindAction")]
        private static class ConflictResolved
        {
            private static void Postfix(string actionName, string newBindingPath) => Speech.Raise(() => new BindingMoved
            {
                Action = LocalizationUtils.LocalizedString("Terms", actionName),
                Button = Name(newBindingPath),
            });
        }
    }
}

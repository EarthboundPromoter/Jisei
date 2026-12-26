using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Jisei.Core;
using ShopStuff;
using TMPro;
using UnityEngine;

namespace Jisei
{
    /// <summary>The buttons on screen that a key works directly: go, skip, reroll, take, upgrade. Focus never reaches
    /// them, so each is told when it becomes usable.</summary>
    internal static class Prompts
    {
        private static readonly AccessTools.FieldRef<InputActionButtonBinder, MyButton> ButtonOf =
            AccessTools.FieldRefAccess<InputActionButtonBinder, MyButton>("button");
        private static readonly AccessTools.FieldRef<InputActionButtonBinder, InputActionButtonBinder.ButtonMode> ModeOf =
            AccessTools.FieldRefAccess<InputActionButtonBinder, InputActionButtonBinder.ButtonMode>("mode");
        private static readonly Func<InputActionButtonBinder, string> ActionOf =
            AccessTools.MethodDelegate<Func<InputActionButtonBinder, string>>(
                AccessTools.PropertyGetter(typeof(InputActionButtonBinder), "InputActionName"));
        private static readonly AccessTools.FieldRef<MyButton, TextMeshProUGUI> TextOf =
            AccessTools.FieldRefAccess<MyButton, TextMeshProUGUI>("text");

        private static readonly List<InputActionButtonBinder> Usable = new List<InputActionButtonBinder>();

        public static string Label(MyButton button) => MenuReader.Shown(TextOf(button));

        /// <summary>Null for a button that carries only a picture, unless the mod has a word for it.</summary>
        public static PromptState Read(InputActionButtonBinder binder, Phrase unlabelled = null)
        {
            var button = ButtonOf(binder);
            // This one is renamed for each kind of upgrade.
            var reward = button.GetComponentInParent<TileUpgradeReward>();
            object label = reward != null && reward.TileUpgrade != null ? reward.TileUpgrade.ButtonText : Label(button);
            if (label == null || label is string text && text.Length == 0) label = unlabelled;
            if (label == null) return null;
            return new PromptState
            {
                Label = label,
                Button = MenuReader.Name(InputManager.Instance.GetBindingPathForActionName(ActionOf(binder))),
                Hold = ModeOf(binder) == InputActionButtonBinder.ButtonMode.Hold,
                Price = PriceOf(button),
            };
        }

        private static PriceState PriceOf(MyButton button)
        {
            var price = button.GetComponentInChildren<Price>();
            if (price == null) price = button.GetComponentInParent<RewardRerolling>()?.price;
            if (price == null) price = button.GetComponentInParent<TileUpgradeInShop>()?.price;
            return price == null || !price.gameObject.activeInHierarchy ? null : Read(price);
        }

        public static PriceState Read(Price price) => new PriceState
        {
            Amount = new Amount { Currency = Kind(price.Currency), Value = price.Value },
            OnSale = price.OnSale,
            CanAfford = price.CanAfford,
        };

        public static Currency Kind(CurrencyEnum currency)
        {
            switch (currency)
            {
                case CurrencyEnum.meta: return Currency.Skulls;
                case CurrencyEnum.hp: return Currency.Health;
                case CurrencyEnum.maxHP: return Currency.MaxHealth;
                default: return Currency.Coins;
            }
        }

        /// <summary>Every button on screen, with those that can't be afforded.</summary>
        public static IEnumerable<PromptState> OnScreen() =>
            from binder in UnityEngine.Object.FindObjectsOfType<InputActionButtonBinder>()
            where binder.isActiveAndEnabled
            orderby binder.transform.position.x
            let prompt = Read(binder)
            where prompt != null && (ButtonOf(binder).Interactable
                || ButtonOf(binder).IsOpen && prompt.Price != null && !prompt.Price.CanAfford)
            select prompt;

        /// <summary>The button stayed usable, but its price is another.</summary>
        public static void TellAgain(MyButton button)
        {
            var binder = button.GetComponentInChildren<InputActionButtonBinder>();
            if (binder != null && button.Interactable) Tell(binder);
        }

        private static void Tell(InputActionButtonBinder binder)
        {
            if (Usable.Count == 0) Speech.Raise(TellAll);
            Usable.Add(binder);
        }

        private static SpeechEvent TellAll()
        {
            var told = new Told { Sentences = true, Category = Category.Prompt };
            try
            {
                foreach (var binder in Usable)
                    if (binder != null && ButtonOf(binder).Interactable) told.Parts.Add(Read(binder));
            }
            finally { Usable.Clear(); }
            return told;
        }

        /// <summary>The game redraws the key's picture when the button turns usable or not, and at no other time. A
        /// pedestal's button comes with choosing the pedestal, and is part of its description.</summary>
        [HarmonyPatch(typeof(InputActionButtonBinder), "UpdateGraphics")]
        private static class Redrawn
        {
            private static void Postfix(InputActionButtonBinder __instance) => Hook.Run("button", () =>
            {
                if (ButtonOf(__instance).Interactable && __instance.GetComponentInParent<NewTilePedestal>() == null) Tell(__instance);
            });
        }
    }
}

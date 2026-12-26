using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Jisei.Core;

namespace Jisei
{
    internal static class Settings
    {
        private static readonly Dictionary<Category, ConfigEntry<bool>> Spoken =
            new Dictionary<Category, ConfigEntry<bool>>();
        private static ConfigFile _config;
        private static ConfigEntry<IntentMode> _intents;

        private static ConfigEntry<bool> _reviewFromYou, _facingOnMove;

        public static IntentMode Intents => _intents.Value;
        public static bool ReviewFromYou => _reviewFromYou.Value;
        public static bool FacingOnMove => _facingOnMove.Value;

        // The config file keeps the defaults of the version that wrote it. One the player never changed gives way.
        private static readonly Dictionary<string, string> OldDefaults = new Dictionary<string, string>
        {
            { "BoardLeft", "key:Q, pad:rightStick/left, legacy:leftTrigger+rightStick/left" },
            { "BoardRight", "key:E, pad:rightStick/right, legacy:leftTrigger+rightStick/right" },
            { "BoardFarLeft", "key:Ctrl+Q, pad:leftShoulder+rightStick/left" },
            { "BoardFarRight", "key:Ctrl+E, pad:leftShoulder+rightStick/right" },
            { "NextIntent", "key:N, pad:rightStick/down, legacy:leftTrigger+rightStick/down" },
            { "PreviousIntent", "key:Shift+N, pad:rightStick/up, legacy:leftTrigger+rightStick/up" },
            { "Help", "key:F1, pad:leftShoulder+leftStickPress" },
        };

        public static void Bind(ConfigFile config)
        {
            _config = config;
            Add(Category.Focus, "The item you land on, and changes you make to it.");
            Add(Category.Description, "The longer text that follows an item.");
            Add(Category.PlayerAction, "What you do in a fight, and what comes of it.");
            Add(Category.EnemyAction, "What enemies do, and what comes of it.");
            Add(Category.Hazard, "Poison, traps, bombs, and cells about to be hit.");
            Add(Category.Wave, "Waves, enemies that appear, and where you stand as a fight or wave begins.");
            Add(Category.Pickup, "Coins and potions, when they drop and when you get them.");
            Add(Category.Skill, "Skills, when they take effect.");
            Add(Category.Announcement, "Text the game shows by itself.");
            Add(Category.Prompt, "Buttons on the screen and their keys, when they can be used.");
            Add(Category.Dialogue, "Speech bubbles and the tutorial.");
            _intents = config.Bind("Speech", "Intent", IntentMode.All,
                "What enemies are about to do, when your turn starts. Reviewing the board always tells it.");
            _facingOnMove = config.Bind("Speech", "FacingOnMove", true,
                "Say which way you face each time you move: \"to 5, facing left\". Moving never turns you.");
            _reviewFromYou = config.Bind("Review", "StartFromYou", true,
                "Each turn, board review starts again from your own cell. When false, it stays on the cell where you left it.");
        }

        private static void Add(Category category, string description) =>
            Spoken[category] = _config.Bind("Speech", category.ToString(), true, description);

        /// <summary>Replies to the mod's own keys have no switch.</summary>
        public static bool Speaks(Category category) =>
            !Spoken.TryGetValue(category, out var entry) || entry.Value;

        /// <summary>A command's bindings, separated by commas in the config file.</summary>
        public static List<Binding> Bindings(string command, string defaults)
        {
            var entry = _config.Bind("Controls", command, defaults,
                "Separate alternatives with commas. Examples: key:Ctrl+LeftArrow or pad:leftShoulder+rightStick/left. "
                + "pad: is for the game's controller layouts A and B, legacy: for its Legacy layout.");
            if (OldDefaults.TryGetValue(command, out var old) && entry.Value == old) entry.Value = defaults;
            try { return Parse(entry.Value); }
            catch (FormatException e)
            {
                Plugin.Log.LogError("[controls] " + command + ": " + e.Message + ". Using " + defaults);
                return Parse(defaults);
            }
        }

        private static List<Binding> Parse(string text)
        {
            var list = new List<Binding>();
            foreach (var one in text.Split(','))
                if (one.Trim().Length > 0) list.Add(Binding.Parse(one.Trim()));
            return list;
        }
    }
}

using System;
using System.Collections.Generic;

namespace Jisei.Core
{
    /// <summary>One way to trigger a command: "key:Q", "key:Ctrl+Q", "pad:leftShoulder+rightStick/left". The last
    /// name is the trigger, the ones before it are modifiers. Controller names are the game's own control paths. "pad:" is
    /// for the game's A and B layouts and "legacy:" for its Legacy layout, where the sticks do other work.</summary>
    public sealed class Binding
    {
        public enum Source { Keyboard, Pad, LegacyPad }

        public readonly Source Device;
        public readonly string Trigger;
        public readonly HashSet<string> Modifiers;

        private Binding(Source device, string trigger, HashSet<string> modifiers)
        {
            Device = device;
            Trigger = trigger;
            Modifiers = modifiers;
        }

        public static Binding Parse(string text)
        {
            int colon = text.IndexOf(':');
            var device = colon < 0 ? "" : text.Substring(0, colon).Trim();
            if (device != "key" && device != "pad" && device != "legacy")
                throw new FormatException("a binding starts with key:, pad: or legacy:, not \"" + text + "\"");
            var names = text.Substring(colon + 1).Split('+');
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = names[i].Trim();
                if (names[i].Length == 0) throw new FormatException("empty name in \"" + text + "\"");
            }
            var modifiers = new HashSet<string>();
            for (int i = 0; i < names.Length - 1; i++)
            {
                if (device == "key" && names[i] != "Ctrl" && names[i] != "Shift" && names[i] != "Alt")
                    throw new FormatException(names[i] + " is not a keyboard modifier");
                modifiers.Add(names[i]);
            }
            return new Binding(device == "key" ? Source.Keyboard : device == "pad" ? Source.Pad : Source.LegacyPad, names[names.Length - 1], modifiers);
        }

        /// <summary>The held modifiers must match exactly, so Ctrl+Q never also fires Q, and a stick move made with
        /// the bumper held never fires the plain one.</summary>
        public bool Fires(bool triggerPressed, HashSet<string> heldModifiers) =>
            triggerPressed && Modifiers.SetEquals(heldModifiers);

        /// <summary>Shift alone counts only for a key that has a Shift binding. Any other key works as if it were up.</summary>
        public static bool IgnoresShift(string trigger, HashSet<string> held, IEnumerable<Binding> all)
        {
            if (held.Count != 1 || !held.Contains("Shift")) return false;
            foreach (var binding in all)
                if (binding.Device == Source.Keyboard && binding.Modifiers.Contains("Shift")
                    && string.Equals(binding.Trigger, trigger, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
    }
}

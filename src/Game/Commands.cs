using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Jisei.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Jisei
{
    /// <summary>Everything the mod can do on request. Keys and controller inputs are bindings to commands, and each
    /// command says where it applies. The game's own actions are never replaced.</summary>
    internal static class Commands
    {
        public enum Layer { Everywhere, Combat }

        private sealed class Command
        {
            public string Id;
            public Layer Layer;
            public List<Binding> Bindings;
            public Action Run;
        }

        /// <summary>A command is about to run. The dev bridge records them.</summary>
        public static event Action<string> Ran;

        private static readonly List<Command> All = new List<Command>();
        private static readonly Dictionary<Binding.Source, HashSet<string>> PadModifiers = new Dictionary<Binding.Source, HashSet<string>>
        {
            { Binding.Source.Pad, new HashSet<string>() }, { Binding.Source.LegacyPad, new HashSet<string>() },
        };
        private static readonly HashSet<string> Held = new HashSet<string>();
        private static readonly HashSet<string> None = new HashSet<string>();
        private static readonly Dictionary<string, int> Stuck = new Dictionary<string, int>();   // frames in a row

        public static void Register(string id, Layer layer, string defaultBindings, Action run)
        {
            var bindings = Settings.Bindings(id, defaultBindings);
            bindings.RemoveAll(binding => !IsUsable(id, binding));
            foreach (var binding in bindings)
                if (binding.Device != Binding.Source.Keyboard) PadModifiers[binding.Device].UnionWith(binding.Modifiers);
            All.Add(new Command { Id = id, Layer = layer, Bindings = bindings, Run = run });
        }

        private static bool IsUsable(string id, Binding binding)
        {
            var unknown = binding.Device != Binding.Source.Keyboard
                ? binding.Modifiers.Append(binding.Trigger).FirstOrDefault(name => !IsPadButton(name))
                : TryKey(binding.Trigger, out _) ? null : binding.Trigger;
            if (unknown == null) return true;
            Plugin.Log.LogError("[controls] " + id + ": nothing on the " + (binding.Device == Binding.Source.Keyboard ? "keyboard" : "controller")
                + " is called " + unknown + ". That binding is ignored.");
            return false;
        }

        private static bool IsPadButton(string name) =>
            PadNames.KeyFor("<Gamepad>/" + name, "xbox", Plugin.Strings) != null;

        /// <summary>By name only. Enum.TryParse also takes numbers, and reads "2" as Enter.</summary>
        public static bool TryKey(string name, out Key key) =>
            Enum.TryParse(name, true, out key) && key != Key.None && !char.IsDigit(name[0]);

        /// <summary>Whether this key, with the modifiers held now, belongs to a command. The game hears a key whatever is held with it.</summary>
        public static bool Claims(InputControl control)
        {
            if (!(control is KeyControl key)) return false;
            var keys = Keyboard.current;
            var held = new HashSet<string>();
            if (keys.ctrlKey.isPressed && IsDown(Ctrl)) held.Add("Ctrl");
            if (keys.shiftKey.isPressed && IsDown(Shift)) held.Add("Shift");
            if (keys.altKey.isPressed && IsDown(Alt)) held.Add("Alt");
            return held.Count > 0 && All.Any(c => c.Bindings.Any(b => b.Device == Binding.Source.Keyboard
                && TryKey(b.Trigger, out var trigger) && trigger == key.keyCode && b.Fires(true, held)));
        }

        /// <summary>The commands that work now and are bound on the device in use, each with the keys of its first binding.</summary>
        public static IEnumerable<KeyValuePair<string, List<ButtonName>>> Live(bool playing)
        {
            var device = !Globals.Options.UsingGamepad ? Binding.Source.Keyboard
                : ControlScheme.IsLegacy ? Binding.Source.LegacyPad : Binding.Source.Pad;
            foreach (var command in All)
            {
                if (command.Layer == Layer.Combat && !playing) continue;
                var binding = command.Bindings.Find(b => b.Device == device);
                if (binding == null) continue;
                yield return new KeyValuePair<string, List<ButtonName>>(command.Id, binding.Modifiers.Append(binding.Trigger)
                    .Select(name => device == Binding.Source.Keyboard ? new ButtonName { Literal = Spaced(name) } : MenuReader.Name("<Gamepad>/" + name))
                    .ToList());
            }
        }

        /// <summary>"LeftArrow" as two words.</summary>
        private static string Spaced(string key) => System.Text.RegularExpressions.Regex.Replace(key, "(?<=[a-z])(?=[A-Z])", " ");

        /// <summary>Runs a command by name, for the dev bridge.</summary>
        public static bool Run(string id)
        {
            var command = All.Find(c => c.Id == id);
            if (command == null) return false;
            Ran?.Invoke(command.Id);
            command.Run();
            return true;
        }

        public static void Read()
        {
            if (!Application.isFocused) return;
            var input = InputManager.Instance;
            // The game holds this off while it waits for the player to press a new binding.
            if (input != null && !input.AllowAutoSwitchControlScheme) return;
            bool combat = input != null && !input.CurrentActionMapIsMenu;

            if (Keyboard.current != null)
            {
                var keys = Keyboard.current;
                Held.Clear();
                Hold("Ctrl", Ctrl, keys.ctrlKey.isPressed);
                Hold("Shift", Shift, keys.shiftKey.isPressed);
                Hold("Alt", Alt, keys.altKey.isPressed);
                Fire(Binding.Source.Keyboard, combat, b => TryKey(b.Trigger, out var key) && keys[key].wasPressedThisFrame);
            }
            if (Gamepad.current != null)
            {
                var pad = Gamepad.current;
                var layout = ControlScheme.IsLegacy ? Binding.Source.LegacyPad : Binding.Source.Pad;
                Held.Clear();
                foreach (var name in PadModifiers[layout])
                    if (pad.TryGetChildControl<ButtonControl>(name)?.isPressed == true) Held.Add(name);
                Fire(layout, combat, b => pad.TryGetChildControl<ButtonControl>(b.Trigger)?.wasPressedThisFrame == true);
            }
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int virtualKey);

        private const int Shift = 0x10, Ctrl = 0x11, Alt = 0x12;

        private static bool IsDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

        /// <summary>Unity can miss a release and go on reporting a modifier as held, which turns Tab into Shift+Tab and
        /// stops plain keys. One that Windows says is up for a second frame running is not held. The first frame can be
        /// an ordinary release that Unity hears about next.</summary>
        private static void Hold(string name, int virtualKey, bool pressed)
        {
            if (!pressed || IsDown(virtualKey))
            {
                Stuck.Remove(name);
                if (pressed) Held.Add(name);
            }
            else
            {
                Stuck.TryGetValue(name, out int frames);
                Stuck[name] = ++frames;
                if (frames == 1) Held.Add(name);
                else if (frames == 2) Plugin.Log.LogInfo("[controls] " + name + " is up, but Unity reports it held");
            }
        }

        private static void Fire(Binding.Source device, bool combat, Func<Binding, bool> pressed)
        {
            foreach (var command in All)
            {
                if (command.Layer == Layer.Combat && !combat) continue;
                foreach (var binding in command.Bindings)
                {
                    if (binding.Device != device || !pressed(binding)) continue;
                    bool plain = device == Binding.Source.Keyboard
                        && Binding.IgnoresShift(binding.Trigger, Held, All.SelectMany(c => c.Bindings));
                    if (!binding.Fires(true, plain ? None : Held)) continue;
                    Ran?.Invoke(command.Id);
                    command.Run();
                    break;
                }
            }
        }
    }
}

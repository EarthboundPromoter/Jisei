using System.Collections.Generic;
using System.Linq;
using Jisei.Core;

namespace Jisei
{
    /// <summary>The keys that work at this moment, as they are bound.</summary>
    internal static class Help
    {
        // Each of the game's actions, and the game's own word for it.
        private static readonly string[] Play =
        {
            "MoveLeft", "MoveRight", "TurnAround", "Attack", "Wait", "NavigateUp", "NavigateDown", "NavigateLeft", "NavigateRight",
            "Interact", "TileGrab", "Map", "Info", "Pause",
        };
        // The camp has no fight and no map.
        private static readonly HashSet<string> NotInCamp = new HashSet<string> { "Attack", "Wait", "Map", "Info", "NextIntent", "PreviousIntent" };
        private static readonly Dictionary<string, string> Menu = new Dictionary<string, string>
        {
            { "MenuUp", "NavigateUp" }, { "MenuDown", "NavigateDown" }, { "MenuLeft", "NavigateLeft" }, { "MenuRight", "NavigateRight" },
            { "Submit", "Interact" }, { "Back", "Back" },
        };

        public static void Register() => Commands.Register("Help", Commands.Layer.Everywhere, "key:F1", () => Speech.Raise(Read));

        private static HelpShown Read()
        {
            var help = new HelpShown();
            var input = InputManager.Instance;
            bool playing = input != null && !input.CurrentActionMapIsMenu;
            if (input != null)
            {
                foreach (var action in playing ? Play.Where(IsLive).ToDictionary(a => "Combat/" + a) : Menu.ToDictionary(a => "Menu/" + a.Key, a => a.Value))
                {
                    var path = input.GetBindingPathForActionName(action.Key);
                    if (string.IsNullOrEmpty(path)) continue;
                    help.Lines.Add(new KeyLine { Name = Camp.Term(action.Value), Keys = { MenuReader.Name(path) } });
                }
            }
            foreach (var command in Commands.Live(playing))
            {
                var name = "command." + command.Key;
                if (IsLive(command.Key) && Plugin.Strings.Has(name)) help.Lines.Add(new KeyLine { Name = new Phrase(name), Keys = command.Value });
            }
            return help;
        }

        private static bool IsLive(string name) => !Camp.Here || !NotInCamp.Contains(name);
    }
}

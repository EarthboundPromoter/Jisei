namespace Jisei.Core
{
    /// <summary>String-table keys for controller buttons, following the button pictures the player chose.</summary>
    public static class PadNames
    {
        /// <param name="path">A control path, "&lt;Gamepad&gt;/buttonSouth".</param>
        /// <param name="style">xbox, switch or playstation.</param>
        /// <returns>Null when the path is not a known controller button.</returns>
        public static string KeyFor(string path, string style, Strings strings)
        {
            const string device = "<Gamepad>/";
            if (path == null || !path.StartsWith(device)) return null;
            var control = path.Substring(device.Length);
            var styled = "pad." + style + "." + control;
            if (strings.Has(styled)) return styled;
            var shared = "pad." + control;
            return strings.Has(shared) ? shared : null;
        }
    }
}

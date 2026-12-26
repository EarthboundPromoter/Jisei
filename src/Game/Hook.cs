using System;

namespace Jisei
{
    /// <summary>Hooks run inside the game's own code, where an error of ours would stop a turn halfway. It is logged
    /// instead.</summary>
    internal static class Hook
    {
        public static void Run(string what, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError("[" + what + "] " + e); }
        }
    }
}

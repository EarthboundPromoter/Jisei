using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Jisei.Core;
using UnityEngine;
using Utils;

[assembly: InternalsVisibleTo("JiseiBridge")]
[assembly: InternalsVisibleTo("HookCheck")]

namespace Jisei
{
    /// <summary>Wires the parts together. Nothing here may depend on this component staying alive: the game destroys
    /// every object it can find on the way back to the title screen (GameStateResetter).</summary>
    [BepInPlugin(Id, "Jisei", Version)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id = "jisei";
        public const string Version = "0.8.0";

        internal static ManualLogSource Log;
        internal static Strings Strings;

        private void Awake()
        {
            Log = Logger;
            Strings = new Strings(Log.LogError);
            var overrides = Path.Combine(Paths.ConfigPath, "Jisei.strings.txt");
            if (File.Exists(overrides))
            {
                try { Log.LogInfo("[strings] " + Strings.LoadOverrides(File.ReadAllLines(overrides)) + " overrides"); }
                catch (IOException e) { Log.LogError("[strings] " + e.Message); }
            }

            Settings.Bind(Config);
            Speech.Start(new Composer(new Markup(TextUitls.TagsDict.Keys, Strings, Log.LogWarning), Strings));

            Review.Register();
            Help.Register();
            Pump.Start();
            Application.quitting += Speech.Stop;
            bool whole = Patch();
            Speech.Raise(() => new ModNotice
            {
                Key = whole ? "mod.greeting" : "mod.greeting-broken",
                Args = new object[] { Version },
            });
        }

        /// <summary>One class at a time, so a game update that breaks one hook leaves the rest working, and the
        /// player hears that something is wrong.</summary>
        private static bool Patch()
        {
            var harmony = new Harmony(Id);
            bool whole = true;
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                if (!type.IsDefined(typeof(HarmonyPatch), false)) continue;
                try { harmony.CreateClassProcessor(type).Patch(); }
                catch (Exception e)
                {
                    whole = false;
                    Log.LogError("[patches] " + type.FullName + ": " + e);
                }
            }
            Log.LogInfo("[patches] " + harmony.GetPatchedMethods().Count() + " methods");
            return whole;
        }
    }
}

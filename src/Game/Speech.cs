using System;
using System.Collections.Generic;
using System.IO;
using Jisei.Core;
using UnityEngine;

namespace Jisei
{
    /// <summary>The only way to the screen reader. Hooks raise events; the composer words them; Send puts them out in
    /// order at the end of the frame.</summary>
    internal static class Speech
    {
        private static readonly Outbox Outbox = new Outbox();
        private static readonly List<Func<SpeechEvent>> Raised = new List<Func<SpeechEvent>>();
        private static readonly List<Func<SpeechEvent>> RaisedLast = new List<Func<SpeechEvent>>();
        private static Composer _composer;
        private static bool _loaded;

        public static readonly Ring<Spoken> Transcript = new Ring<Spoken>(2000);

        /// <summary>What is wrong with speech, or null when it works.</summary>
        public static string Fault { get; private set; }

        /// <summary>Record lines without speaking them. Set only by the dev bridge, never saved.</summary>
        public static bool Muted { get; private set; }

        public static void Start(Composer composer)
        {
            _composer = composer;
            var problem = Prism.Open(Path.GetDirectoryName(typeof(Speech).Assembly.Location));
            _loaded = problem == null;
            if (!_loaded) Fail(problem);
        }

        private static void Fail(string reason)
        {
            if (Fault == reason) return;
            Fault = reason;
            Plugin.Log.LogError("[speech] NOT SPEAKING: " + reason);
        }

        /// <summary>Safe to call from inside the game's code: the facts are read and worded at the end of the frame,
        /// where an error is logged and can't reach the game. A read that finds nothing left to say gives null.</summary>
        public static void Raise(Func<SpeechEvent> read) => Raised.Add(read);

        /// <summary>Goes after the rest of this frame's speech, where the focus and the name of a place are.</summary>
        public static void RaiseLast(Func<SpeechEvent> read) => RaisedLast.Add(read);

        private static void Word(Func<SpeechEvent> read)
        {
            var spoken = new List<Message>();
            var e = read();
            if (e == null) return;
            var messages = _composer.Compose(e);
            foreach (var message in messages)
            {
                if (Settings.Speaks(message.Category)) spoken.Add(message);
                else Plugin.Log.LogInfo("[speech off] " + message.Category + ": " + message.Text);
            }
            foreach (var message in Outbox.KeepInterrupt(messages, spoken)) Outbox.Add(message);
        }

        public static void Send()
        {
            Raised.AddRange(RaisedLast);
            RaisedLast.Clear();
            foreach (var read in Raised)
            {
                try { Word(read); }
                catch (Exception e) { Plugin.Log.LogError("[speech] a message was lost: " + e); }
            }
            Raised.Clear();
            foreach (var message in Outbox.Drain())
            {
                Transcript.Add(new Spoken
                {
                    Frame = Time.frameCount,
                    Time = DateTime.Now.ToString("HH:mm:ss.fff"),
                    Category = message.Category,
                    Text = message.Text,
                    Interrupted = message.Interrupts,
                    Muted = Muted,
                });
                Plugin.Log.LogInfo("[" + message.Category + (message.Interrupts ? ", interrupts" : "")
                    + (Muted ? ", muted" : "") + "] f" + Time.frameCount + " " + message.Text);
                if (!_loaded || Muted) continue;
                var problem = Prism.Say(message.Text, message.Interrupts);
                if (problem == null) Fault = null;
                else Fail(problem);
            }
        }

        public static void Mute(bool on)
        {
            Muted = on;
            if (on && _loaded) Prism.Stop();
            Plugin.Log.LogInfo("[speech] muted: " + on);
        }

        public static void Stop()
        {
            if (!_loaded) return;
            _loaded = false;
            Prism.Close();
        }
    }
}

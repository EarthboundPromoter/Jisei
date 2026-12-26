using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Jisei
{
    /// <summary>The mod's frame. HideAndDontSave keeps it out of FindObjectsOfType, which is how the game picks what
    /// to destroy on the way back to the title screen. It is checked again at each scene load.</summary>
    internal sealed class Pump : MonoBehaviour
    {
        private static Pump _current;

        /// <summary>Extra work for the start of each frame. The dev bridge uses it.</summary>
        public static event Action EachFrame;

        public static void Start()
        {
            Ensure();
            SceneManager.sceneLoaded += (scene, mode) => Ensure();
        }

        private static void Ensure()
        {
            if (_current != null) return;
            var holder = new GameObject("Jisei") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(holder);
            _current = holder.AddComponent<Pump>();
        }

        private static Action _atFrameEnd;

        /// <summary>Once, just before this frame's speech goes out.</summary>
        public static void AtFrameEnd(Action action) => _atFrameEnd += action;

        public static void Run(IEnumerator routine) => _current.StartCoroutine(routine);

        private void Update()
        {
            Guard("frame", () => EachFrame?.Invoke());
            Guard("commands", Commands.Read);
        }

        /// <summary>Speech goes out at the end of the frame, after the game has finished setting its text.</summary>
        private void LateUpdate()
        {
            var last = _atFrameEnd;
            _atFrameEnd = null;
            if (last != null) Guard("frame end", last);
            Guard("focus", Focus.Report);
            Guard("speech", Speech.Send);
        }

        private static void Guard(string what, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError("[" + what + "] " + e); }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading;

namespace Jisei.Core
{
    /// <summary>A numbered ring that other threads can read and wait on. After SKALD's SpeechTranscript, itself after
    /// Oleg Pittman's snd-access dev driver.</summary>
    public sealed class Ring<T>
    {
        public struct Entry
        {
            public long Number;
            public T Value;
        }

        private readonly object _gate = new object();
        private readonly Entry[] _entries;
        private long _last;

        public Ring(int capacity) { _entries = new Entry[capacity]; }

        public long Last { get { lock (_gate) return _last; } }

        public long Add(T value)
        {
            lock (_gate)
            {
                _last++;
                _entries[_last % _entries.Length] = new Entry { Number = _last, Value = value };
                Monitor.PulseAll(_gate);
                return _last;
            }
        }

        /// <summary>Entries after <paramref name="since"/>, oldest first.</summary>
        public List<Entry> Read(long since, int max)
        {
            var result = new List<Entry>();
            lock (_gate)
            {
                for (long n = Math.Max(since + 1, _last - _entries.Length + 1); n <= _last && result.Count < max; n++)
                    if (n > 0) result.Add(_entries[n % _entries.Length]);
            }
            return result;
        }

        public List<Entry> Newest(int count) => Read(Math.Max(0, Last - count), count);

        /// <summary>Blocks until there is an entry after <paramref name="since"/>. Never on the game's thread.</summary>
        public bool WaitPast(long since, int milliseconds)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
            lock (_gate)
            {
                while (_last <= since)
                {
                    int left = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                    if (left <= 0) return false;
                    Monitor.Wait(_gate, left);
                }
                return true;
            }
        }
    }

    /// <summary>One line as sent to the screen reader.</summary>
    public sealed class Spoken
    {
        public int Frame;
        public string Time;
        public Category Category;
        public string Text;
        public bool Interrupted;
        public bool Muted;
    }
}

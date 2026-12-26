using System.Collections.Generic;

namespace Jisei.Core
{
    /// <summary>Orders one frame's messages. Everything is sent at the end of the frame it was raised in; the screen
    /// reader does the queueing from there, so nothing waits on a clock.</summary>
    public sealed class Outbox
    {
        private readonly List<Message> _pending = new List<Message>();

        public void Add(Message message) => _pending.Add(message);

        /// <summary>When a setting removes the message that would have cut speech, the next one from the same event
        /// takes that over. Otherwise descriptions pile up behind the player.</summary>
        public static List<Message> KeepInterrupt(List<Message> all, List<Message> spoken)
        {
            if (spoken.Count > 0 && all.Exists(m => m.Interrupts) && !spoken.Exists(m => m.Interrupts))
                spoken[0] = new Message(spoken[0].Category, spoken[0].Text, true);
            return spoken;
        }

        /// <summary>Interrupting messages first, then the rest, each in the order raised. Only the first may cut
        /// speech, so messages of the same frame never cut each other. The same focus line twice in one frame is one
        /// landing reported twice; every other repeat is a real repeat.</summary>
        public List<Message> Drain()
        {
            var ordered = new List<Message>();
            foreach (var m in _pending)
                if (m.Interrupts && !(m.Category == Category.Focus && Contains(ordered, m))) ordered.Add(m);
            foreach (var m in _pending)
                if (!m.Interrupts) ordered.Add(m);
            _pending.Clear();
            for (int i = 1; i < ordered.Count; i++)
                if (ordered[i].Interrupts) ordered[i] = new Message(ordered[i].Category, ordered[i].Text, false);
            return ordered;
        }

        private static bool Contains(List<Message> list, Message m)
        {
            foreach (var other in list)
                if (other.Category == m.Category && other.Text == m.Text) return true;
            return false;
        }
    }
}

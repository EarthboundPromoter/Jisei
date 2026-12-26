using System;
using System.Collections.Generic;
using System.Text;

namespace Jisei.Core
{
    /// <summary>The one place wording is made. An event goes in, finished messages come out. It reads nothing from
    /// the game and keeps nothing between calls.</summary>
    public sealed partial class Composer
    {
        private readonly Markup _markup;
        private readonly Strings _strings;

        public Composer(Markup markup, Strings strings)
        {
            _markup = markup;
            _strings = strings;
        }

        public List<Message> Compose(SpeechEvent e)
        {
            var messages = new List<Message>();
            switch (e)
            {
                case FocusChanged focus: ComposeFocus(focus, messages); break;
                case ItemChanged change: ComposeChange(change, messages); break;
                case TextShown shown:
                    Add(messages, shown.Category, _markup.Clean(shown.Text), shown.AnswersKeyPress);
                    break;
                case BindingMoved moved:
                    Add(messages, Category.Announcement,
                        _strings.Get("binding.moved", _markup.Clean(moved.Action), Button(moved.Button)), false);
                    break;
                case ModNotice notice:
                    Add(messages, notice.AnswersKeyPress ? Category.Review : notice.Category,
                        _strings.Get(notice.Key, notice.Args), notice.AnswersKeyPress);
                    break;
                default:
                    if (ComposeCombat(e, messages) || ComposeScreen(e, messages)) break;
                    throw new ArgumentException("no wording for " + e.GetType().Name);
            }
            return messages;
        }

        private void ComposeFocus(FocusChanged focus, List<Message> messages)
        {
            var heading = new List<string> { _markup.Clean(focus.Place), _markup.Clean(focus.PageTitle) };
            foreach (var text in focus.PageText) heading.Add(_markup.Clean(text));
            foreach (var part in focus.Headings) heading.Add(Part(part));
            if (focus.Tile != null || focus.Parts.Count > 0)
            {
                if (focus.Tile != null) heading.Add(Tile(focus.Tile));
                heading.Add(Parts(focus.Parts, ", "));
                Add(messages, Category.Focus, Join(". ", heading), !focus.Waits);
                if (focus.Brief) return;
                var details = focus.Tile == null ? new List<string>() : focus.Tile.Details.ConvertAll(_markup.Clean);
                details.AddRange(focus.Details.ConvertAll(Part));
                Add(messages, Category.Description, Join(". ", details), false);
                return;
            }

            var tooltip = _markup.Clean(focus.Tooltip);
            var item = focus.Item == null ? "" : Item(focus.Item);
            // Something with no label of its own is named by its tooltip.
            bool tooltipIsName = item.Length == 0;
            heading.Add(tooltipIsName ? tooltip : item);
            if (focus.NoteKey != null) heading.Add(_strings.Get(focus.NoteKey));
            Add(messages, Category.Focus, Join(". ", heading), !focus.Waits);

            if (!tooltipIsName) Add(messages, Category.Description, tooltip, false);
            if (focus.Item != null) Add(messages, Category.Description, Layout(focus.Item), false);
        }

        private void ComposeChange(ItemChanged change, List<Message> messages)
        {
            var item = change.Item;
            Add(messages, Category.Focus, item.Value.HasValue ? item.Value.Value.ToString() : Item(item), true);
            Add(messages, Category.Description, Layout(item), false);
        }

        private string Item(ItemState item) => Join(", ", new[]
        {
            _markup.Clean(item.Label),
            item.Value.HasValue ? _strings.Get("slider.value", item.Value.Value, item.Maximum) : "",
            item.Binding == null ? "" : Button(item.Binding),
        });

        private string Layout(ItemState item)
        {
            var lines = new List<string>();
            foreach (var pair in item.Layout)
                lines.Add(Join(", ", new[] { Button(pair.Key), _markup.Clean(pair.Value) }));
            return Join(". ", lines);
        }

        private string Button(ButtonName button)
        {
            if (button.Key != null) return _strings.Get(button.Key);
            return string.IsNullOrEmpty(button.Literal) ? _strings.Get("binding.none") : button.Literal;
        }

        private static void Add(List<Message> messages, Category category, string text, bool interrupts)
        {
            if (text.Length > 0) messages.Add(new Message(category, text, interrupts));
        }

        /// <summary>Joins finished parts. Empty ones vanish, and a part that already ends in punctuation is followed
        /// by a plain space.</summary>
        public static string Join(string separator, IEnumerable<string> parts)
        {
            var sb = new StringBuilder();
            foreach (var part in parts)
            {
                if (string.IsNullOrEmpty(part)) continue;
                if (sb.Length > 0) sb.Append(Markup.EndsSentence(sb[sb.Length - 1]) ? " " : separator);
                sb.Append(part);
            }
            return sb.ToString();
        }
    }
}

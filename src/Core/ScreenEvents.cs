using System.Collections.Generic;

namespace Jisei.Core
{
    // The parts a line can be made of outside the menus. A plain string is the game's raw text, a number is itself, and
    // a tile is a TileState. The composer words every kind in one place.

    /// <summary>Words of the mod's own, by string-table key. Its arguments are parts too.</summary>
    public sealed class Phrase
    {
        public readonly string Key;
        public readonly object[] Args;

        public Phrase(string key, params object[] args)
        {
            Key = key;
            Args = args;
        }
    }

    /// <summary>Several parts named together: "X, Y and Z".</summary>
    public sealed class Several
    {
        public readonly List<object> Parts = new List<object>();
    }

    /// <summary>The game's "3/20".</summary>
    public sealed class Counted
    {
        public string Text;
    }

    public enum Currency { Coins, Skulls, Health, MaxHealth }

    public sealed class Amount
    {
        public Currency Currency;
        public int Value;
    }

    public sealed class PriceState
    {
        public Amount Amount;
        public bool OnSale;
        public bool CanAfford = true;
    }

    /// <summary>A button on the screen that is worked by a key and never by focus.</summary>
    public sealed class PromptState
    {
        public object Label;            // a part
        public ButtonName Button;
        public bool Hold;
        public PriceState Price;
    }

    /// <summary>A line made of parts, about something that happened, was asked for, or came into view.</summary>
    public sealed class Told : SpeechEvent
    {
        public Category Category = Category.Announcement;
        public readonly List<object> Parts;
        public bool Sentences;          // the parts stand apart instead of being one phrase
        public bool AnswersKeyPress;    // cuts speech, and counts as an answer unless it is about the focus

        public Told(params object[] parts) { Parts = new List<object>(parts); }
    }

    /// <summary>A speech bubble. The speaker is null when nothing on screen says who it is.</summary>
    public sealed class DialogueShown : SpeechEvent
    {
        public string Speaker;
        public string Text;
        public bool FollowsKeyPress;    // the player has gone on, so what is left of the last line is cut
    }

    /// <summary>The keys that work now, the game's and then the mod's.</summary>
    public sealed class HelpShown : SpeechEvent
    {
        public readonly List<KeyLine> Lines = new List<KeyLine>();
    }

    public sealed class KeyLine
    {
        public object Name;
        /// <summary>Held together, the last one being the one pressed.</summary>
        public List<ButtonName> Keys = new List<ButtonName>();
    }
}

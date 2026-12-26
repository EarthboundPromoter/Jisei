using System.Collections.Generic;

namespace Jisei.Core
{
    /// <summary>What kind of thing a message is. Each has its own on/off setting, except Review.</summary>
    public enum Category
    {
        Focus, Description, PlayerAction, EnemyAction, Hazard, Intent, Wave, Pickup, Skill, Announcement, Prompt, Dialogue, Review,
    }

    /// <summary>A fact taken from the game, with no wording. Text fields hold the game's raw text.</summary>
    public abstract class SpeechEvent { }

    /// <summary>The player landed on something. Fields the game doesn't show stay null.</summary>
    public sealed class FocusChanged : SpeechEvent
    {
        public string Place;        // the room, when the pause menu opens
        public string PageTitle;    // set only when the page has just opened
        public List<string> PageText = new List<string>();
        public List<object> Headings = new List<object>();  // of a screen that has just opened, outside the menus
        public ItemState Item;
        public string Tooltip;
        public TileState Tile;      // instead of an item, when the target holds one
        public List<object> Parts = new List<object>();     // what it is, made of the parts in ScreenEvents.cs
        public List<object> Details = new List<object>();   // its longer text
        public string NoteKey;      // a word of the mod's own about it, by string-table key
        public bool Waits;          // the game moved focus by itself, so nothing is cut
        public bool Brief;          // without the description
    }

    /// <summary>The focused item changed in place: a slider moved, a setting flipped.</summary>
    public sealed class ItemChanged : SpeechEvent
    {
        public ItemState Item;
    }

    public sealed class ItemState
    {
        public string Label;
        public int? Value;
        public int Maximum;
        public ButtonName Binding;
        public List<KeyValuePair<ButtonName, string>> Layout = new List<KeyValuePair<ButtonName, string>>();
    }

    /// <summary>A button or key: a string-table key for controllers, literal text for keyboards. Both null when the
    /// action has no binding.</summary>
    public sealed class ButtonName
    {
        public string Key;
        public string Literal;
    }

    /// <summary>Text the game put on screen by itself.</summary>
    public sealed class TextShown : SpeechEvent
    {
        public Category Category = Category.Announcement;
        public string Text;
        public bool AnswersKeyPress;
    }

    /// <summary>Another action's binding moved because the player took its button.</summary>
    public sealed class BindingMoved : SpeechEvent
    {
        public string Action;
        public ButtonName Button;
    }

    /// <summary>A line of the mod's own, by string-table key.</summary>
    public sealed class ModNotice : SpeechEvent
    {
        public Category Category = Category.Announcement;
        public string Key;
        public object[] Args = new object[0];
        public bool AnswersKeyPress;
    }

    public sealed class Message
    {
        public readonly Category Category;
        public readonly string Text;
        /// <summary>Cuts current speech. Otherwise it waits its turn.</summary>
        public readonly bool Interrupts;

        public Message(Category category, string text, bool interrupts)
        {
            Category = category;
            Text = text;
            Interrupts = interrupts;
        }
    }
}

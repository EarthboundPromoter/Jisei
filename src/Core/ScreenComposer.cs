using System.Collections.Generic;
using System.Linq;

namespace Jisei.Core
{
    /// <summary>Wording for everything outside fights and menus, built from parts.</summary>
    public sealed partial class Composer
    {
        private bool ComposeScreen(SpeechEvent e, List<Message> messages)
        {
            switch (e)
            {
                case Told told:
                    var category = told.AnswersKeyPress && told.Category != Category.Focus ? Category.Review : told.Category;
                    Add(messages, category, Parts(told.Parts, told.Sentences ? ". " : ", "), told.AnswersKeyPress);
                    return true;
                case DialogueShown dialogue:
                    var line = _markup.Clean(dialogue.Text);
                    Add(messages, Category.Dialogue, dialogue.Speaker == null || line.Length == 0
                        ? line : _strings.Get("dialogue.says", _markup.Clean(dialogue.Speaker), line), dialogue.FollowsKeyPress);
                    return true;
                case HelpShown help:
                    Add(messages, Category.Review, Join(". ", help.Lines.Select(key => _strings.Get("help.line",
                        Part(key.Name), string.Join(" " + _strings.Get("sign.plus") + " ", key.Keys.Select(Button))))), true);
                    return true;
                default: return false;
            }
        }

        private string Parts(IEnumerable<object> parts, string separator) => Join(separator, parts.Select(Part));

        private string Part(object part)
        {
            switch (part)
            {
                case null: return "";
                case string text: return _markup.Clean(text);
                case Phrase phrase: return _strings.Get(phrase.Key, phrase.Args.Select(Part).ToArray<object>());
                case Several several: return Listed(several.Parts.Select(Part).Where(p => p.Length > 0));
                case Counted counted: return OutOf(counted.Text);
                case Amount amount: return Money(amount);
                case PriceState price: return Price(price);
                case PromptState prompt: return Prompt(prompt);
                case TileState tile: return Tile(tile);
                default: return part.ToString();
            }
        }

        private string Money(Amount amount)
        {
            switch (amount.Currency)
            {
                case Currency.Skulls: return _strings.Get(amount.Value == 1 ? "skull.one" : "skull.several", amount.Value);
                case Currency.Health: return _strings.Get("price.health", amount.Value);
                case Currency.MaxHealth: return _strings.Get("price.max-health", amount.Value);
                default: return Coins(amount.Value);
            }
        }

        private string Price(PriceState price) => Join(", ", new[]
        {
            Money(price.Amount),
            price.OnSale ? _strings.Get("price.on-sale") : "",
            price.CanAfford ? "" : _strings.Get("price.cant-afford"),
        });

        private string Prompt(PromptState prompt) => Join(", ", new[]
        {
            _strings.Get(prompt.Hold ? "prompt.hold" : "prompt.press", Part(prompt.Label), Button(prompt.Button)),
            prompt.Price == null ? "" : Price(prompt.Price),
        });
    }
}

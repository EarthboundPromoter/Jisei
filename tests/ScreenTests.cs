using System.Collections.Generic;
using Jisei.Core;

static partial class Program
{
    static Amount Coins(int value) => new Amount { Value = value };

    static FocusChanged On(params object[] parts)
    {
        var e = new FocusChanged();
        e.Parts.AddRange(parts);
        return e;
    }

    static void ScreenTests()
    {
        var skip = new PromptState { Label = "skip", Button = new ButtonName { Literal = "S" }, Hold = true };
        var reroll = new PromptState
        {
            Label = "reroll", Button = new ButtonName { Literal = "W" }, Hold = true,
            Price = new PriceState { Amount = Coins(3) },
        };
        Is("prompts", "Announcement: skip: hold S. reroll: hold W, 3 coins", Say(new Told(skip, reroll) { Sentences = true }));
        Is("tapped", "Announcement: continue: Escape",
            Say(new Told(new PromptState { Label = "continue", Button = new ButtonName { Literal = "Escape" } })));
        Is("nothing to tell", "", Say(new Told(null, "")));

        var item = On("Bone soup", "Service", new PriceState { Amount = Coins(4), OnSale = true, CanAfford = false });
        item.Details.Add("Fully heal");
        item.Headings.Add("Blood\n&\nBone");
        item.Headings.Add(Coins(1));
        item.Waits = true;
        Is("shop item", "Focus: Blood & Bone. 1 coin. Bone soup, Service, 4 coins, on sale, can't afford | Description: Fully heal", Say(item));
        Is("currencies", "Announcement: 1 skull, 2 health, 3 maximum health", Say(new Told(
            new Amount { Currency = Currency.Skulls, Value = 1 }, new Amount { Currency = Currency.Health, Value = 2 },
            new Amount { Currency = Currency.MaxHealth, Value = 3 })));

        var ways = new Several();
        ways.Parts.Add("Bamboo\nGrove");
        ways.Parts.Add(new Phrase("map.covered"));
        Is("map", "Focus!: Camp, you are here, leads to Bamboo Grove and somewhere covered",
            Say(On("Camp", new Phrase("map.here"), new Phrase("map.leads-to", ways))));

        var tile = new FocusChanged
        {
            Tile = new TileState { Name = "Arrow", Damage = 2, Cooldown = 3, Refused = "<color=#ff>Cannot upgrade.</color>\nMax damage reached." },
        };
        tile.Headings.Add("+1 Damage");
        tile.Tile.Details.Add("Hits the first enemy.");
        tile.Details.Add(new PromptState { Label = new Phrase("prompt.take"), Button = new ButtonName { Literal = "Enter" }, Hold = true });
        Is("tile that can't be upgraded",
            "Focus!: plus 1 Damage. Arrow, 2 damage, cooldown 3. Cannot upgrade. Max damage reached. | Description: Hits the first enemy. take: hold Enter",
            Say(tile));
        tile.Brief = true;
        Is("tile, brief", "Focus!: plus 1 Damage. Arrow, 2 damage, cooldown 3. Cannot upgrade. Max damage reached.", Say(tile));
        var chosen = new FocusChanged { Tile = new TileState { Name = "Arrow", Cooldown = 3 }, Brief = true };
        chosen.Parts.Add(new Phrase("tile.chosen"));
        Is("tile put in", "Focus!: Arrow, cooldown 3. chosen", Say(chosen));
        Is("counted", "Announcement: tiles, 12 of 40, page 1 of 3",
            Say(new Told("tiles", new Counted { Text = "12/40" }, new Phrase("archive.page", new Counted { Text = "1/3" }))));
        Is("a cell of the camp", "Focus!: 1, shop", Say(new Told(1, "shop") { Category = Category.Focus, AnswersKeyPress = true }));
        Is("an answer", "Review!: bought Bone soup, 3 coins left",
            Say(new Told(new Phrase("shop.bought", "Bone soup"), new Phrase("shop.left", Coins(3))) { AnswersKeyPress = true }));
        Is("dialogue", "Dialogue: left: A Shard?", Say(new DialogueShown { Speaker = "left", Text = "A <color=#a>Shard</color>?" }));
        Is("nobody named", "Dialogue: Mao.", Say(new DialogueShown { Text = "Mao." }));

        var composer = new Composer(NewMarkup(), NewStrings());
        Is("new tiles on offer", "Review!: new tile: Arrow and Swirl", Say(new Told(
            new Phrase("reward.new-tiles", new Several { Parts = { "Arrow", "Swirl" } })) { AnswersKeyPress = true }));
        Is("an upgrade on offer", "Announcement: upgrade: Shockwave. empty slot",
            Say(new Told(new Phrase("reward.upgrade", "Shockwave"), "", new Phrase("reward.slot-empty")) { Sentences = true }));
        Is("a tile given up for coins", "Review!: Arrow gone, 12 coins",
            Say(new Told(new Phrase("tile.gone", "Arrow"), Coins(12)) { AnswersKeyPress = true }));
        Is("an upgrade out of reach", "PlayerAction: Arrow removed, 9 coins, can't afford", Say(new Told(
            new Phrase("tile.removed", "Arrow"), new PriceState { Amount = Coins(9), CanAfford = false }) { Category = Category.PlayerAction }));
        Is("a focus line cuts", true, composer.Compose(new Told("x") { Category = Category.Focus, AnswersKeyPress = true })[0].Interrupts);
        Is("an announcement waits", false, composer.Compose(new Told("x"))[0].Interrupts);
        Is("focus the game moved waits", false, composer.Compose(item)[0].Interrupts);

        var help = new HelpShown();
        help.Lines.Add(new KeyLine { Name = "Move left", Keys = { new ButtonName { Literal = "A" } } });
        help.Lines.Add(new KeyLine
        {
            Name = new Phrase("command.BoardFarLeft"), Keys = { new ButtonName { Literal = "Ctrl" }, new ButtonName { Literal = "Q" } },
        });
        Is("help", "Review!: Move left: A. board far left: Ctrl plus Q", Say(help));

        var page = new FocusChanged { PageTitle = "pause menu", Item = new ItemState { Label = "Continue" } };
        page.Headings.Add(new Phrase("days.cleared", new Counted { Text = "3/7" }));
        Is("menu page with medals", "Focus!: pause menu. days cleared: 3 of 7. Continue", Say(page));
    }
}

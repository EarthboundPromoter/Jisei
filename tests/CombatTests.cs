using System.Collections.Generic;
using System.Linq;
using Jisei.Core;
using WrathAccess.UI.Graph;

static partial class Program
{
    static readonly Fighter You = new Fighter { Id = 0, Name = "Wanderer", Cell = 4, IsPlayer = true };
    static Fighter F(string name, int cell) => new Fighter { Id = name + cell, Name = name, Cell = cell };
    static Fighter At(Fighter who, int cell) => new Fighter { Id = who.Id, Name = who.Name, Cell = cell, IsPlayer = who.IsPlayer };
    static HitFact Hit(Fighter who, int? damage) => new HitFact { Who = who, Damage = damage, ByActor = true };
    static HitFact Knock(Fighter who, Fighter other, bool dies = false) =>
        new HitFact { Who = who, Damage = 1, Collided = other, Died = dies };

    static string Act(string what, Fighter actor, params Fact[] facts) => Act(what, actor, false, facts);

    static string Act(string what, Fighter actor, bool failed, params Fact[] facts)
    {
        var report = new ActionReport { Category = Category.PlayerAction, What = what, Actor = actor, Attacks = what != "Push" && what != "Throw", Failed = failed };
        report.Facts.AddRange(facts);
        return Say(report).Replace("PlayerAction: ", "");
    }

    static void ActionTests()
    {
        var a = F("Ashigaru", 5);
        var b = F("Ashigaru", 7);
        Is("hit", "Katana hits Ashigaru 5 for 2", Act("Katana", You, Hit(a, 2)));
        var kill = Hit(b, 2);
        kill.Died = true;
        Is("enemy on enemy", "Ashigaru 5, Katana hits Ashigaru 7 for 2, dies", Act("Katana", a, kill));
        Is("enemy on you", "Ashigaru 5, Katana hits you for 2", Act("Katana", a, Hit(You, 2)));
        Is("you die", "Ashigaru 5, Katana hits you for 2, you die",
            Act("Katana", a, new HitFact { Who = You, Damage = 2, ByActor = true, Died = true }));
        Is("miss", "Katana misses", Act("Katana", You));
        Is("no effect", "Grappling Hook, no effect", Act("Grappling Hook", You, true));
        Is("push", "Dragon Punch hits Ashigaru 5 for 2, to 8", Act("Dragon Punch", You, Hit(a, 2), new MoveFact { Who = a, To = 8 }));
        var pushed = At(a, 7);
        var other = F("Ashigaru", 8);
        Is("push into", "Dragon Punch hits Ashigaru 5 for 2, to 7, into Ashigaru 8, 1 each",
            Act("Dragon Punch", You, Hit(a, 2), new MoveFact { Who = a, To = 7 }, Knock(other, pushed), Knock(pushed, other)));
        Is("push into, one dies", "Push, Ashigaru 5 to 7, into Ashigaru 8, 1 each, Ashigaru 8 dies",
            Act("Push", You, new MoveFact { Who = a, To = 7 }, Knock(other, pushed, true), Knock(pushed, other)));
        Is("push into, both die", "Push, Ashigaru 5 into Ashigaru 8, 1 each, both die",
            Act("Push", You, Knock(other, a, true), Knock(a, other, true)));
        var shielded = new HitFact { Who = other, Result = HitResult.ShieldBroke, Collided = pushed };
        Is("push into a shield", "Push, Ashigaru 5 to 7, into Ashigaru 8, Ashigaru 7 takes 1, Ashigaru 8 shield broken",
            Act("Push", You, new MoveFact { Who = a, To = 7 }, shielded, Knock(pushed, other)));
        Is("shield", "Katana hits Ashigaru 5, shield broken",
            Act("Katana", You, new HitFact { Who = a, ByActor = true, Result = HitResult.ShieldBroke }));
        Is("same result", "Swirl hits 4 and 6 for 2 each", Act("Swirl", You, Hit(F("Ashigaru", 4), 2), Hit(F("Archer", 6), 2)));
        Is("three the same", "Swirl hits 4, 5 and 6 for 2 each",
            Act("Swirl", You, Hit(F("Ashigaru", 4), 2), Hit(a, 2), Hit(F("Archer", 6), 2)));
        Is("same death", "Swirl hits 4 and 6 for 2 each, die", Act("Swirl", You,
            new HitFact { Who = F("Ashigaru", 4), Damage = 2, ByActor = true, Died = true },
            new HitFact { Who = F("Archer", 6), Damage = 2, ByActor = true, Died = true }));
        Is("different results", "Swirl hits Ashigaru 4 for 2, hits Archer 6 for 3",
            Act("Swirl", You, Hit(F("Ashigaru", 4), 2), Hit(F("Archer", 6), 3)));
        Is("double strike", "Katana hits Ashigaru 5 for 2, then 2", Act("Katana", You, Hit(a, 2), Hit(a, 2)));
        Is("curse", "Katana hits Ashigaru 5 for 4, curse used up",
            Act("Katana", You, new HitFact { Who = a, Damage = 4, ByActor = true, CurseSpent = true }));
        Is("status", "Katana hits Ashigaru 5 for 2, poisoned",
            Act("Katana", You, Hit(a, 2), new ChangeFact { Who = a, Change = Change.Poisoned }));
        Is("practice dummy", "Katana hits Dummy 5", Act("Katana", You, Hit(F("Dummy", 5), null)));
        Is("actor moves first", "Charge, to 6, hits Ashigaru 7 for 2",
            Act("Charge", You, Hit(b, 2), new MoveFact { Who = You, To = 6 }));
        Is("moved before the blow", "Smoke Bomb, to 5, hits Ashigaru 5 for 1, to 4",
            Act("Smoke Bomb", You, new MoveFact { Who = You, To = 5 }, new MoveFact { Who = a, To = 4 }, Hit(At(a, 4), 1)));
        Is("steps join", "Throw, Ashigaru 5 to 1", Act("Throw", You, new MoveFact { Who = a, To = 3 }, new MoveFact { Who = a, To = 1 }));
        Is("no movement after all", "", Act(null, null, new MoveFact { Who = a, To = 4 }, new MoveFact { Who = a, To = 5 }));
        Is("your step", "to 5", Act(null, You, new MoveFact { Who = You, To = 5 }));
        Is("step with facing", "to 5, facing left", Act(null, You, new MoveFact { Who = You, To = 5, FacingRight = false }));
        Is("facing after a hit", "Charge, to 6, facing right, hits Ashigaru 7 for 2",
            Act("Charge", You, Hit(b, 2), new MoveFact { Who = You, To = 6, FacingRight = true }));
        Is("a turn says it", "to 5, turns right",
            Act(null, You, new MoveFact { Who = You, To = 5, FacingRight = false }, new TurnFact { Who = You, Right = true }));
        Is("enemies move", "Ashigaru 5 to 6, Ashigaru 7 to 8",
            Act(null, null, new MoveFact { Who = a, To = 6 }, new MoveFact { Who = b, To = 8 }));
        Is("turning", "Ashigaru 5 turns left", Act(null, null, new TurnFact { Who = a }));
        Is("poison", "Poison hits 5 and 7 for 1 each", Act("Poison", null, Hit(a, 1), Hit(b, 1)));
        Is("retaliation", "Thorns 6 hits Ashigaru 5 for 2", Act(null, F("Thorns", 6), Hit(a, 2)));
        Is("bomb placed", "Bomb, at 5", Say(Placed("Bomb")).Replace("PlayerAction: ", ""));
        Is("readies", "Ashigaru 5 readies Katana 2",
            Act(null, null, new ReadyFact { Who = a, Tile = new TileState { Name = "Katana", Damage = 2 } }));
        Is("potion", "Shield, shielded", Say(new ActionReport
        {
            Category = Category.PlayerAction, What = "Shield", Actor = You,
            Facts = { new ChangeFact { Who = You, Change = Change.Shielded } },
        }).Replace("PlayerAction: ", ""));
        Is("late damage", "Ashigaru 5 takes 2", Act(null, null, new HitFact { Who = a, Damage = 2 }));
        Is("hurt during another's action", "Ashigaru 5, Katana, no effect, you take 1",
            Act("Katana", a, true, new HitFact { Who = You, Damage = 1 }));
        Is("dying during another's action", "Ashigaru 5, Charge misses, to 6, you die",
            Act("Charge", a, new MoveFact { Who = a, To = 6 }, new ChangeFact { Who = You, Change = Change.Died }));
        Is("losing health", "Ashigaru 5, Charge misses, you take 1", Act("Charge", a, new HealthFact { Who = You, Delta = -1 }));
        Is("you are pushed into someone", "Ashigaru 5, Push, you to 6, into Ashigaru 7, 1 each, you die",
            Act("Push", a, new MoveFact { Who = You, To = 6 }, Knock(b, You), Knock(You, b, true)));
        Is("you are pushed into a shield", "Ashigaru 5, Push, you into Ashigaru 7, you take 1, Ashigaru 7 shield broken",
            Act("Push", a, new HitFact { Who = b, Result = HitResult.ShieldBroke, Collided = You }, Knock(You, b)));
        HitFact Hurt(int damage, int left) => new HitFact { Who = You, Damage = damage, ByActor = true, Left = left };
        Is("health left", "Ashigaru 5, Katana hits you for 2, 6 left", Act("Katana", a, Hurt(2, 6)));
        Is("health left after two", "Ashigaru 5, Katana hits you for 2, then 2, 4 left", Act("Katana", a, Hurt(2, 6), Hurt(2, 4)));
        Is("health left, then poisoned", "Ashigaru 5, Katana hits you for 2, 6 left, poisoned",
            Act("Katana", a, Hurt(2, 6), new ChangeFact { Who = You, Change = Change.Poisoned }));
        Is("you and an enemy hit", "Ashigaru 5, Swirl hits you for 2, 6 left, hits Archer 6 for 2",
            Act("Swirl", a, Hurt(2, 6), Hit(F("Archer", 6), 2)));
        Is("health left after a loss", "you take 1, 5 left", Act(null, You, new HealthFact { Who = You, Delta = -1, Left = 5 }));
        Is("health left after a collision", "Ashigaru 5, Push, you to 6, into Ashigaru 7, 1 each, you have 5 left", Act("Push", a,
            new MoveFact { Who = You, To = 6 }, Knock(b, You), new HitFact { Who = You, Damage = 1, Collided = b, Left = 5 }));
        Is("late damage to you", "you take 2", Act(null, You, new HitFact { Who = You, Damage = 2 }));
    }

    static ActionReport Placed(string what) => new ActionReport
    {
        Category = Category.PlayerAction, What = what, Actor = You, Facts = { new PlacedFact { Cell = 5 } },
    };

    static FighterState Enemy(string name, int cell, Intent intent) => new FighterState
    {
        Who = F(name, cell), Health = 3, MaxHealth = 4, Intent = intent,
    };

    static void BoardTests()
    {
        Is("empty cell", "Review!: 6, empty", Say(new CellRead { Number = 6 }));
        Is("things on a cell", "Review!: 6, about to be hit, trap, 2 coins, Edamame",
            Say(new CellRead { Number = 6, Trap = true, Warned = true, Coins = 2, Potions = { "Edamame" } }));
        Is("you", "Review!: 4, you, 8 of 10 health, facing right, shielded", Say(new CellRead
        {
            Number = 4,
            Fighters = { new FighterState { Who = You, Health = 8, MaxHealth = 10, FacingRight = true, Shield = true } },
        }));
        var e = Enemy("Ashigaru", 5, Intent.AttackingRight);
        e.Traits.Add("quick");
        e.Poisoned = true;
        e.Order = 1;
        e.Queue.Add(new TileState { Name = "Katana", Damage = 2 });
        e.Queue.Add(new TileState { Name = "Arrow", Damage = 1, Effects = { "Ice" } });
        Is("enemy cell", "Review!: 5, Ashigaru, quick, 3 of 4 health, facing left, poisoned, attacking right, first, Katana 2 then Arrow 1 Ice",
            Say(new CellRead { Number = 5, Fighters = { e } }));
        Is("intent read", "Review!: Ashigaru 5, attacking right, first, Katana 2 then Arrow 1 Ice", Say(new IntentRead { Enemy = e }));
        Is("nobody", "Review!: no enemies", Say(new IntentRead()));

        var walker = Enemy("Archer", 9, Intent.MovingLeft);
        walker.New = true;
        var sniper = Enemy("Sniper", 1, Intent.AttackingRight);
        sniper.Aimed.Add(4);
        var all = new IntentsShown { Enemies = { sniper, walker } };
        Is("intents", "Intent: Sniper 1, attacking right, aimed at 4. Archer 9 new, moving left", Say(all));
        all.Mode = IntentMode.Attacks;
        Is("attacks only", "Wave: new: Archer 9 | Intent: Sniper 1, attacking right, aimed at 4", Say(all));
        all.Mode = IntentMode.Off;
        Is("intents off", "Wave: new: Archer 9", Say(all));
        var frozen = Enemy("Archer", 9, Intent.Waiting);
        frozen.Frozen = true;
        Is("frozen", "Review!: Archer 9, frozen", Say(new IntentRead { Enemy = frozen }));
        foreach (Intent intent in System.Enum.GetValues(typeof(Intent)))
            if (intent != Intent.None) Is("word for " + intent, true, NewStrings().Has("intent." + intent.ToString().ToLowerInvariant()));
        foreach (Change change in System.Enum.GetValues(typeof(Change)))
            if (change != Change.Died) Is("word for " + change, true, NewStrings().Has("change." + change.ToString().ToLowerInvariant()));
    }

    static void ReadoutTests()
    {
        var tile = new TileState { Name = "Katana", Damage = 2, Cooldown = 3, Effects = { "Poison" }, Details = { "Hits the front.", "Poison: hurts" } };
        Is("tile", "Focus!: Katana, 2 damage, cooldown 3, Poison | Description: Hits the front. Poison: hurts", Say(new FocusChanged { Tile = tile }));
        Is("tile by itself", "Focus: Katana, 2 damage, cooldown 3, Poison", Say(new FocusChanged { Tile = tile, Brief = true, Waits = true }));
        Is("tile cooling", "Focus!: Dash, cooldown 4, ready in 2",
            Say(new FocusChanged { Tile = new TileState { Name = "Dash", Cooldown = 4, TurnsLeft = 2 } }));
        Is("tile in the queue", "Focus!: Dash second, cooldown 4",
            Say(new FocusChanged { Tile = new TileState { Name = "Dash", Cooldown = 4, Place = 2 } }));
        Is("tile queued", "Review!: Arrow queued first", Say(new TileQueued { Name = "Arrow", Place = 1 }));
        Is("unusable", "Focus!: EDAMAME. Heal 3. can't be used now",
            Say(new FocusChanged { Tooltip = "- EDAMAME -\nHeal 3", NoteKey = "potion.unusable" }));
        Is("wave", "Wave: wave 1 of 3", Say(new WaveShown { Text = "wave 1/3" }));
        Is("placed", "Wave: you at 4, facing right", Say(new PlayerPlaced { Cell = 4, FacingRight = true }));
        Is("blocked", "Review!: blocked, still at 4", Say(new ModNotice { Key = "move.blocked", Args = new object[] { 4 }, AnswersKeyPress = true }));
        Is("wave asked", "Review!: wave 1 of 3, Bamboo Grove", Say(new WaveShown { Text = "wave 1/3", Room = "Bamboo Grove", AnswersKeyPress = true }));
        Is("special", "Review!: Swap, ready in 3", Say(new SpecialMoveRead { Name = "Swap", Charge = 1, Cooldown = 4 }));
        Is("special ready", "Review!: Swap, ready", Say(new SpecialMoveRead { Name = "Swap", Charge = 4, Cooldown = 4 }));
        var dropped = new PickupsChanged();
        dropped.Items.Add(new KeyValuePair<string, int>(null, 5));
        dropped.Items.Add(new KeyValuePair<string, int>(null, 5));
        dropped.Items.Add(new KeyValuePair<string, int>("Edamame", 8));
        Is("dropped", "Pickup: 2 coins at 5, Edamame at 8", Say(dropped));
        var taken = new PickupsChanged { Taken = true };
        taken.Items.AddRange(dropped.Items);
        taken.Items.Add(new KeyValuePair<string, int>(null, 6));
        Is("taken", "Pickup: got 3 coins and Edamame", Say(taken));
        Is("danger", "Hazard: danger at 2 and 4. bomb about to explode at 6", Say(new DangerShown { Warned = { 4, 2 }, Bombs = { 6 } }));

        var panel = new PanelShown { Title = "moving" };
        panel.Parts.Add(new PanelPart { Text = "Move left", Button = new ButtonName { Literal = "A" } });
        panel.Parts.Add(new PanelPart { Text = "Moving" });
        panel.Parts.Add(new PanelPart { Button = new ButtonName { Key = "pad.xbox.buttonSouth" } });
        Is("panel", "Dialogue: moving. Move left: A. A", Say(panel));
        Is("list", "One of these: moving. adding a tile. attacking",
            NewMarkup().Clean("One of these:\n- moving\n- adding a tile\n- attacking"));
        Is("marker", "Dialogue: Next at 8", Say(new MarkerShown { Text = "Next", Cell = 8 }));
    }

    static void GraphTests()
    {
        int player = 2;
        GraphRender Render()
        {
            var row = new GraphBuilder().StartRow();
            for (int i = 0; i < 5; i++)
                row.AddItem(ControlId.Structural(i), new NodeVtable { Announcements = new[] { NodeAnnouncement.Static("") } });
            return row.EndRow().SetStart(ControlId.Structural(player)).Build();
        }
        var graph = new KeyGraph(Render, new GraphState());
        Is("starts beside the player", 3, graph.Move(GraphDir.Right).To.Id.StructuralKey);
        player = 0;
        Is("stays on its cell", 4, graph.Move(GraphDir.Right).To.Id.StructuralKey);
        Is("stops at the end", false, graph.Move(GraphDir.Right).Moved);
        Is("far end", 0, graph.MoveToEdge(GraphDir.Left).To.Id.StructuralKey);
    }
}

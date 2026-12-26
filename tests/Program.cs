using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Jisei.Core;

static partial class Program
{
    static int _failed, _ran;
    static readonly List<string> Log = new List<string>();

    static void Is(string what, object expected, object actual)
    {
        _ran++;
        if (Equals(expected, actual)) return;
        _failed++;
        Console.WriteLine("FAIL " + what + "\n  expected: " + expected + "\n  actual:   " + actual);
    }

    static Strings NewStrings() => new Strings(Log.Add);
    static Markup NewMarkup() => new Markup(new[] { "[bright_yellow]", "[orange]", "[end_color]" }, NewStrings(), Log.Add);
    static string Say(SpeechEvent e) => string.Join(" | ", new Composer(NewMarkup(), NewStrings()).Compose(e)
        .Select(m => m.Category + (m.Interrupts ? "!" : "") + ": " + m.Text));

    static int Main()
    {
        MarkupTests(); ComposerTests(); OutboxTests(); BindingTests(); NameTests(); StringTests(); RingTests();
        ActionTests(); BoardTests(); ReadoutTests(); GraphTests(); ScreenTests();
        Console.WriteLine(_ran - _failed + " of " + _ran + " passed");
        return _failed == 0 ? 0 : 1;
    }

    static void MarkupTests()
    {
        var m = NewMarkup();
        Is("null", "", m.Clean(null));
        Is("line wrap", "one two", m.Clean("one\ntwo"));
        Is("trailing wrap", "back", m.Clean("back\n"));
        Is("windows wrap", "one two", m.Clean("one\r\ntwo"));
        Is("japanese wrap", "\u5203\u7269", m.Clean("\u5203\n\u7269"));
        Is("known tags", "Hits twice.", m.Clean("Hits [bright_yellow]twice[end_color]."));
        Is("rich tags", "Hits twice.", m.Clean("Hits <color=#f8c53a>twice</color>."));
        Is("less-than is text", "if 2 < 3 or 4 > 1", m.Clean("if 2 < 3 or 4 > 1"));
        Is("vspace", "One. Two", m.Clean("One[vspace]Two"));
        Is("vspace after a stop", "One. Two", m.Clean("One.\n[vspace]Two"));
        Is("vspace expanded", "One. Two", m.Clean("One<line-height=50%>\n<line-height=100%>Two"));
        Is("header", "KATANA. Hits the front.",
            m.Clean("<color=#c7cfcc><size=+4>- KATANA -<size=+0></color>\n<line-height=50%>\n<line-height=100%>Hits the front."));
        Is("header brackets", "Name. Text", m.Clean("[begin_header]Name[end_header]\nText"));
        Is("dash in prose", "go - now - please", m.Clean("go - now - please"));
        Is("plus", "plus 1 damage", m.Clean("+1 damage"));
        Is("plus coloured", "plus 1 damage", m.Clean("<color=#363636>+1</color> damage"));
        Is("minus", "minus 2 cooldown", m.Clean("-2 cooldown"));
        Is("range", "2-7", m.Clean("2-7"));
        Is("ellipsis", "Wait...", m.Clean("Wait..."));
        Is("stutter", "One. Two", m.Clean("One.. Two"));
        Is("resolution", "resolution 1920 x 1080", m.Clean("resolution 1920 x 1080"));
        Log.Clear();
        Is("unknown tag kept", "[Somebody]", m.Clean("[Somebody]"));
        m.Clean("[Somebody]");
        Is("unknown tag logged once", 1, Log.Count);
    }

    static void ComposerTests()
    {
        Is("item", "Focus!: New run", Say(new FocusChanged { Item = new ItemState { Label = "New run" } }));
        Is("slider", "Focus!: master volume: 6 of 10",
            Say(new FocusChanged { Item = new ItemState { Label = "master volume:", Value = 6, Maximum = 10 } }));
        Is("slider without colon", "Focus!: volume, 6 of 10",
            Say(new FocusChanged { Item = new ItemState { Label = "volume", Value = 6, Maximum = 10 } }));
        Is("slider moved", "Focus!: 7", Say(new ItemChanged { Item = new ItemState { Label = "volume", Value = 7, Maximum = 10 } }));
        Is("toggle flipped", "Focus!: fullscreen: no", Say(new ItemChanged { Item = new ItemState { Label = "fullscreen: no" } }));
        Is("page", "Focus!: options. Back",
            Say(new FocusChanged { PageTitle = "options", Item = new ItemState { Label = "Back" } }));
        Is("warning page", "Focus!: delete save data. Are you sure? All progress will be lost! back",
            Say(new FocusChanged { PageTitle = "delete save data", PageText = { "Are you sure?\nAll progress will be lost!" }, Item = new ItemState { Label = "back\n" } }));
        Is("tooltip follows", "Focus!: continue | Description: Hero: Wanderer",
            Say(new FocusChanged { Item = new ItemState { Label = "continue" }, Tooltip = "Hero: Wanderer" }));
        Is("tooltip as name", "Focus!: STAMP. Win once",
            Say(new FocusChanged { Tooltip = "<size=+4>- STAMP -<size=+0>\nWin once" }));
        Is("binding", "Focus!: Attack, Space",
            Say(new FocusChanged { Item = new ItemState { Label = "Attack", Binding = new ButtonName { Literal = "Space" } } }));
        Is("binding on pad", "Focus!: Attack, Cross",
            Say(new FocusChanged { Item = new ItemState { Label = "Attack", Binding = new ButtonName { Key = "pad.playstation.buttonSouth" } } }));
        Is("no binding", "Focus!: Attack, not bound",
            Say(new FocusChanged { Item = new ItemState { Label = "Attack", Binding = new ButtonName() } }));
        var layout = new ItemState { Label = "scheme: A" };
        layout.Layout.Add(new KeyValuePair<ButtonName, string>(new ButtonName { Key = "pad.xbox.buttonSouth" }, "Interact"));
        layout.Layout.Add(new KeyValuePair<ButtonName, string>(new ButtonName { Key = "pad.xbox.buttonEast" }, "Wait"));
        Is("layout", "Focus!: scheme: A | Description: A, Interact. B, Wait", Say(new ItemChanged { Item = layout }));
        Is("nothing to say", "", Say(new FocusChanged()));
        Is("shown text", "Announcement: Press any key", Say(new TextShown { Text = "Press\nany key" }));
        Is("moved", "Announcement: Wait is now Q", Say(new BindingMoved { Action = "Wait", Button = new ButtonName { Literal = "Q" } }));
        Is("flag", "Review!: Flagged.", Say(new ModNotice { Key = "dev.flagged", AnswersKeyPress = true }));
    }

    static void OutboxTests()
    {
        var box = new Outbox();
        box.Add(new Message(Category.Announcement, "news", false));
        box.Add(new Message(Category.Focus, "item", true));
        box.Add(new Message(Category.Focus, "item", true));
        box.Add(new Message(Category.Review, "reply", true));
        box.Add(new Message(Category.Announcement, "news", false));
        Is("order", "item! reply news news", string.Join(" ", box.Drain().Select(m => m.Text + (m.Interrupts ? "!" : ""))));
        Is("drained", 0, box.Drain().Count);

        var focus = new Message(Category.Focus, "item", true);
        var about = new Message(Category.Description, "about", false);
        var both = new List<Message> { focus, about };
        Is("interrupt handed on", true, Outbox.KeepInterrupt(both, new List<Message> { about })[0].Interrupts);
        Is("interrupt left alone", false, Outbox.KeepInterrupt(both, new List<Message> { focus, about })[1].Interrupts);
        Is("quiet news stays quiet", false,
            Outbox.KeepInterrupt(new List<Message> { about }, new List<Message> { about })[0].Interrupts);
    }

    static void BindingTests()
    {
        var none = new HashSet<string>();
        var ctrl = new HashSet<string> { "Ctrl" };
        var q = Binding.Parse("key:Q");
        var ctrlQ = Binding.Parse("key: Ctrl + Q");
        Is("plain fires", true, q.Fires(true, none));
        Is("plain not with ctrl", false, q.Fires(true, ctrl));
        Is("chord fires", true, ctrlQ.Fires(true, ctrl));
        Is("chord not bare", false, ctrlQ.Fires(true, none));
        Is("chord not with more", false, ctrlQ.Fires(true, new HashSet<string> { "Ctrl", "Shift" }));
        Is("not pressed", false, q.Fires(false, none));
        var step = Binding.Parse("key:Ctrl+LeftArrow");
        var both = new HashSet<string> { "Ctrl", "Shift" };
        Is("far end is not a step", false, step.Fires(true, both));
        Is("far end", true, Binding.Parse("key:Ctrl+Shift+LeftArrow").Fires(true, both));
        Is("bare arrow is the game's", false, step.Fires(true, none));
        var shift = new HashSet<string> { "Shift" };
        var bound = new[] { q, ctrlQ, Binding.Parse("key:Tab"), Binding.Parse("key:Shift+Tab") };
        Is("shift ignored where unbound", true, Binding.IgnoresShift("Q", shift, bound));
        Is("shift kept where bound", false, Binding.IgnoresShift("tab", shift, bound));
        Is("ctrl and shift kept", false, Binding.IgnoresShift("Q", new HashSet<string> { "Ctrl", "Shift" }, bound));
        Is("no shift, nothing to ignore", false, Binding.IgnoresShift("Q", none, bound));
        var pad = Binding.Parse("pad:leftShoulder+rightStick/left");
        Is("layouts told apart", "Pad LegacyPad Keyboard", string.Join(" ", new[] { pad, Binding.Parse("legacy:leftStickPress"), q }.Select(b => b.Device)));
        Is("pad trigger", "rightStick/left", pad.Trigger);
        Is("pad modifier", true, pad.Fires(true, new HashSet<string> { "leftShoulder" }));
        foreach (var bad in new[] { "Q", "key:", "key:Q+E", "mouse:left", "key:Ctrl+" })
        {
            bool threw = false;
            try { Binding.Parse(bad); } catch (FormatException) { threw = true; }
            Is("rejects " + bad, true, threw);
        }
    }

    static void NameTests()
    {
        var s = NewStrings();
        string Name(string control, string style) => PadNames.KeyFor("<Gamepad>/" + control, style, s);
        Is("xbox south", "A", s.Get(Name("buttonSouth", "xbox")));
        Is("switch south", "B", s.Get(Name("buttonSouth", "switch")));
        Is("shared", "D-pad up", s.Get(Name("dpad/up", "playstation")));
        Is("not a pad", null, PadNames.KeyFor("<Keyboard>/space", "xbox", s));
        foreach (var style in new[] { "xbox", "switch", "playstation" })
            foreach (var control in new[] { "buttonSouth", "buttonEast", "buttonWest", "buttonNorth", "leftShoulder",
                "rightShoulder", "leftTrigger", "rightTrigger", "select", "start", "leftStickPress", "rightStickPress",
                "leftStick/up", "rightStick/down", "dpad/left" })
                Is(style + " " + control, true, Name(control, style) != null);
    }

    static void StringTests()
    {
        Log.Clear();
        var s = NewStrings();
        Is("overrides", 2, s.LoadOverrides(new[] { "# note", "", "sign.plus = and", "nonsense", "no.such = x", "slider.value = {0} {9}" }));
        Is("override used", "and", s.Get("sign.plus"));
        Is("bad override falls back", "1 of 2", s.Get("slider.value", 1, 2));
        Is("missing key speaks itself", "no.key", s.Get("no.key"));
        Is("all four faults logged", 4, Log.Count);
    }

    static void RingTests()
    {
        var ring = new Ring<string>(3);
        Is("empty", 0, ring.Read(0, 10).Count);
        foreach (var x in "abcde") ring.Add(x.ToString());
        Is("wraps", "3c4d5e", string.Concat(ring.Read(0, 10).Select(e => e.Number + e.Value)));
        Is("since", "5e", string.Concat(ring.Read(4, 10).Select(e => e.Number + e.Value)));
        Is("newest", "4d5e", string.Concat(ring.Newest(2).Select(e => e.Number + e.Value)));
        Is("wait times out", false, ring.WaitPast(5, 20));
        var waiting = Task.Run(() => ring.WaitPast(5, 5000));
        ring.Add("f");
        Is("wait wakes", true, waiting.Result);
    }
}

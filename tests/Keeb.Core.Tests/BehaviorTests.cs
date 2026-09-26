using Keeb.Core;

public class BehaviorTests
{
    static readonly Layout L = Json.LoadLayout("""
        {"name":"b","layers":[
          {"id":"base","rows":[{"keys":[
            {"id":"f","tap":{"type":"text","text":"f"},"behavior":{"type":"modTap","hold":{"type":"modifier","modifier":"Ctrl"},"termMs":200}},
            {"id":"spc","tap":{"type":"space"},"behavior":{"type":"modTap","hold":{"type":"layer","mode":"MO","target":"nav"}}},
            {"id":"td","tap":{"type":"text","text":"1"},"behavior":{"type":"tapDance","windowMs":250,"actions":[
              {"type":"text","text":"1"},{"type":"text","text":"2"},{"type":"text","text":"3"}]}},
            "jkc",
            {"tap":{"type":"leader"}}]}]},
          {"id":"nav","rows":[{"keys":[{"tap":{"type":"keycode","code":"Left"}}]}]}
        ],
        "combos":[{"keys":["j","k"],"action":{"type":"keycode","code":"Esc"},"windowMs":60}],
        "leaders":[{"sequence":"em","action":{"type":"text","text":"me@example.com"}}]}
        """);

    static Key K(string name) => L.Layers.SelectMany(x => x.Rows).SelectMany(r => r.Keys).First(k => k.Name == name);
    static Step Do(string text) => new(StepKind.Do, new TextAction(text));

    [Fact]
    public void ModTapTapVsHold()
    {
        var b = new Behaviors(L);
        b.Press(1, K("f"), 0);
        Assert.Equal([Do("f")], b.Release(1, K("f"), K("f").Tap, 120));

        b.Press(1, K("f"), 1000);
        Assert.Empty(b.Tick(1100));
        Assert.Equal([new Step(StepKind.HoldOn, new ModifierAction(Mods.Ctrl))], b.Tick(1250));
        Assert.Equal([new Step(StepKind.HoldOff, new ModifierAction(Mods.Ctrl))], b.Release(1, K("f"), K("f").Tap, 1400));
    }

    [Fact]
    public void ModTapHoldsWhenAnotherKeyIsPressed()
    {
        var b = new Behaviors(L);
        b.Press(1, K("f"), 0);
        Assert.Equal([new Step(StepKind.HoldOn, new ModifierAction(Mods.Ctrl))], b.Press(2, K("c"), 50));
        Assert.Equal([Do("c")], b.Release(2, K("c"), K("c").Tap, 80));
        Assert.Equal(StepKind.HoldOff, Assert.Single(b.Release(1, K("f"), K("f").Tap, 100)).Kind);
    }

    [Fact]
    public void ModTapThroughKeyboardStateSendsCtrlC()
    {
        var kb = new KeyboardState([L], new Settings(), _ => null, _ => null);
        kb.Handle(new(GestureKind.Press, 1, K("f"), 0));
        kb.Handle(new(GestureKind.Press, 2, K("c"), 50));
        Assert.Contains(new SendKey("c", Mods.Ctrl), kb.Handle(new(GestureKind.Tap, 2, K("c"), 70) { Final = true }));
        kb.Handle(new(GestureKind.Tap, 1, K("f"), 90) { Final = true });
        Assert.Equal(Mods.None, kb.Mods);

        // layer-tap: hold space for the nav layer
        kb.Handle(new(GestureKind.Press, 3, K("spc"), 1000));
        Assert.Contains(new ShowLayout(0, "nav"), kb.Tick(1300));
        Assert.Contains(new ShowLayout(0, "base"), kb.Handle(new(GestureKind.Tap, 3, K("spc"), 1500) { Final = true }));
    }

    [Theory]
    [InlineData(1, "1")]
    [InlineData(2, "2")]
    public void TapDanceCountsTapsInTheWindow(int taps, string expected)
    {
        var b = new Behaviors(L);
        var td = K("td");
        long t = 0;
        for (int i = 0; i < taps; i++, t += 100)
        {
            b.Press(1, td, t);
            Assert.Empty(b.Release(1, td, td.Tap, t + 30));
        }
        Assert.Empty(b.Tick(t + 100));
        Assert.Equal([Do(expected)], b.Tick(t + 400));
    }

    [Fact]
    public void TapDanceMaxFiresImmediatelyAndSlowTapsRestart()
    {
        var b = new Behaviors(L);
        var td = K("td");
        b.Press(1, td, 0); b.Release(1, td, td.Tap, 20);
        b.Press(1, td, 100); b.Release(1, td, td.Tap, 120);
        b.Press(1, td, 200);
        Assert.Equal([Do("3")], b.Release(1, td, td.Tap, 220));

        b.Press(1, td, 1000); b.Release(1, td, td.Tap, 1020);
        Assert.Equal([Do("1")], b.Tick(1400)); // window closed: one tap
    }

    [Fact]
    public void ComboWithinWindow()
    {
        var b = new Behaviors(L);
        Assert.Empty(b.Press(1, K("j"), 0));
        Assert.Equal([new Step(StepKind.Do, new KeyCodeAction(KeyCode.Esc))], b.Press(2, K("k"), 40));
        Assert.Empty(b.Release(1, K("j"), K("j").Tap, 80)); // swallowed
        Assert.Empty(b.Release(2, K("k"), K("k").Tap, 90));
    }

    [Fact]
    public void ComboOutsideWindowTypesBothKeys()
    {
        var b = new Behaviors(L);
        b.Press(1, K("j"), 0);
        Assert.Empty(b.Press(2, K("k"), 100));
        Assert.Equal([Do("j")], b.Release(1, K("j"), K("j").Tap, 120));
        Assert.Equal([Do("k")], b.Release(2, K("k"), K("k").Tap, 130));
    }

    [Fact]
    public void LeaderSequence()
    {
        var kb = new KeyboardState([L], new Settings(), _ => null, _ => null);
        kb.Do(new LeaderAction());
        Assert.Empty(kb.Do(new TextAction("e")).OfType<Commit>());
        Assert.Equal("me@example.com", Assert.Single(kb.Do(new TextAction("m")).OfType<Commit>()).Text);
        Assert.Equal("e", Assert.Single(kb.Do(new TextAction("e")).OfType<Commit>()).Text);
    }

    [Fact]
    public void DisabledBehaviorsJustTap()
    {
        var b = new Behaviors(L) { Enabled = false };
        b.Press(1, K("f"), 0);
        Assert.Empty(b.Tick(500));
        Assert.Equal([Do("f")], b.Release(1, K("f"), K("f").Tap, 600));
        b.Press(1, K("j"), 0);
        Assert.Empty(b.Press(2, K("k"), 10));
    }
}

public class ChordTests
{
    static readonly Layout Braille = Json.BuiltinLayout("braille");
    static Key D(int n) => Braille.Layers[0].Rows[0].Keys.First(k => k.Id == $"d{n}");
    static Step Do(string s) => new(StepKind.Do, new TextAction(s));

    [Fact]
    public void ChordFiresWhenTheLastKeyIsLifted()
    {
        var b = new Behaviors(Braille);
        Assert.Empty(b.Press(1, D(1), 0));
        Assert.Empty(b.Press(2, D(2), 30));
        Assert.Empty(b.Release(2, D(2), D(2).Tap, 90));
        Assert.Equal([Do("b")], b.Release(1, D(1), D(1).Tap, 100));
        b.Press(1, D(1), 200); // one key alone: its own chord
        Assert.Equal([Do("a")], b.Release(1, D(1), D(1).Tap, 250));
    }

    [Fact]
    public void RolledChordIsEveryKeyHeldAtSomePoint()
    {
        var b = new Behaviors(Braille);
        b.Press(1, D(1), 0); b.Press(2, D(5), 10);
        Assert.Empty(b.Release(1, D(1), D(1).Tap, 20));
        b.Press(3, D(4), 30);
        Assert.Empty(b.Release(2, D(5), D(5).Tap, 40));
        Assert.Equal([Do("d")], b.Release(3, D(4), D(4).Tap, 50)); // 145
    }

    [Fact]
    public void UnknownChordTypesNothingAndBrailleCoversTheAlphabet()
    {
        var b = new Behaviors(Braille);
        b.Press(1, D(4), 0); // dot 4 alone isn't a letter
        Assert.Empty(b.Release(1, D(4), D(4).Tap, 50));
        Assert.Empty(Braille.Validate());
        var typed = Braille.Chords.Select(c => ((TextAction)c.Action).Text).ToHashSet();
        Assert.All("abcdefghijklmnopqrstuvwxyz", c => Assert.Contains(c.ToString(), typed));
        Assert.Equal(Braille.Chords.Count, Braille.Chords.Select(c => string.Join("", c.Keys.Order())).Distinct().Count());
    }

    [Fact]
    public void ChordTypesThroughTheKeyboardWithShift()
    {
        var kb = new KeyboardState([Braille], new Settings { Suggestions = false });
        kb.StartInput(false);
        kb.Do(new ShiftAction());
        kb.Handle(new Gesture(GestureKind.Press, 1, D(1), 0));
        kb.Handle(new Gesture(GestureKind.Press, 2, D(2), 10));
        kb.Handle(new Gesture(GestureKind.Tap, 1, D(1), 50) { Final = true });
        var fx = kb.Handle(new Gesture(GestureKind.Tap, 2, D(2), 60) { Final = true });
        Assert.Contains(fx, e => e is Commit { Text: "B" } || e is SetComposing { Text: "B" });
    }
}

public class ChordEnTests
{
    [Fact]
    public void EightKeysAndTheirPairsTypeTheAlphabet()
    {
        var l = Json.BuiltinLayout("chord-en");
        var singles = l.Layers[0].Rows[0].Keys.Select(k => k.Tap).OfType<TextAction>().Select(t => t.Text);
        var typed = singles.Concat(l.Chords.Select(c => ((TextAction)c.Action).Text)).ToHashSet();
        Assert.All("abcdefghijklmnopqrstuvwxyz", c => Assert.Contains(c.ToString(), typed));
        Assert.All(l.Chords, c => Assert.Equal(2, c.Keys.Count));
    }
}

public class ChordSyntaxTests
{
    [Theory, InlineData("braille"), InlineData("chord-en")]
    public void BuiltInChordsRoundTripThroughText(string name)
    {
        var chords = Json.BuiltinLayout(name).Chords;
        var back = ActionSyntax.ParseChords(ActionSyntax.FormatChords(chords));
        Assert.Equal(chords.Select(c => (string.Join(' ', c.Keys), c.Action)), back.Select(c => (string.Join(' ', c.Keys), c.Action)));
    }

    [Fact]
    public void ParsesLinesAndRejectsBadOnes()
    {
        var c = ActionSyntax.ParseChords("a s = w\n\n  d1 d2 d4 = @enter  ");
        Assert.Equal(["d1", "d2", "d4"], c[1].Keys);
        Assert.IsType<EnterAction>(c[1].Action);
        Assert.Throws<FormatException>(() => ActionSyntax.ParseChords("a s w"));
        Assert.Throws<FormatException>(() => ActionSyntax.ParseChords(" = w"));
    }

    [Fact]
    public void ValidateFindsMissingKeysAndDuplicates()
    {
        var l = Json.BuiltinLayout("chord-en");
        l.Chords.Add(new Chord(["a", "zz"], new TextAction("?")));
        l.Chords.Add(new Chord(["s", "a"], new TextAction("!")));
        var errors = l.Validate();
        Assert.Contains(errors, e => e.Contains("'zz'"));
        Assert.Contains(errors, e => e.Contains("'a s' is listed twice"));
        Assert.Equal(["d3", "d2", "d1", "d4", "d5", "d6"], Json.BuiltinLayout("braille").KeyNames.Take(6));
        Assert.DoesNotContain("ShiftAction", Json.BuiltinLayout("braille").KeyNames);
    }
}

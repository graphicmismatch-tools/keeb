using Keeb.Core;

public class QmkExtrasTests
{
    static Key Find(Layout l, string text) => l.Layers[0].Rows.SelectMany(r => r.Keys).First(k => k.Tap is TextAction a && a.Text == text);
    static Key Shift(Layout l) => l.Layers[0].Rows.SelectMany(r => r.Keys).First(k => k.Tap is ShiftAction);

    [Fact]
    public void KeyOverrideTypesItsOwnShiftedCharacter()
    {
        var l = Json.LoadLayout("""{"name":"o","base":"qwerty","shifted":{",":";"}}""");
        var kb = new KeyboardState([l], new Settings(), _ => null, _ => null);
        var comma = Find(l, ",");
        kb.Handle(new(GestureKind.Tap, 1, Shift(l), 0) { Final = true });
        Assert.Equal(";", kb.LabelFor(comma));
        Assert.Contains(new Commit(";"), kb.Handle(new(GestureKind.Tap, 1, comma, 10) { Final = true }));
        Assert.False(kb.Shift);
        Assert.Contains(new Commit(","), kb.Handle(new(GestureKind.Tap, 1, comma, 20) { Final = true }));
    }

    [Fact]
    public void LayerTapSyntax()
    {
        Assert.Equal(new ModTap(new LayerAction(LayerMode.MO, "nav")), ActionSyntax.ParseBehavior("@lt:nav"));
        Assert.Equal(new ModTap(new LayerAction(LayerMode.MO, "nav"), 250), ActionSyntax.ParseBehavior("@lt:nav:250"));
        Assert.Throws<FormatException>(() => ActionSyntax.ParseBehavior("@lt:"));
    }

    [Fact]
    public void AutoShiftPutsTheCapitalFirstInThePopup()
    {
        var qwerty = Json.BuiltinLayout("qwerty");
        var l = AutoShift.Add(qwerty);
        Assert.Equal([new TextAction("Q"), new TextAction("1")], l.LongPressFor(Find(l, "q"))); // then the digit
        var e = l.LongPressFor(Find(l, "e"));
        Assert.Equal(new TextAction("E"), e[0]);
        Assert.Equal(qwerty.LongPressFor(Find(qwerty, "e")), e.Skip(1)); // the accents follow
        Assert.Equal([new TextAction("1")], qwerty.LongPressFor(Find(qwerty, "q"))); // the original is untouched
        var ko = Json.BuiltinLayout("ko");
        Assert.Same(ko, AutoShift.Add(ko)); // a composer: capitals are other letters there
    }

    [Fact]
    public void HoldingAPlainLetterTypesItsCapital()
    {
        var l = AutoShift.Add(Json.BuiltinLayout("qwerty"));
        var geo = new Geometry(l, "base", 1000, 400);
        var g = new Gestures(geo, new Settings());
        var q = geo.Keys.First(k => k.Key.Tap is TextAction { Text: "q" }).Rect.Center;
        g.Down(1, q.X, q.Y, 0);
        Assert.Contains(g.Tick(500), x => x.Kind == GestureKind.Popup);
        var up = g.Up(1, q.X, q.Y, 600).Single();
        var kb = new KeyboardState([l], new Settings(), _ => null, _ => null);
        Assert.Contains(new Commit("Q"), kb.Handle(up));
    }
}

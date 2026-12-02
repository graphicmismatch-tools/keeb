using Keeb.Core;

public class GeometryTests
{
    static readonly Geometry Qwerty = new(Json.BuiltinLayout("qwerty"), "base", 1000, 400);

    static string Text(KeyBox? kb) => ((TextAction)kb!.Key.Tap).Text;

    [Fact]
    public void LaysOutUnitsAndCentersShortRows()
    {
        Assert.Equal(100, Qwerty.Unit);
        var q = Qwerty.Keys.First(k => k.Key.Tap is TextAction { Text: "q" });
        Assert.Equal(new Rect(0, 0, 100, 100), q.Rect);
        var a = Qwerty.Keys.First(k => k.Key.Tap is TextAction { Text: "a" });
        Assert.Equal(50, a.Rect.X); // 9 keys in a 10-unit row: half a key of margin
        var space = Qwerty.Keys.First(k => k.Key.Tap is SpaceAction);
        Assert.Equal(400, space.Rect.W);
    }

    [Fact]
    public void HitTestFindsTheKeyOrTheNearest()
    {
        Assert.Equal("q", Text(Qwerty.HitTest(50, 50)));
        Assert.Equal("p", Text(Qwerty.HitTest(999, 1)));
        Assert.Equal("a", Text(Qwerty.HitTest(10, 150))); // in the left margin of the a-row
        Assert.Equal("g", Text(Qwerty.HitTest(Qwerty.Centers['g'])));
        Assert.Equal("p", Text(Qwerty.HitTest(2000, -50))); // outside: nearest
    }

    [Fact]
    public void AdjacencyIncludesDiagonalsOnly()
    {
        Assert.True(Qwerty.Adjacent('q', 'w'));
        Assert.True(Qwerty.Adjacent('s', 'e'));
        Assert.True(Qwerty.Adjacent('h', 'n'));
        Assert.False(Qwerty.Adjacent('q', 'e'));
        Assert.False(Qwerty.Adjacent('q', 'p'));
        Assert.Equal(26, Qwerty.Centers.Count);
    }

    [Fact]
    public void OneHandedNarrowsTheKeysToOneSide()
    {
        var geo = new Geometry(Json.BuiltinLayout("qwerty"), "base", 1000, 400, fit: new Settings { OneHanded = Hand.Right, OneHandedWidth = 0.7f });
        Assert.Equal(70, geo.Unit, 3);
        Assert.Equal(300, geo.Keys.Min(k => k.Rect.X), 3);
        Assert.Null(geo.HitTest(100, 50)); // the empty strip types nothing
        Assert.Equal("q", Text(geo.HitTest(310, 50)));
    }

    [Fact]
    public void SplitPutsAGapInEveryRow()
    {
        var geo = new Geometry(Json.BuiltinLayout("qwerty"), "base", 1200, 400, fit: new Settings { Split = SplitMode.Always, SplitGap = 2 });
        Assert.Equal(100, geo.Unit, 3);
        float X(string c) => geo.Keys.First(k => k.Key.Tap is TextAction t && t.Text == c).Rect.X;
        Assert.Equal(400, X("t"), 3); Assert.Equal(700, X("y"), 3);
        Assert.True(X("h") - X("g") >= 300); // g stays left, h goes right
        Assert.True(X("b") - X("v") >= 300);
        var space = geo.Keys.First(k => k.Key.Tap is SpaceAction);
        Assert.True(space.Rect.X < 600 && space.Rect.X + space.Rect.W > 600); // spans the gap
        foreach (var row in geo.Keys.GroupBy(k => k.Row))
            foreach (var (a, b) in row.Zip(row.Skip(1))) Assert.True(a.Rect.X + a.Rect.W <= b.Rect.X + 0.01f);
        Assert.Equal(1200, new Geometry(Json.BuiltinLayout("qwerty"), "base", 1200, 400, fit: new Settings { Split = SplitMode.Landscape }).Unit * 10, 3);
    }

    [Fact]
    public void WorksForNonLatinLayers()
    {
        var ru = new Geometry(Json.BuiltinLayout("ru"), "base", 1100, 400);
        Assert.True(ru.Centers.ContainsKey('ж'));
        Assert.True(ru.Adjacent('ф', 'ы'));
        var sym = new Geometry(Json.BuiltinLayout("ru"), "symbols", 1000, 400);
        Assert.Empty(sym.Centers);
    }
}

public class PopupTests
{
    [Fact]
    public void PopupAtTheRightEdgeStaysOnScreenAndPicksWhatIsDrawn()
    {
        var qwerty = Json.BuiltinLayout("qwerty");
        var geo = new Geometry(qwerty, "base", 1000, 400);
        var p = geo.Keys.First(k => k.Key.Tap is TextAction { Text: "p" });
        var cells = Enumerable.Range(0, 6).Select(i => geo.PopupCell(p, 6, i)).ToList();
        Assert.All(cells, c => Assert.True(c.X >= 0 && c.X + c.W <= 1000.01f));
        for (int i = 0; i < 6; i++) Assert.Equal(i, geo.PopupChoice(p, 6, cells[i].Center.X, cells[i].Center.Y));
        Assert.All(cells, c => Assert.Equal(cells[0].Y, c.Y)); // six fit on one row
    }

    [Fact]
    public void ManyChoicesWrapOntoRowsAbove()
    {
        var geo = new Geometry(Json.BuiltinLayout("qwerty"), "base", 1000, 400);
        var dot = geo.Keys.First(k => k.Key.Tap is TextAction { Text: "." });
        int n = geo.Layout.LongPressFor(dot.Key).Count;
        Assert.True(n > Geometry.PopupPerRow, $"the period has {n} choices");
        var cells = Enumerable.Range(0, n).Select(i => geo.PopupCell(dot, n, i)).ToList();
        Assert.All(cells, c => Assert.True(c.X >= 0 && c.X + c.W <= 1000.01f && c.Y >= 0 && c.Y + c.H <= 400.01f));
        Assert.Equal(dot.Rect.Y - dot.Rect.H, cells[0].Y, 3); // the first row right above the key
        Assert.True(cells[Geometry.PopupPerRow].Y < cells[0].Y); // the next row above it
        Assert.Equal(dot.Rect.W, cells[0].W, 3); // full-size cells, not squeezed
        for (int i = 0; i < n; i++) Assert.Equal(i, geo.PopupChoice(dot, n, cells[i].Center.X, cells[i].Center.Y));
        // Past the last cell of a short top row: the last choice. Far above or below: the nearest row.
        Assert.Equal(n - 1, geo.PopupChoice(dot, n, 999, cells[^1].Center.Y));
        Assert.Equal(0, geo.PopupChoice(dot, n, cells[0].Center.X, 399));

        // A top-row key: no room above, so the popup comes down over the keys instead of off the screen.
        var q = geo.Keys.First(k => k.Key.Tap is TextAction { Text: "q" });
        var top = Enumerable.Range(0, 20).Select(i => geo.PopupCell(q, 20, i)).ToList();
        Assert.All(top, c => Assert.True(c.Y >= -0.01f));
    }
}

public class SameKeySizeTests
{
    static Rect KeyRect(Layout l, string layer, Func<Key, bool> which) => new Geometry(l, layer, 1000, 400).Keys.First(b => which(b.Key)).Rect;

    [Fact]
    public void EveryPageUsesTheLetterPagesKeySize()
    {
        var qwertz = Json.BuiltinLayout("qwertz"); // 11 letters across, symbols 10
        var letter = KeyRect(qwertz, "base", k => k.Tap is TextAction { Text: "q" });
        var digit = KeyRect(qwertz, "symbols", k => k.Tap is TextAction { Text: "1" });
        Assert.Equal(letter.W, digit.W, 2);
        Assert.Equal(letter.H, digit.H, 2);
        var symbols = new Geometry(qwertz, "symbols", 1000, 400);
        Assert.True(symbols.Keys.Min(k => k.Rect.X) > 1); // centered, not stretched
        var nav = new Geometry(qwertz, "nav", 1000, 400); // 8 across: centered with room at the sides
        Assert.Equal(letter.W, nav.Keys.First(k => k.Key.Width == 1).Rect.W, 2);
    }

    [Fact]
    public void AShorterPageSitsAtTheBottomWithTheSameRowHeight()
    {
        var l = Json.BuiltinLayout("qwerty-numbers"); // base has a slim digit row; symbols has 4 rows
        var q = KeyRect(l, "base", k => k.Tap is TextAction { Text: "q" });
        var at = KeyRect(l, "symbols", k => k.Tap is TextAction { Text: "@" });
        Assert.Equal(q.H, at.H, 2);
        var sym = new Geometry(l, "symbols", 1000, 400);
        Assert.Equal(400, sym.Keys.Max(k => k.Rect.Y + k.Rect.H), 1); // flush with the bottom
        Assert.True(sym.Keys.Min(k => k.Rect.Y) > 1); // the slim row's height is free at the top
    }

    [Fact]
    public void YourOwnSizesStillCount()
    {
        var l = Json.BuiltinLayout("qwerty");
        var sym = l.Find("symbols")!;
        sym.Rows[0].Keys[0].Width = 2; // a wider key on a page as wide as the base: the page shrinks to fit
        sym.Rows[1].Height = 1.5f;
        var g = new Geometry(l, "symbols", 1000, 400);
        var first = g.Keys.First(k => k.Row == 0).Rect;
        var second = g.Keys.First(k => k.Row == 0 && k.Rect.X > first.X).Rect;
        Assert.Equal(2 * second.W, first.W, 2);
        Assert.Equal(1.5f * first.H, g.Keys.First(k => k.Row == 1).Rect.H, 2);
        Assert.True(g.Keys.Max(k => k.Rect.X + k.Rect.W) <= 1000.01f);
    }

    [Fact]
    public void TheEmojiPageStillFills()
    {
        var l = Emoji.Expand(Json.BuiltinLayout("qwertz"));
        var g = new Geometry(l, "emoji", 1000, 400);
        Assert.Equal(1000, g.Keys.Where(k => k.Row == l.Find("emoji")!.Rows.Count - 1).Max(k => k.Rect.X + k.Rect.W), 1);
    }
}

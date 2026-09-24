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
        for (int i = 0; i < 6; i++) Assert.Equal(i, geo.PopupChoice(p, 6, cells[i].Center.X));
        // More items than fit across: cells shrink instead of running off.
        var many = Enumerable.Range(0, 30).Select(i => geo.PopupCell(p, 30, i)).ToList();
        Assert.True(many[^1].X + many[^1].W <= 1000.01f);
    }
}

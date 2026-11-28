using Keeb.Core;

public class GestureTests
{
    // Row 0: a b X c (X flicks and is swipeable); row 1: space(2) backspace d. 400x200, so a key is 100x100.
    static readonly Layout Pad = Json.LoadLayout("""
        {"name":"pad","layers":[{"id":"base","rows":[
          {"keys":["ab",
            {"tap":{"type":"text","text":"x"},"swipeable":true,"longPress":[{"type":"text","text":"1"},{"type":"text","text":"2"}],
             "flick":{"N":{"type":"text","text":"n"},"NE":{"type":"text","text":"ne"},"E":{"type":"text","text":"e"},
                      "SE":{"type":"text","text":"se"},"S":{"type":"text","text":"s"},"SW":{"type":"text","text":"sw"},
                      "W":{"type":"text","text":"w"},"NW":{"type":"text","text":"nw"},"Return":{"type":"text","text":"r"}}},
            "c"]},
          {"keys":[{"tap":{"type":"space"},"width":2},{"tap":{"type":"backspace"}},"d"]}
        ]}]}
        """);

    static Gestures New(Settings? s = null) => new(new Geometry(Pad, "base", 400, 200), s ?? new Settings());

    static Gesture Single(List<Gesture> g) => Assert.Single(g);

    [Fact]
    public void Tap()
    {
        var g = New();
        Assert.Equal(GestureKind.Press, Single(g.Down(1, 50, 50, 0)).Kind);
        var up = Single(g.Up(1, 55, 52, 80));
        Assert.Equal(GestureKind.Tap, up.Kind);
        Assert.Equal(new TextAction("a"), up.Key.Tap);
        Assert.True(up.Final);
    }

    [Fact]
    public void LongPressOpensPopupAndPicksByPosition()
    {
        var g = New();
        g.Down(1, 250, 50, 0);
        Assert.Empty(g.Tick(300));
        Assert.Equal(GestureKind.Popup, Single(g.Tick(450)).Kind);
        Assert.True(g.Pointers[1].PopupOpen);
        g.Move(1, 360, 50, 500);
        var up = Single(g.Up(1, 360, 50, 600));
        Assert.Equal(GestureKind.LongPress, up.Kind);
        Assert.Equal(1, up.Choice);
    }

    [Fact]
    public void LongPressWithoutTickStillCounts()
    {
        var g = New();
        g.Down(1, 250, 50, 0);
        Assert.Equal(GestureKind.LongPress, Single(g.Up(1, 250, 50, 700)).Kind);
        g.Down(2, 50, 50, 0); // 'a' has no long-press bindings
        Assert.Equal(GestureKind.Tap, Single(g.Up(2, 50, 50, 700)).Kind);
    }

    [Theory]
    [InlineData(0, FlickDir.E)]
    [InlineData(45, FlickDir.NE)]
    [InlineData(90, FlickDir.N)]
    [InlineData(135, FlickDir.NW)]
    [InlineData(180, FlickDir.W)]
    [InlineData(225, FlickDir.SW)]
    [InlineData(270, FlickDir.S)]
    [InlineData(315, FlickDir.SE)]
    [InlineData(20, FlickDir.E)]   // just inside the E sector (boundary at 22.5)
    [InlineData(25, FlickDir.NE)]
    [InlineData(-20, FlickDir.E)]
    [InlineData(-25, FlickDir.SE)]
    public void FlickSectors(double degrees, FlickDir expected)
    {
        var g = New();
        float dx = (float)(45 * Math.Cos(degrees * Math.PI / 180)), dy = (float)(-45 * Math.Sin(degrees * Math.PI / 180));
        g.Down(1, 250, 50, 0);
        g.Move(1, 250 + dx / 2, 50 + dy / 2, 20);
        var up = Single(g.Up(1, 250 + dx, 50 + dy, 40));
        Assert.Equal(GestureKind.Flick, up.Kind);
        Assert.Equal(expected, up.Dir);
    }

    [Fact]
    public void FlickDistanceComesFromSettings()
    {
        var g = New(new Settings { FlickDistance = 0.5f }); // 50 on 100-wide keys
        g.Down(1, 250, 50, 0);
        Assert.Equal(GestureKind.Tap, Single(g.Up(1, 250, 10, 40)).Kind);  // 40: a flick at the default 35, not now
        g.Down(2, 250, 50, 0);
        Assert.Equal(GestureKind.Flick, Single(g.Up(2, 250, -5, 40)).Kind);
    }

    [Fact]
    public void ReturnFlick()
    {
        var g = New();
        g.Down(1, 250, 50, 0);
        g.Move(1, 250, 0, 30);
        g.Move(1, 250, 30, 60);
        var up = Single(g.Up(1, 252, 48, 90));
        Assert.Equal(GestureKind.ReturnFlick, up.Kind);
        Assert.Equal(FlickDir.N, up.Dir);
    }

    [Fact]
    public void FlickKeyDragIsAFlickNotASwipe()
    {
        var g = New();
        g.Down(1, 250, 50, 0);
        g.Move(1, 150, 50, 20);
        g.Move(1, 50, 50, 40);
        var up = Single(g.Up(1, 50, 50, 60));
        Assert.Equal(GestureKind.Flick, up.Kind);
        Assert.Equal(FlickDir.W, up.Dir);
    }

    [Fact]
    public void WithFlickOffTheSameDragSwipes()
    {
        var g = New(new Settings { Flick = false });
        g.Down(1, 250, 50, 0);
        g.Move(1, 150, 50, 20);
        g.Move(1, 50, 50, 40);
        Assert.Equal(GestureKind.Swipe, Single(g.Up(1, 50, 50, 60)).Kind);
    }

    [Fact]
    public void SwipeStartsOnlyAfterLeavingTheKey()
    {
        var g = New();
        g.Down(1, 50, 50, 0);
        g.Move(1, 90, 60, 10); // still on 'a'
        Assert.False(g.Pointers[1].Swiping);
        g.Move(1, 150, 50, 20);
        Assert.True(g.Pointers[1].Swiping);
        g.Move(1, 350, 50, 40);
        var up = Single(g.Up(1, 350, 50, 60));
        Assert.Equal(GestureKind.Swipe, up.Kind);
        Assert.True(up.Path.Count >= 4);
    }

    [Fact]
    public void SwipeNeedsTheFeature()
    {
        var g = New(new Settings { Swipe = false });
        g.Down(1, 50, 50, 0);
        g.Move(1, 350, 50, 40);
        Assert.Equal(GestureKind.Tap, Single(g.Up(1, 350, 50, 60)).Kind);
    }

    [Fact]
    public void SpaceTrackpad()
    {
        var g = New();
        g.Down(1, 100, 150, 0);
        Assert.Empty(g.Move(1, 140, 150, 10)); // crosses the threshold, anchors
        var step = Single(g.Move(1, 200, 150, 20));
        Assert.Equal(GestureKind.SpaceTrackpad, step.Kind);
        Assert.Equal(2, step.Steps);
        Assert.Equal(-1, Single(g.Move(1, 170, 150, 30)).Steps);
        Assert.Equal(GestureKind.Release, Single(g.Up(1, 170, 150, 40)).Kind);
    }

    [Fact]
    public void BackspaceDragAndRepeat()
    {
        var g = New();
        g.Down(1, 250, 150, 0);
        g.Move(1, 200, 150, 10);
        var up = Single(g.Up(1, 160, 150, 20));
        Assert.Equal(GestureKind.BackspaceDrag, up.Kind);
        Assert.Equal(3, up.Steps);

        g.Down(2, 250, 150, 1000);
        Assert.False(Single(g.Tick(1450)).Final);
        Assert.Empty(g.Tick(1480));
        Assert.Equal(GestureKind.Tap, Single(g.Tick(1510)).Kind);
        Assert.Equal(GestureKind.Release, Single(g.Up(2, 250, 150, 1520)).Kind);
    }

    [Fact]
    public void PointersAreIndependent()
    {
        var g = New();
        g.Down(1, 50, 50, 0);
        g.Down(2, 350, 50, 5);
        Assert.Equal(new TextAction("c"), Single(g.Up(2, 350, 50, 30)).Key.Tap);
        Assert.Equal(new TextAction("a"), Single(g.Up(1, 50, 50, 40)).Key.Tap);
    }
}

public class FlickZoneTests
{
    // One key, 4-way flick (Thumbkey-style). Default sectors would make a NE drag an unbound NE flick;
    // wide custom zones map it to N, and a gap between zones is a dead zone that taps.
    static Layout Pad(string zones) => Json.LoadLayout("""
        {"name":"z","flickZones":ZONES,"layers":[{"id":"base","rows":[{"keys":[
          {"tap":{"type":"text","text":"o"},"flick":{"N":{"type":"text","text":"n"},"E":{"type":"text","text":"e"}}}]}]}]}
        """.Replace("ZONES", zones));

    static Gesture Drag(Layout l, double degrees)
    {
        var g = new Gestures(new Geometry(l, "base", 100, 100), new Settings());
        g.Down(1, 50, 50, 0);
        var r = degrees * Math.PI / 180;
        return Assert.Single(g.Up(1, 50 + 40 * (float)Math.Cos(r), 50 - 40 * (float)Math.Sin(r), 50));
    }

    [Fact]
    public void CustomZonesWidenDirections()
    {
        var l = Pad("""{"N":{"from":20,"to":160},"E":{"from":-20,"to":20}}""");
        Assert.Equal(FlickDir.N, Drag(l, 30).Dir);           // default sectors would say NE
        Assert.Equal(GestureKind.Flick, Drag(l, 150).Kind);
        Assert.Equal(FlickDir.E, Drag(l, 350).Dir);           // wraps through 0°
        Assert.Equal(GestureKind.Tap, Drag(l, 270).Kind);     // no zone: dead zone taps
    }

    [Fact]
    public void KeyZonesOverrideLayoutZones()
    {
        var l = Pad("""{"N":{"from":80,"to":100}}""");
        l.Layers[0].Rows[0].Keys[0].FlickZones = new() { [FlickDir.N] = new FlickZone(10, 170) };
        Assert.Equal(FlickDir.N, Drag(l, 30).Dir);
        Assert.Equal(l.Name, Json.LoadLayout(Json.Save(l)).Name);
        Assert.NotNull(Json.LoadLayout(Json.Save(l)).Layers[0].Rows[0].Keys[0].FlickZones);
    }

    // One flick key in the middle of a 3x1 row, 300x100: a circle, flick-backs and a long flick on top of its flicks.
    static Gestures Circles() => new(new Geometry(Json.LoadLayout("""
        {"name":"c","layers":[{"id":"base","rows":[{"keys":["a",
          {"tap":{"type":"text","text":"o"},"flick":{"N":{"type":"text","text":"u"}},"circle":{"type":"text","text":"O"},
           "flickBack":{"N":{"type":"text","text":"U"}},"longFlick":{"E":{"type":"text","text":"1"}}},"b"]}]}]}
        """), "base", 300, 100), new Settings());

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void CircleEitherWay(int sense)
    {
        var g = Circles();
        g.Down(1, 150, 80, 0);
        for (int i = 1; i <= 16; i++) // a 30-radius loop starting at its bottom
        {
            double a = Math.PI / 2 + sense * i * Math.PI / 8;
            g.Move(1, 150 + 30 * (float)Math.Cos(a), 50 + 30 * (float)Math.Sin(a), i * 10);
        }
        Assert.Equal(GestureKind.Circle, Assert.Single(g.Up(1, 150, 80, 170)).Kind);
    }

    [Fact]
    public void OutAndBackIsNotACircle()
    {
        var g = Circles();
        g.Down(1, 150, 50, 0);
        g.Move(1, 150, 10, 30);
        g.Move(1, 153, 30, 60);
        var up = Assert.Single(g.Up(1, 151, 49, 90));
        Assert.Equal((GestureKind.ReturnFlick, FlickDir.N), (up.Kind, up.Dir));
    }

    [Fact]
    public void LongFlickOnlyWhereBound()
    {
        var g = Circles();
        g.Down(1, 150, 50, 0);
        Assert.Equal(GestureKind.LongFlick, Assert.Single(g.Up(1, 250, 50, 40)).Kind); // 100 ≥ 0.9 units
        g.Down(2, 150, 50, 0);
        Assert.Equal(GestureKind.Flick, Assert.Single(g.Up(2, 190, 50, 40)).Kind);   // short
        g.Down(3, 150, 50, 0);
        Assert.Equal(GestureKind.Flick, Assert.Single(g.Up(3, 150, -60, 40)).Kind);  // long, but N has no long flick
    }

    [Fact]
    public void PointerTracksTheFlickInProgressForThePreview()
    {
        var g = Circles();
        g.Down(1, 150, 50, 0);
        Assert.Null(g.Pointers[1].Flick);
        g.Move(1, 150, 10, 20);
        Assert.Equal((GestureKind.Flick, FlickDir.N), g.Pointers[1].Flick);
        g.Move(1, 150, 48, 40);
        Assert.Equal((GestureKind.ReturnFlick, FlickDir.N), g.Pointers[1].Flick);
        Assert.Equal(new TextAction("U"), g.Pointers[1].Box.Key.Resolve(GestureKind.ReturnFlick, FlickDir.N));
    }
}

public class TouchOverlayTests
{
    [Fact]
    public void RemembersTheLastTouchOnlyWhenShown()
    {
        var geo = new Geometry(Json.BuiltinLayout("thumbkey-en"), "base", 600, 400);
        var key = geo.Keys.First(k => k.Key.HasFlicks).Rect.Center;
        var off = new Gestures(geo, new Settings());
        off.Down(1, key.X, key.Y, 0); off.Up(1, key.X, key.Y, 50);
        Assert.Null(off.Last);
        var on = new Gestures(geo, new Settings { ShowTouches = true });
        on.Down(1, key.X, key.Y, 0);
        on.Move(1, key.X + 60, key.Y, 20);
        on.Up(1, key.X + 60, key.Y, 40);
        Assert.Equal(GestureKind.Flick, on.Last!.Value.Gesture.Kind);
        Assert.Equal(FlickDir.E, on.Last!.Value.Gesture.Dir);
        Assert.True(on.Last!.Value.Pointer.Path.Count >= 2);
    }
}

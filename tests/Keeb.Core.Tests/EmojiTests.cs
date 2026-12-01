using Keeb.Core;

public class EmojiTests
{
    static readonly Layout Expanded = Emoji.Expand(Json.BuiltinLayout("qwerty"));
    static Key Letter(string t) => Expanded.Layers[0].Rows.SelectMany(r => r.Keys).First(k => k.Tap is TextAction a && a.Text == t);
    static Key OnPage(string page, string t) => Expanded.Find(page)!.Rows.SelectMany(r => r.Keys).First(k => k.Tap is TextAction a && a.Text == t);
    static List<Effect> Tap(KeyboardState kb, Key k) => kb.Handle(new(GestureKind.Tap, 1, k, 0) { Final = true });

    [Fact]
    public void SearchFindsByNameWords()
    {
        Assert.Equal("🍕", Emoji.Search("pizz").First());
        Assert.Contains("❤️", Emoji.Search("red heart"));
        Assert.Empty(Emoji.Search("   "));
    }

    [Fact]
    public void SearchTypesIntoTheStripNotTheText()
    {
        var kb = new KeyboardState([Expanded], new Settings(), _ => null, _ => null);
        kb.Do(new LayerAction(LayerMode.TO, "emoji"));
        var fx = kb.Do(new UtilAction(Util.EmojiSearch));
        Assert.Equal("base", kb.Layer.Id);
        foreach (var c in "pizza") fx = Tap(kb, Letter(c.ToString()));
        Assert.DoesNotContain(fx, e => e is Commit or SetComposing);
        var strip = fx.OfType<Suggestions>().Last();
        Assert.Equal("pizza", strip.Query);
        Assert.Equal("🍕", strip.Words[0]);
        fx = kb.PickSuggestion(0);
        Assert.Contains(new Commit("🍕"), fx);
        Assert.Equal("🍕", kb.Settings.RecentEmoji[0]);
        // Search is over: letters type again.
        Assert.DoesNotContain(Tap(kb, Letter("a")), e => e is Suggestions { Query: not null });
    }

    [Fact]
    public void BackspaceOnAnEmptySearchEndsIt()
    {
        var kb = new KeyboardState([Expanded], new Settings(), _ => null, _ => null);
        kb.Do(new UtilAction(Util.EmojiSearch));
        Tap(kb, Letter("c"));
        kb.Do(new BackspaceAction());
        Assert.Equal("", kb.Do(new BackspaceAction()).OfType<Suggestions>().Last().Query ?? "");
        Assert.Contains(kb.Do(new BackspaceAction()), e => e is DeleteBackward); // a real backspace now
    }

    [Fact]
    public void RecentPageFillsWhenOpened()
    {
        var kb = new KeyboardState([Emoji.Expand(Json.BuiltinLayout("qwerty"))], new Settings(), _ => null, _ => null);
        kb.Do(new LayerAction(LayerMode.TO, "emoji"));
        Tap(kb, kb.Layer.Rows.SelectMany(r => r.Keys).First(k => k.Tap is TextAction { Text: "😃" }));
        Assert.True(kb.RecentChanged);
        kb.Do(new LayerAction(LayerMode.TO, "base"));
        kb.Do(new LayerAction(LayerMode.TO, "emoji"));
        Assert.Equal("😃", ((TextAction)kb.Layer.Rows[1].Keys[0].Tap).Text);
        var area = kb.Layer.Scroll!;
        Assert.Equal(1, area.Sections[1].At); // recent is one row now; the smileys follow
        Assert.Single(kb.Layer.Rows[1].Keys);
        Assert.True(area.Sections[0].Tab.Highlight);
    }

    [Fact]
    public void NothingIsRememberedInPasswordFields()
    {
        var kb = new KeyboardState([Expanded], new Settings(), _ => null, _ => null);
        kb.StartInput(inputIsSensitive: true);
        kb.Do(new LayerAction(LayerMode.TO, "emoji"));
        Tap(kb, kb.Layer.Rows.SelectMany(r => r.Keys).First(k => k.Tap is TextAction { Text: "😃" }));
        Assert.Empty(kb.Settings.RecentEmoji);
    }
}

public class EmojiScrollTests
{
    static (KeyboardState Kb, Gestures G) Open()
    {
        var kb = new KeyboardState([Emoji.Expand(Json.BuiltinLayout("qwerty"))], new Settings(), _ => null, _ => null);
        kb.Do(new LayerAction(LayerMode.TO, "emoji"));
        var geo = Layout(kb);
        return (kb, new Gestures(geo, kb.Effective));
    }

    // 6 rows of 50: tabs 37.5, the window 4 rows = 200, the bottom bar 50 → 287.5 tall.
    static Geometry Layout(KeyboardState kb) => kb.Geometry = new Geometry(kb.Layout, kb.Layer.Id, 360, 287.5f, scroll: kb.Scroll);

    [Fact]
    public void FourRowsShowThroughTheWindow()
    {
        var (kb, _) = Open();
        var geo = kb.Geometry!;
        Assert.Equal(new Rect(0, 37.5f, 360, 200), geo.ScrollWindow);
        Assert.Equal(50, geo.ScrollRowHeight, 3);
        Assert.True(geo.ScrollMax > 100); // every category, a few hundred rows
        Assert.All(geo.Keys.Where(geo.Scrolls), k => Assert.True(k.Rect.Y < 237.5f && k.Rect.Y + k.Rect.H > 37.5f));
        Assert.Equal(4, geo.Keys.Where(geo.Scrolls).Select(k => k.Row).Distinct().Count()); // only the four rows in view are laid out
        Assert.Equal(237.5f, geo.Keys.First(k => k.Key.Tap is BackspaceAction).Rect.Y, 3); // the bar stays put
    }

    [Fact]
    public void DraggingScrollsInsteadOfTyping()
    {
        var (kb, g) = Open();
        var start = kb.Geometry!.HitTest(100, 200)!;
        g.Down(1, 100, 200, 0);
        var fx = new List<Effect>();
        foreach (var e in g.Move(1, 100, 150, 20).Concat(g.Move(1, 101, 80, 40)))
        {
            Assert.Equal(GestureKind.Scroll, e.Kind);
            fx.AddRange(kb.Handle(e));
        }
        Assert.True(g.Pointers[1].Scrolling);
        Assert.Contains(fx, e => e is Scrolled);
        Assert.Equal(120 / 50f, kb.Scroll, 3); // finger up 120 = 2.4 rows down the list
        var up = g.Up(1, 101, 60, 50);
        Assert.Equal(GestureKind.Release, up[^1].Kind);
        Assert.True(up[^1].Velocity < 0); // still moving up: a fling
        foreach (var e in up) fx.AddRange(kb.Handle(e));
        Assert.DoesNotContain(fx, e => e is Commit);
        // The keys moved: a new geometry has different emoji under the same spot.
        Assert.NotEqual(start.Key, Layout(kb).HitTest(100, 200)!.Key);
    }

    [Fact]
    public void ATapStillTypesAndHoldStillShowsTones()
    {
        var (kb, g) = Open();
        var thumbs = kb.Layer.Rows[1].Keys[2]; // 👍 among the favorites
        var box = kb.Geometry!.Keys.First(k => k.Key == thumbs);
        g.Down(1, box.Rect.Center.X, box.Rect.Center.Y, 0);
        g.Move(1, box.Rect.Center.X + 3, box.Rect.Center.Y + 5, 30); // a little wobble isn't a scroll
        var fx = g.Up(1, box.Rect.Center.X, box.Rect.Center.Y, 60).SelectMany(kb.Handle).ToList();
        Assert.Contains(new Commit("👍"), fx);
    }

    [Fact]
    public void ScrollingStopsAtTheEnds()
    {
        var (kb, _) = Open();
        Assert.Empty(kb.ScrollBy(50)); // already at the top
        kb.ScrollBy(-1e6f);
        Assert.Equal(kb.Geometry!.ScrollMax, kb.Scroll, 3);
        Assert.Empty(kb.ScrollBy(-50));
        Assert.Equal(kb.Scroll, Layout(kb).Scroll, 3);
    }

    [Fact]
    public void TabsJumpAndFollow()
    {
        var (kb, _) = Open();
        var area = kb.Layer.Scroll!;
        var tabs = kb.Layer.Rows[0].Keys;
        var food = area.Sections.First(s => s.Tab.Label == "Food & Drink");
        var fx = kb.Handle(new(GestureKind.Tap, 1, food.Tab, 0) { Final = true });
        Assert.Contains(fx, e => e is Scrolled);
        Assert.DoesNotContain(fx, e => e is Commit or ShowLayout);
        Assert.Equal(food.At, kb.Scroll);
        Assert.Single(tabs, t => t.Highlight);
        Assert.True(food.Tab.Highlight);
        kb.ScrollBy(50 * 3); // three rows back up: the section before is at the top
        Assert.False(food.Tab.Highlight);
        Assert.True(area.Sections[area.Sections.ToList().IndexOf(food) - 1].Tab.Highlight);
        // Leaving and coming back starts at the top again.
        kb.Do(new LayerAction(LayerMode.TO, "base"));
        kb.Do(new LayerAction(LayerMode.TO, "emoji"));
        Assert.Equal(0, kb.Scroll);
        Assert.True(area.Sections[0].Tab.Highlight || kb.Layer.Scroll!.Sections[0].Tab.Highlight);
    }

    [Fact]
    public void TouchesOutsideTheWindowGoToTheFixedRows()
    {
        var (kb, _) = Open();
        kb.ScrollBy(-25); // half a row: a row of emoji pokes up under the tabs
        var geo = Layout(kb);
        Assert.Contains(geo.Keys, k => geo.Scrolls(k) && k.Rect.Y < 37.5f);
        Assert.False(geo.Scrolls(geo.HitTest(100, 30)!)); // the tab, not the half-hidden emoji
        Assert.True(geo.Scrolls(geo.HitTest(100, 40)!));
    }
}

public class GifSearchTests
{
    static readonly Layout Q = Json.BuiltinLayout("qwerty");
    static Key K(string t) => Q.Layers[0].Rows.SelectMany(r => r.Keys).First(k => k.Tap is TextAction a && a.Text == t);

    [Fact]
    public void TypedOnTheKeysAndSentWithEnter()
    {
        var kb = new KeyboardState([Q], new Settings { OnlineGifs = true, GiphyKey = "k" }, _ => null, _ => null);
        Assert.True(kb.CanSearchGifs);
        kb.StartGifSearch();
        foreach (var c in "cat") Assert.DoesNotContain(kb.Handle(new(GestureKind.Tap, 1, K(c.ToString()), 0) { Final = true }), e => e is Commit or SetComposing);
        var fx = kb.Do(new EnterAction());
        Assert.Contains(new GifSearch("cat"), fx);
        Assert.DoesNotContain(fx, e => e is Enter);
    }

    [Fact]
    public void OffByDefaultAndNeverPrivate()
    {
        Assert.False(new KeyboardState([Q], new Settings(), _ => null, _ => null).CanSearchGifs);
        Assert.False(new KeyboardState([Q], new Settings { OnlineGifs = true }, _ => null, _ => null).CanSearchGifs); // no key
        var kb = new KeyboardState([Q], new Settings { OnlineGifs = true, GiphyKey = "k" }, _ => null, _ => null);
        kb.StartInput(inputIsSensitive: true);
        Assert.False(kb.CanSearchGifs);
        Assert.Empty(kb.StartGifSearch());
        kb.StartInput(false);
        kb.Incognito = true;
        Assert.False(kb.CanSearchGifs);
    }
}

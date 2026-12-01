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
        kb.Do(new LayerAction(LayerMode.TO, "emoji-1-0"));
        Tap(kb, kb.Layer.Rows[1].Keys[1]); // 😃 (row 0 is the tabs)
        Assert.True(kb.RecentChanged);
        kb.Do(new LayerAction(LayerMode.TO, "emoji"));
        Assert.Equal("😃", ((TextAction)kb.Layer.Rows[1].Keys[0].Tap).Text);
        Assert.Single(kb.Layer.Rows.Skip(1).SkipLast(1).SelectMany(r => r.Keys));
        Assert.Equal(Emoji.RowsPerPage + 2, kb.Layer.Rows.Count); // still padded to the full size
    }

    [Fact]
    public void NothingIsRememberedInPasswordFields()
    {
        var kb = new KeyboardState([Expanded], new Settings(), _ => null, _ => null);
        kb.StartInput(inputIsSensitive: true);
        kb.Do(new LayerAction(LayerMode.TO, "emoji-1-0"));
        Tap(kb, kb.Layer.Rows[1].Keys[0]);
        Assert.Empty(kb.Settings.RecentEmoji);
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

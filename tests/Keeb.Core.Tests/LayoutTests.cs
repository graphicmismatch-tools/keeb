using Keeb.Core;
using Keeb.Core.Composers;

public class LayoutTests
{
    public static TheoryData<string> Names => [.. Json.BuiltinLayoutNames];

    [Fact]
    public void ShipsTheLayouts()
    {
        var names = Json.BuiltinLayoutNames.ToList();
        Assert.True(names.Count >= 60, $"only {names.Count} layouts");
        foreach (var n in new[] { "qwerty", "qwertz", "azerty", "colemak-dh", "ru", "el", "ar", "he", "hi", "ko", "thumbkey-en",
                     "ja-hiragana-flick", "ja-katakana-flick", "ja-jis-kana", "ja-romaji", "zh-pinyin", "zh-zhuyin", "zh-cangjie",
                     "symbols", "numpad", "t9", "morse", "vi", "tr", "th", "am", "ka", "hy", "bn-inscript", "hi-inscript" })
            Assert.Contains(n, names);
    }

    [Theory, MemberData(nameof(Names))]
    public void RoundTripsAndValidates(string name)
    {
        var layout = Json.BuiltinLayout(name);
        Assert.Equal(name, layout.Name);
        Assert.Null(layout.Base);
        Assert.Null(layout.Theme); // built-ins follow the theme chosen in Settings
        Assert.Empty(layout.Validate());

        var json = Json.Save(layout);
        var again = Json.Save(Json.LoadLayout(json));
        Assert.Equal(json, again);
    }

    [Theory, MemberData(nameof(Names))]
    public void BaseLayerIsUsable(string name)
    {
        var layout = Json.BuiltinLayout(name);
        var taps = layout.Layers[0].Rows.SelectMany(r => r.Keys).SelectMany(k => new[] { k.Tap }.Concat(k.Flick.Values)).ToList();
        Assert.Contains(taps, a => a is BackspaceAction);
        Assert.Contains(taps, a => a is EnterAction);
        Assert.Contains(taps, a => a is SpaceAction);
        Assert.Contains(taps, a => a is NextLayoutAction);
        Assert.True(taps.OfType<TextAction>().Count() + layout.Chords.Count >= 2, "too few text keys"); // chord layouts type through chords
    }

    [Theory, MemberData(nameof(Names))]
    public void ComposerLoads(string name)
    {
        var layout = Json.BuiltinLayout(name);
        var composer = IComposer.Create(layout.Composer, layout.Language);
        Assert.Equal(layout.Composer is null, composer is null);
    }

    [Fact]
    public void ValidateFindsMissingTargetsInNestedActions()
    {
        var layout = Json.LoadLayout("""
            {"name":"bad","layers":[{"id":"base","rows":[{"keys":[
              {"tap":{"type":"text","text":"a"},"longPress":[{"type":"layer","mode":"TG","target":"nope1"}]},
              {"tap":{"type":"text","text":"b"},"flick":{"Return":{"type":"layer","mode":"TO","target":"nope2"}}},
              {"tap":{"type":"macro","actions":[{"type":"layer","mode":"OSL","target":"nope3"}]}},
              {"tap":{"type":"text","text":"c"},"behavior":{"type":"modTap","hold":{"type":"layer","mode":"MO","target":"nope4"}}}
            ]}]}]}
            """);
        var errors = string.Join("\n", layout.Validate());
        foreach (var t in new[] { "nope1", "nope2", "nope3", "nope4" }) Assert.Contains(t, errors);
    }

    [Fact]
    public void RowShorthandExpandsGraphemesAndMixesWithObjects()
    {
        var layout = Json.LoadLayout("""
            {"name":"s","layers":[{"id":"base","rows":[
              "qé❤️",
              {"keys":["ab", {"tap":{"type":"backspace"},"width":1.5}, "कि"]}
            ]}]}
            """);
        var rows = layout.Layers[0].Rows;
        Assert.Equal(["q", "é", "❤️"], rows[0].Keys.Select(k => ((TextAction)k.Tap).Text));
        Assert.True(rows[0].Keys[0].Swipeable);
        Assert.False(rows[0].Keys[2].Swipeable);
        Assert.Equal(4, rows[1].Keys.Count);
        Assert.IsType<BackspaceAction>(rows[1].Keys[2].Tap);
        Assert.Equal("कि", ((TextAction)rows[1].Keys[3].Tap).Text);
    }

    [Fact]
    public void LoneMarkKeysSurviveSaving()
    {
        // "क" then a lone "ि" key would merge into one grapheme if written as one string.
        var layout = new Layout { Name = "m", Layers = [new Layer { Rows = [new Row { Keys = [Key.Plain("क"), Key.Plain("ि"), Key.Plain("ख")] }] }] };
        var back = Json.LoadLayout(Json.Save(layout));
        Assert.Equal(["क", "ि", "ख"], back.Layers[0].Rows[0].Keys.Select(k => ((TextAction)k.Tap).Text));
    }

    [Fact]
    public void BaseInheritanceOverridesRowsAndAccents()
    {
        var es = Json.BuiltinLayout("es");
        var qwerty = Json.BuiltinLayout("qwerty");
        Assert.Equal("es", es.Language);
        Assert.Equal("ñ", ((TextAction)es.Layers[0].Rows[1].Keys[^1].Tap).Text);
        Assert.Equal(qwerty.Layers[0].Rows[0].Keys.Select(k => k.Tap), es.Layers[0].Rows[0].Keys.Select(k => k.Tap)); // null row kept the base row
        Assert.NotNull(es.Find("symbols"));
        var n = es.Layers[0].Rows[1].Keys[^1];
        Assert.Contains(es.LongPressFor(es.Layers[0].Rows[2].Keys.First(k => k.Tap is TextAction { Text: "n" })), a => a is TextAction { Text: "ñ" });
        Assert.Empty(es.LongPressFor(n));
    }

    [Fact]
    public void ActionsRoundTripWithTypeDiscriminator()
    {
        var json = """{"name":"a","layers":[{"id":"base","rows":[{"keys":[{"tap":{"text":"x","type":"text"}}]}]}]}""";
        var layout = Json.LoadLayout(json); // "type" not first: needs AllowOutOfOrderMetadataProperties
        Assert.Equal(new TextAction("x"), layout.Layers[0].Rows[0].Keys[0].Tap);
        Assert.Contains("\"type\": \"layer\"", Json.Save(Json.BuiltinLayout("qwerty")));
    }

    [Fact]
    public void KeySpacingFallsBackKeyThenLayoutThenSettings()
    {
        var layout = Json.LoadLayout("""
            {"name":"s","keyMargin":5,"layers":[{"id":"base","rows":[{"keys":[{"tap":{"type":"text","text":"a"},"margin":1,"padding":2},"b"]}]}]}
            """);
        var (a, b) = (layout.Layers[0].Rows[0].Keys[0], layout.Layers[0].Rows[0].Keys[1]);
        Assert.Equal((1f, 2f), (layout.MarginFor(a, 3), layout.PaddingFor(a, 0)));
        Assert.Equal((5f, 7f), (layout.MarginFor(b, 3), layout.PaddingFor(b, 7)));

        var json = Json.Save(layout);
        Assert.Contains("\"margin\": 1", json); // a key with spacing isn't written as shorthand
        Assert.Contains("\"b\"", json);         // one without still is

        var child = Json.LoadLayout("""{"name":"c","base":"s","keyPadding":4,"layers":[]}""", _ => layout);
        Assert.Equal((5f, 4f), (child.KeyMargin, child.KeyPadding));
    }

    [Fact]
    public void LabelScaleFallsBackPartByPart()
    {
        var layout = Json.LoadLayout("""
            {"name":"s","labelScale":{"flick":0.8},"layers":[{"id":"base","rows":[{"keys":[{"tap":{"type":"text","text":"a"},"labelScale":{"label":1.5}},"b"]}]}]}
            """);
        var (a, b) = (layout.Layers[0].Rows[0].Keys[0], layout.Layers[0].Rows[0].Keys[1]);
        var app = new LabelScale { Label = 1.2f, Hint = 2 };
        Assert.Equal(1.5f, layout.ScaleFor(a, app, s => s.Label));   // key
        Assert.Equal(0.8f, layout.ScaleFor(a, app, s => s.Flick));   // layout
        Assert.Equal(2f, layout.ScaleFor(a, app, s => s.Hint));      // app
        Assert.Equal(1f, layout.ScaleFor(a, app, s => s.Preview));   // default
        Assert.Equal(1.2f, layout.ScaleFor(b, app, s => s.Label));
        Assert.Equal(1f, layout.ScaleFor(b, null, s => s.Label));
        Assert.Contains("\"labelScale\"", Json.Save(layout));
        Assert.Contains("\"b\"", Json.Save(layout)); // b is still shorthand
    }
}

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
        Assert.True(taps.OfType<TextAction>().Count() >= 2, "too few text keys");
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
}

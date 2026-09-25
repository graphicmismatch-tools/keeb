using Keeb.Core;

public class ThemeTests
{
    public static TheoryData<string> Names => [.. Themes.Presets.Keys];

    [Theory, MemberData(nameof(Names))]
    public void PresetsAreReadable(string name)
    {
        var t = Themes.Presets[name];
        // Labels on letter keys and modifier keys, and on popups: WCAG AAA.
        Assert.True(Themes.Contrast(t.Text, t.Key) >= 7, $"text/key {Themes.Contrast(t.Text, t.Key):0.0}");
        Assert.True(Themes.Contrast(t.Text, t.ModKey) >= 7, $"text/mod {Themes.Contrast(t.Text, t.ModKey):0.0}");
        Assert.True(Themes.Contrast(t.Text, t.Popup) >= 7, $"text/popup {Themes.Contrast(t.Text, t.Popup):0.0}");
        Assert.True(Themes.Contrast(t.Text, t.KeyPressed) >= 4.5, $"text/pressed {Themes.Contrast(t.Text, t.KeyPressed):0.0}");
        // Small hint glyphs, the highlighted suggestion, and the selected popup cell: WCAG AA.
        Assert.True(Themes.Contrast(t.HintText, t.Key) >= 4.5, $"hint/key {Themes.Contrast(t.HintText, t.Key):0.0}");
        Assert.True(Themes.Contrast(t.Accent, t.Background) >= 4.5, $"accent/bg {Themes.Contrast(t.Accent, t.Background):0.0}");
        Assert.True(Themes.Contrast(t.OnAccent, t.Accent) >= 4.5, $"onAccent/accent {Themes.Contrast(t.OnAccent, t.Accent):0.0}");
        // The settings app draws Text and HintText on Background, and accent text on cards (Key).
        Assert.True(Themes.Contrast(t.Accent, t.Key) >= 4.5, $"accent/key {Themes.Contrast(t.Accent, t.Key):0.0}");
        Assert.True(Themes.Contrast(t.Text, t.Background) >= 7, $"text/bg {Themes.Contrast(t.Text, t.Background):0.0}");
        Assert.True(Themes.Contrast(t.HintText, t.Background) >= 4.5, $"hint/bg {Themes.Contrast(t.HintText, t.Background):0.0}");
    }

    [Fact]
    public void ContrastMatchesWcag()
    {
        Assert.Equal(21, Themes.Contrast("#FF000000", "#FFFFFFFF"), 1);
        Assert.Equal(1, Themes.Contrast("#123456", "#FF123456"), 3);
    }

    [Fact]
    public void ResolutionOrder()
    {
        var layout = Json.BuiltinLayout("qwerty");
        var s = new Settings();
        Assert.Equal(Themes.Light.Background, Themes.Resolve(layout, s, systemDark: false).Background);
        Assert.Equal(Themes.Dark.Background, Themes.Resolve(layout, s, systemDark: true).Background);
        s.ThemeName = "nord";
        Assert.Equal(Themes.Presets["nord"].Key, Themes.Resolve(layout, s, true).Key);
        s.ThemeName = Themes.Custom;
        s.CustomTheme = new Theme { Key = "#FF102030" };
        Assert.Equal("#FF102030", Themes.Resolve(layout, s, true).Key);
        layout.Theme = new Theme { Key = "#FFABCDEF" }; // a layout's own colors win
        Assert.Equal("#FFABCDEF", Themes.Resolve(layout, s, true).Key);
        // Settings with a custom theme survive JSON.
        Assert.Equal("#FF102030", Json.LoadSettings(Json.Save(s)).CustomTheme!.Key);
    }
}

using System.Globalization;

namespace Keeb.Core;

/// <summary>
/// Built-in color themes and the rule for which one applies. One theme colors both the keyboard and the settings app.
/// Every preset meets WCAG contrast: text on keys ≥ 7:1, hints and accent ≥ 4.5:1 (see ThemeTests).
/// </summary>
public static class Themes
{
    public const string Auto = "auto", Custom = "custom";

    public static Theme Dark => new();

    public static Theme Light => new()
    {
        Background = "#FFE9EBEF", Key = "#FFFFFFFF", ModKey = "#FFD5D9E0", KeyPressed = "#FFBFC5CF",
        Text = "#FF15171A", HintText = "#FF4A505A", Accent = "#FF1A56DB", OnAccent = "#FFFFFFFF", Popup = "#FFFFFFFF",
    };

    public static readonly IReadOnlyDictionary<string, Theme> Presets = new Dictionary<string, Theme>
    {
        ["dark"] = Dark,
        ["light"] = Light,
        ["amoled"] = new()
        {
            Background = "#FF000000", Key = "#FF161616", ModKey = "#FF0C0C0C", KeyPressed = "#FF333333",
            Text = "#FFFFFFFF", HintText = "#FFB3B3B3", Accent = "#FF7FDBCA", OnAccent = "#FF002420", Popup = "#FF262626",
        },
        ["high-contrast"] = new()
        {
            Background = "#FF000000", Key = "#FF1A1A1A", ModKey = "#FF000000", KeyPressed = "#FF4D4D00",
            Text = "#FFFFFFFF", HintText = "#FFFFFF00", Accent = "#FFFFFF00", OnAccent = "#FF000000", Popup = "#FF1A1A1A",
        },
        // Low vision in daylight: black on white, with heavy blue for the accent.
        ["high-contrast-light"] = new()
        {
            Background = "#FFFFFFFF", Key = "#FFFFFFFF", ModKey = "#FFE6E6E6", KeyPressed = "#FFB3D1FF",
            Text = "#FF000000", HintText = "#FF000000", Accent = "#FF0033CC", OnAccent = "#FFFFFFFF", Popup = "#FFE6E6E6",
        },
        ["nord"] = new()
        {
            Background = "#FF2E3440", Key = "#FF3B4252", ModKey = "#FF434C5E", KeyPressed = "#FF4C566A",
            Text = "#FFECEFF4", HintText = "#FFD8DEE9", Accent = "#FF88C0D0", OnAccent = "#FF2E3440", Popup = "#FF434C5E",
        },
        ["solarized-light"] = new()
        {
            Background = "#FFEEE8D5", Key = "#FFFDF6E3", ModKey = "#FFE4DCC4", KeyPressed = "#FFD3CBB2",
            Text = "#FF073642", HintText = "#FF4F6269", Accent = "#FF1B6AA5", OnAccent = "#FFFFFFFF", Popup = "#FFFDF6E3",
        },
        ["gruvbox"] = new()
        {
            Background = "#FF1D2021", Key = "#FF32302F", ModKey = "#FF282828", KeyPressed = "#FF504945",
            Text = "#FFFBF1C7", HintText = "#FFD5C4A1", Accent = "#FFFABD2F", OnAccent = "#FF1D2021", Popup = "#FF3C3836",
        },
        ["catppuccin"] = new()
        {
            Background = "#FF11111B", Key = "#FF1E1E2E", ModKey = "#FF181825", KeyPressed = "#FF45475A",
            Text = "#FFCDD6F4", HintText = "#FFBAC2DE", Accent = "#FFCBA6F7", OnAccent = "#FF11111B", Popup = "#FF313244",
        },
    };

    /// <summary>The theme from Settings alone (the settings app uses this).</summary>
    public static Theme From(Settings s, bool systemDark) => s.ThemeName switch
    {
        Auto => systemDark ? Dark : Light,
        Custom => s.CustomTheme?.Clone() ?? Dark,
        var name => Presets.TryGetValue(name, out var t) ? t : Dark,
    };

    /// <summary>A layout that brings its own colors keeps them; everything else follows Settings.</summary>
    public static Theme Resolve(Layout layout, Settings s, bool systemDark) => layout.Theme ?? From(s, systemDark);

    /// <summary>WCAG 2 contrast ratio of two "#AARRGGBB"/"#RRGGBB" colors (alpha ignored), 1 to 21.</summary>
    public static double Contrast(string a, string b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    static double Luminance(string hex)
    {
        var h = hex.TrimStart('#');
        if (h.Length == 8) h = h[2..];
        double C(int i)
        {
            double c = int.Parse(h.Substring(i, 2), NumberStyles.HexNumber) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * C(0) + 0.7152 * C(2) + 0.0722 * C(4);
    }
}

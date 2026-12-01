using Keeb.Core;
using Keeb.Render;
using Theme = Keeb.Core.Theme;

namespace Keeb.App;

/// <summary>Pick a theme (it colors both the keyboard and this app) or build a custom one, with a live keyboard preview.</summary>
public sealed class ThemePage : ContentPage
{
    readonly Settings settings = MainPage.Store.LoadSettings();
    readonly KeyboardDrawable drawable = new() { KeyPreview = false };
    readonly GraphicsView preview;
    readonly FlexLayout tiles = new() { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, JustifyContent = Microsoft.Maui.Layouts.FlexJustify.Start };
    readonly VerticalStackLayout custom = [];

    static readonly string[] Order = [Themes.Auto, .. Themes.Presets.Keys, Themes.Custom];

    public static string DisplayName(string name) => name switch
    {
        Themes.Auto => "Follow system (light / dark)",
        Themes.Custom => "Custom",
        _ => string.Join(' ', name.Split('-').Select(w => char.ToUpperInvariant(w[0]) + w[1..])),
    };

    public ThemePage()
    {
        Title = "Theme";
        drawable.Geometry = null;
        preview = new GraphicsView { Drawable = drawable, HeightRequest = 210 };
        preview.SizeChanged += (_, _) => Redraw();
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new(16, 8, 16, 32), Spacing = 8,
                Children =
                {
                    new Border { StyleClass = ["card"], Padding = 0, Content = preview },
                    UI.Muted("Colors the keyboard and this app. Layouts with their own colors keep them."),
                    UI.Header("Themes"), tiles,
                    custom,
                },
            },
        };
        Rebuild();
    }

    Theme Current => Themes.From(settings, Look.SystemDark);

    void Select(string name)
    {
        if (name == Themes.Custom && settings.CustomTheme is null) settings.CustomTheme = Current.Clone(); // start from what's shown
        settings.ThemeName = name;
        Save();
        Rebuild();
    }

    void Save()
    {
        MainPage.Store.Save(settings);
        Look.Apply(settings);
        Redraw();
    }

    void Rebuild()
    {
        tiles.Clear();
        foreach (var name in Order) tiles.Add(Tile(name));
        custom.Clear();
        if (settings.ThemeName == Themes.Custom)
        {
            custom.Add(UI.Header("Custom colors"));
            custom.Add(Editor(settings.CustomTheme!, Save));
        }
        Redraw();
    }

    void Redraw()
    {
        if (preview.Width <= 0) return;
        drawable.Geometry = new Geometry(Json.BuiltinLayout("qwerty"), "base", (float)preview.Width, (float)preview.Height);
        drawable.Theme = Current;
        (drawable.Margin, drawable.Padding, drawable.LabelScale) = (settings.KeyMargin, settings.KeyPadding, settings.LabelScale);
        preview.Invalidate();
    }

    /// <summary>A small swatch of the theme drawn in its own colors, outlined when selected.</summary>
    View Tile(string name)
    {
        var t = name == Themes.Custom ? settings.CustomTheme ?? Current : Themes.From(new Settings { ThemeName = name }, Look.SystemDark);
        bool selected = settings.ThemeName == name;
        var keys = new HorizontalStackLayout { Spacing = 4, Children = { Key(t.Key), Key(t.Key), Key(t.ModKey), Dot(t.Accent) } };
        var tile = new Border
        {
            BackgroundColor = UI.Hex(t.Background),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
            StrokeThickness = selected ? 3 : 1,
            Padding = 10, Margin = new(0, 0, 8, 8), WidthRequest = 104,
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    keys,
                    new Label { Text = name == Themes.Auto ? "Auto" : DisplayName(name), TextColor = UI.Hex(t.Text), FontSize = 13, LineBreakMode = LineBreakMode.TailTruncation },
                },
            },
        };
        if (selected) tile.SetDynamicResource(Border.StrokeProperty, "AccentText");
        else tile.Stroke = UI.Hex(t.ModKey);
        SemanticProperties.SetDescription(tile, DisplayName(name) + (selected ? ", selected" : ""));
        UI.Tap(tile, () => Select(name));
        return tile;

        static BoxView Key(string c) => new() { Color = UI.Hex(c), WidthRequest = 16, HeightRequest = 20, CornerRadius = 4 };
        static BoxView Dot(string c) => new() { Color = UI.Hex(c), WidthRequest = 12, HeightRequest = 12, CornerRadius = 6, VerticalOptions = LayoutOptions.Center };
    }

    /// <summary>
    /// Hex fields with swatches for every color, plus the contrast checks the presets are held to (ThemeTests).
    /// Shared with the layout editor's per-layout theme.
    /// </summary>
    public static View Editor(Theme theme, Action changed)
    {
        var stack = new VerticalStackLayout { Spacing = 2 };
        var checks = new VerticalStackLayout { Spacing = 2, Margin = new(0, 8, 0, 0) };
        void Check()
        {
            checks.Clear();
            foreach (var (label, fg, bg, min) in new (string, string, string, double)[]
            {
                ("Key labels", theme.Text, theme.Key, 7), ("Modifier labels", theme.Text, theme.ModKey, 7),
                ("Hints", theme.HintText, theme.Key, 4.5), ("Suggestion highlight", theme.Accent, theme.Background, 4.5),
                ("Selected popup", theme.OnAccent, theme.Accent, 4.5),
            })
            {
                double ratio;
                try { ratio = Themes.Contrast(fg, bg); } catch { continue; }
                bool ok = ratio >= min;
                checks.Add(UI.IconLine(ok ? "check_circle" : "warning", $"{label}: {ratio:0.0}:1 (aim for {min}:1)", ok ? "MutedText" : "Accent"));
            }
        }
        foreach (var prop in typeof(Theme).GetProperties().Where(p => p.PropertyType == typeof(string)))
        {
            var value = (string)prop.GetValue(theme)!;
            // Outlined, so a swatch the same color as the card (Key) still shows.
            var swatch = new Border { WidthRequest = 36, HeightRequest = 36, BackgroundColor = UI.Hex(value), StrokeThickness = 1.5,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 } };
            swatch.SetDynamicResource(Border.StrokeProperty, "MutedText");
            var entry = new Entry { Text = value, WidthRequest = 130, FontFamily = "monospace" };
            void Commit()
            {
                var text = (entry.Text ?? "").Trim();
                if (!text.StartsWith('#')) text = "#" + text;
                try { _ = Color.FromArgb(text); } catch { entry.Text = (string)prop.GetValue(theme)!; return; }
                prop.SetValue(theme, text);
                swatch.BackgroundColor = UI.Hex(text);
                Check();
                changed();
            }
            entry.Completed += (_, _) => Commit();
            entry.Unfocused += (_, _) => Commit();
            var row = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 12, MinimumHeightRequest = 52 };
            row.Add(swatch, 0);
            row.Add(new Label { Text = Split(prop.Name), VerticalOptions = LayoutOptions.Center }, 1);
            row.Add(entry, 2);
            stack.Add(row);
        }
        Check();
        stack.Add(checks);
        return UI.Card(stack);
    }

    static string Split(string pascal) => string.Concat(pascal.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));
}

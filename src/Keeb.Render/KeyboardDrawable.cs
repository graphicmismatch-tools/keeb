using Keeb.Core;
using Microsoft.Maui.Graphics;
using Font = Microsoft.Maui.Graphics.Font;
using CPoint = Keeb.Core.Point;
using Rect = Keeb.Core.Rect;

namespace Keeb.Render;

/// <summary>
/// Draws one layer of a layout onto any Maui.Graphics canvas: the IME on Android, the editor preview,
/// and (later) the iOS keyboard extension. Coordinates are the Geometry's; the host scales for density.
/// </summary>
public sealed class KeyboardDrawable : IDrawable
{
    public Geometry? Geometry { get; set; }
    /// <summary>Label for a key's tap (shift-aware when backed by KeyboardState.LabelFor).</summary>
    public Func<Key, string> KeyLabel { get; set; }
    public Func<KeyAction, string> ActionLabel { get; set; } = DefaultLabel;
    /// <summary>Icon name (see Icons) for an action, or null to draw its label. Keys with an explicit Label keep it.</summary>
    public Func<KeyAction, string?> Icon { get; set; } = a => Icons.For(a);
    /// <summary>Colors to draw with; null falls back to the layout's own theme, then the default dark one.</summary>
    public Theme? Theme { get; set; }
    /// <summary>Live touches, for pressed keys, popups and the swipe trail. Null in the editor.</summary>
    public IReadOnlyDictionary<int, Gestures.Pointer>? Pointers { get; set; }
    public bool ShowFlickHints { get; set; } = true;
    public bool ShowLongPressHints { get; set; } = true;
    public bool KeyPreview { get; set; } = true;
    /// <summary>Editor mode: the selected key gets an accent outline.</summary>
    public Key? Selected { get; set; }
    /// <summary>Editor drag ghost: a key being dragged and where the finger is.</summary>
    public (Key Key, CPoint At)? Dragging { get; set; }
    public float Gap { get; set; } = 3;
    public float Radius { get; set; } = 6;

    public KeyboardDrawable() =>
        KeyLabel = k => k.Label ?? (k.Tap is SpaceAction ? Geometry?.Layout.Name ?? "" : DefaultLabel(k.Tap)); // like the IME: space shows the layout

    public void Draw(ICanvas canvas, RectF dirty)
    {
        if (Geometry is not { } geo) return;
        var theme = Theme ?? geo.Layout.Theme ?? new Theme();
        canvas.FillColor = C(theme.Background);
        canvas.FillRectangle(0, 0, geo.Width, geo.Height);
        if (geo.Layout.Font is { } font) canvas.Font = new Font(font);

        var pressed = Pointers?.Values.Where(p => !p.Swiping).Select(p => p.Box.Key).ToHashSet() ?? [];
        foreach (var kb in geo.Keys)
            DrawKey(canvas, theme, kb.Key, kb.Rect, pressed.Contains(kb.Key));

        if (Dragging is { } drag)
        {
            var src = geo.Keys.FirstOrDefault(k => k.Key == drag.Key)?.Rect ?? new Rect(0, 0, geo.Unit, geo.Height / 5);
            canvas.Alpha = 0.7f;
            DrawKey(canvas, theme, drag.Key, src with { X = drag.At.X - src.W / 2, Y = drag.At.Y - src.H / 2 }, true);
            canvas.Alpha = 1;
        }

        if (Pointers is null) return;
        foreach (var p in Pointers.Values)
        {
            if (p.Swiping) DrawTrail(canvas, theme, p.Path);
            else if (p.PopupOpen) DrawPopup(canvas, theme, geo, p);
            else if (KeyPreview && p.Box.Key.Tap is TextAction) DrawPreview(canvas, theme, p.Box);
        }
    }

    void DrawKey(ICanvas canvas, Theme theme, Key key, Rect r, bool pressed)
    {
        float g = Gap;
        var rect = new RectF(r.X + g, r.Y + g, r.W - 2 * g, r.H - 2 * g);
        bool mod = key.Tap is not (TextAction or SpaceAction);
        canvas.FillColor = C(pressed ? theme.KeyPressed : mod ? theme.ModKey : theme.Key);
        canvas.FillRoundedRectangle(rect, Radius);
        if (key == Selected)
        {
            canvas.StrokeColor = C(theme.Accent);
            canvas.StrokeSize = 2;
            canvas.DrawRoundedRectangle(rect, Radius);
        }

        float size = MathF.Min(rect.Height * 0.42f, rect.Width * 0.5f); // hints scale with the key, not the label
        if (key.Label is null && Icon(key.Tap) is { } icon)
        {
            canvas.FillColor = C(theme.Text);
            Icons.Draw(canvas, icon, rect, MathF.Min(rect.Height * 0.5f, rect.Width * 0.6f));
        }
        else
        {
            var label = KeyLabel(key);
            // The space bar's label (the layout name) is a quiet hint, not a key legend.
            bool quiet = key.Tap is SpaceAction && key.Label is null;
            canvas.FontColor = C(quiet ? theme.HintText : theme.Text);
            canvas.FontSize = FitSize(label, rect.Width, rect.Height * (quiet ? 0.3f : 0.42f));
            canvas.DrawString(label, rect, HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        canvas.FontColor = C(theme.HintText);
        canvas.FontSize = size * 0.45f;
        if (ShowFlickHints && key.Flick.Count > 0)
        {
            // Labels sit toward the direction they're flicked.
            foreach (var (dir, action) in key.Flick)
            {
                if (dir == FlickDir.Return) continue;
                var (dx, dy) = Offset(dir);
                var cell = new RectF(rect.X + rect.Width * (0.35f + dx * 0.33f) , rect.Y + rect.Height * (0.35f + dy * 0.33f), rect.Width * 0.3f, rect.Height * 0.3f);
                canvas.DrawString(ActionLabel(action), cell, HorizontalAlignment.Center, VerticalAlignment.Center);
            }
        }
        else if (ShowLongPressHints && Geometry!.Layout.LongPressFor(key) is [var first, ..])
        {
            var corner = new RectF(rect.Right - rect.Width * 0.4f, rect.Y + 1, rect.Width * 0.38f, rect.Height * 0.35f);
            if (Icon(first) is { } hintIcon)
            {
                canvas.FillColor = C(theme.HintText);
                float s = MathF.Min(corner.Height, corner.Width) * 0.8f;
                Icons.Draw(canvas, hintIcon, new RectF(corner.Right - s - 2, corner.Y + 2, s, s), s);
            }
            else
            {
                var hint = ActionLabel(first);
                canvas.FontSize = FitSize(hint, corner.Width, size * 0.45f);
                canvas.DrawString(hint, corner, HorizontalAlignment.Right, VerticalAlignment.Top);
            }
        }
    }

    /// <summary>Largest font size up to max that fits the label on one line (≈0.6 em per character).</summary>
    static float FitSize(string label, float width, float max)
    {
        int n = Math.Max(1, System.Globalization.StringInfo.ParseCombiningCharacters(label).Length);
        return MathF.Min(max, width * 0.85f / (n * 0.6f));
    }

    static (float dx, float dy) Offset(FlickDir d) => d switch
    {
        FlickDir.N => (0, -1), FlickDir.NE => (1, -1), FlickDir.E => (1, 0), FlickDir.SE => (1, 1),
        FlickDir.S => (0, 1), FlickDir.SW => (-1, 1), FlickDir.W => (-1, 0), _ => (-1, -1),
    };

    void DrawPopup(ICanvas canvas, Theme theme, Geometry geo, Gestures.Pointer p)
    {
        var items = geo.Layout.LongPressFor(p.Box.Key);
        for (int i = 0; i < items.Count; i++)
        {
            var c = geo.PopupCell(p.Box, items.Count, i);
            var cell = new RectF(c.X, c.Y, c.W, c.H);
            bool chosen = i == p.Choice;
            canvas.FillColor = C(chosen ? theme.Accent : theme.Popup);
            canvas.FillRoundedRectangle(cell, Radius);
            canvas.FontColor = C(chosen ? theme.OnAccent : theme.Text);
            var text = ActionLabel(items[i]);
            canvas.FontSize = FitSize(text, c.W, c.H * 0.45f);
            canvas.DrawString(text, cell, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }

    void DrawPreview(ICanvas canvas, Theme theme, KeyBox box)
    {
        var r = box.Rect;
        if (r.Y < r.H * 0.5f) return; // top row: no room above inside the keyboard view
        var cell = new RectF(r.X, r.Y - r.H * 1.1f, r.W, r.H);
        canvas.FillColor = C(theme.Popup);
        canvas.FillRoundedRectangle(cell, Radius);
        canvas.FontColor = C(theme.Text);
        var label = KeyLabel(box.Key);
        canvas.FontSize = FitSize(label, r.W, r.H * 0.5f);
        canvas.DrawString(label, cell, HorizontalAlignment.Center, VerticalAlignment.Center);
    }

    static void DrawTrail(ICanvas canvas, Theme theme, IReadOnlyList<CPoint> path)
    {
        if (path.Count < 2) return;
        var pp = new PathF(path[0].X, path[0].Y);
        for (int i = 1; i < path.Count; i++) pp.LineTo(path[i].X, path[i].Y);
        canvas.StrokeColor = C(theme.Accent);
        canvas.StrokeSize = 6;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeLineJoin = LineJoin.Round;
        canvas.DrawPath(pp);
    }

    static readonly Dictionary<string, Color> colors = [];
    static Color C(string hex) => colors.TryGetValue(hex, out var c) ? c : colors[hex] = Color.FromArgb(hex);

    public static string DefaultLabel(KeyAction a) => a switch
    {
        TextAction t => t.Text,
        ShiftAction => "⇧", CapsLockAction => "⇪", BackspaceAction => "⌫", EnterAction => "⏎",
        SpaceAction => "␣", NextLayoutAction => "🌐", LayerAction l => l.Target,
        KeyCodeAction k => k.Code.ToString(), ModifierAction m => m.Modifier.ToString(),
        ConvertAction => "変換", KanaCycleAction => "゛゜", _ => "",
    };
}

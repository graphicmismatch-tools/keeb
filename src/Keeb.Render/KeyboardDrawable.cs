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
    /// <summary>An icon drawn before the space bar's label, or null: incognito's mask.</summary>
    public Func<string?>? SpaceIcon { get; set; }
    IFont labelFont = Microsoft.Maui.Graphics.Font.Default;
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
    /// <summary>Draw the preview over the pressed key itself instead of above it.</summary>
    public bool PreviewOnKey { get; set; }
    /// <summary>Editor mode: the selected key gets an accent outline.</summary>
    public Key? Selected { get; set; }
    /// <summary>Editor drag ghost: a key being dragged and where the finger is.</summary>
    public (Key Key, CPoint At)? Dragging { get; set; }
    /// <summary>App-wide key margin and padding (Settings); the layout's and each key's own values win.</summary>
    public float Margin { get; set; } = 3;
    public float Padding { get; set; }
    /// <summary>Switch-access scanning: the row or key to outline, or null.</summary>
    public Scanner? Scan { get; set; }
    /// <summary>Touch overlay (Settings.ShowTouches): Gestures to read the last touch from; null draws none.</summary>
    public Gestures? Touches { get; set; }
    /// <summary>App-wide label sizes (Settings); the layout's and each key's own win.</summary>
    public LabelScale? LabelScale { get; set; }

    float Scale(Key key, Func<LabelScale, float?> part) => Geometry!.Layout.ScaleFor(key, LabelScale, part);
    public float Radius { get; set; } = 6;

    public KeyboardDrawable() =>
        KeyLabel = k => k.Label ?? (k.Tap is SpaceAction ? Geometry?.Layout.Name ?? "" : DefaultLabel(k.Tap)); // like the IME: space shows the layout

    public void Draw(ICanvas canvas, RectF dirty)
    {
        if (Geometry is not { } geo) return;
        var theme = Theme ?? geo.Layout.Theme ?? new Theme();
        canvas.FillColor = C(theme.Background);
        canvas.FillRectangle(0, 0, geo.Width, geo.Height);
        labelFont = geo.Layout.Font is { } font ? new Font(font) : Microsoft.Maui.Graphics.Font.Default;
        if (geo.Layout.Font is not null) canvas.Font = labelFont;

        var pressed = Pointers?.Values.Where(p => !p.Swiping && !p.Scrolling).Select(p => p.Box.Key).ToHashSet() ?? [];
        foreach (var kb in geo.Keys)
            if (!geo.Scrolls(kb)) DrawKey(canvas, theme, kb.Key, kb.Rect, pressed.Contains(kb.Key));
        if (geo.ScrollWindow is { } win)
        {
            // The scrolling rows, clipped to their window, and a thin bar showing where in them the window is.
            canvas.SaveState();
            canvas.ClipRectangle(win.X, win.Y, win.W, win.H);
            foreach (var kb in geo.Keys)
                if (geo.Scrolls(kb)) DrawKey(canvas, theme, kb.Key, kb.Rect, pressed.Contains(kb.Key));
            canvas.RestoreState();
            if (geo.ScrollMax > 0 && geo.Layer.Scroll is { } area)
            {
                float total = area.Visible + geo.ScrollMax, barH = MathF.Max(win.H * area.Visible / total, 12);
                float barY = win.Y + (win.H - barH) * (geo.Scroll / geo.ScrollMax);
                canvas.FillColor = C(theme.HintText).WithAlpha(0.35f);
                canvas.FillRoundedRectangle(win.X + win.W - 4, barY, 3, barH, 1.5f);
            }
        }

        if (Dragging is { } drag)
        {
            var src = geo.Keys.FirstOrDefault(k => k.Key == drag.Key)?.Rect ?? new Rect(0, 0, geo.Unit, geo.Height / 5);
            canvas.Alpha = 0.7f;
            DrawKey(canvas, theme, drag.Key, src with { X = drag.At.X - src.W / 2, Y = drag.At.Y - src.H / 2 }, true);
            canvas.Alpha = 1;
        }

        if (Scan?.Highlight is { } h)
        {
            canvas.StrokeColor = C(theme.Accent);
            canvas.StrokeSize = 4;
            canvas.DrawRoundedRectangle(new RectF(h.X + 2, h.Y + 2, h.W - 4, h.H - 4), Radius);
        }

        if (Pointers is null) return;
        foreach (var p in Pointers.Values)
        {
            if (p.Scrolling) continue;
            if (p.Swiping) DrawTrail(canvas, theme, p.Path);
            else if (p.PopupOpen) DrawPopup(canvas, theme, geo, p);
            else if (KeyPreview) DrawPreview(canvas, theme, p);
        }
        if (Touches is { } t)
        {
            foreach (var p in Pointers.Values) if (!p.Swiping) DrawTouch(canvas, theme, geo, t, p, p.Flick is { } f ? $"{f.Kind} {f.Dir}" : "tap");
            if (Pointers.Count == 0 && t.Last is var (lp, g)) DrawTouch(canvas, theme, geo, t, lp, g.Kind is GestureKind.Flick or GestureKind.ReturnFlick or GestureKind.LongFlick ? $"{g.Kind} {g.Dir}" : g.Kind.ToString());
        }
    }

    /// <summary>
    /// The touch overlay: the finger's path, a ring at the flick distance (and the long-flick one on keys that have long
    /// flicks), the edges of the flick zones with their names, and what the touch counts as.
    /// </summary>
    void DrawTouch(ICanvas canvas, Theme theme, Geometry geo, Gestures g, Gestures.Pointer p, string what)
    {
        var key = p.Box.Key;
        var s = p.Start;
        canvas.StrokeColor = C(theme.Accent);
        canvas.StrokeSize = 2;
        if (p.Path.Count > 1)
        {
            var path = new PathF(p.Path[0].X, p.Path[0].Y);
            for (int i = 1; i < p.Path.Count; i++) path.LineTo(p.Path[i].X, p.Path[i].Y);
            canvas.DrawPath(path);
        }
        canvas.FillColor = C(theme.Accent);
        canvas.FillCircle(s.X, s.Y, 4);
        if (key.HasFlicks)
        {
            float d = g.FlickDistance;
            canvas.DrawCircle(s.X, s.Y, d);
            if (key.LongFlick.Count > 0) canvas.DrawCircle(s.X, s.Y, g.LongFlickDistance);
            var zones = key.FlickZones ?? geo.Layout.FlickZones;
            var edges = zones is { Count: > 0 }
                ? zones.SelectMany(z => new[] { z.Value.From, z.Value.To }).Distinct()
                : Enumerable.Range(0, 8).Select(i => 22.5f + 45 * i);
            foreach (var deg in edges)
            {
                float rad = deg * MathF.PI / 180;
                canvas.DrawLine(s.X + MathF.Cos(rad) * d * 0.4f, s.Y - MathF.Sin(rad) * d * 0.4f, s.X + MathF.Cos(rad) * d * 1.6f, s.Y - MathF.Sin(rad) * d * 1.6f);
            }
            canvas.FontColor = C(theme.HintText);
            canvas.FontSize = MathF.Max(9, d * 0.3f);
            foreach (var dir in Enum.GetValues<FlickDir>().Where(x => x != FlickDir.Return))
            {
                float? mid = zones is { Count: > 0 } ? (zones.TryGetValue(dir, out var z) ? z.From + FlickZone.Norm(z.To - z.From) / 2 : null)
                    : dir switch { FlickDir.E => 0, FlickDir.NE => 45, FlickDir.N => 90, FlickDir.NW => 135, FlickDir.W => 180, FlickDir.SW => 225, FlickDir.S => 270, _ => 315 };
                if (mid is not { } m) continue;
                float rad = m * MathF.PI / 180;
                canvas.DrawString(dir.ToString(), s.X + MathF.Cos(rad) * d * 1.25f - 20, s.Y - MathF.Sin(rad) * d * 1.25f - 10, 40, 20, HorizontalAlignment.Center, VerticalAlignment.Center);
            }
        }
        canvas.FontColor = C(theme.Accent);
        canvas.FontSize = 12;
        float y = MathF.Max(0, p.Box.Rect.Y - 18);
        canvas.DrawString(what, p.Box.Rect.X - 40, y, p.Box.Rect.W + 80, 16, HorizontalAlignment.Center, VerticalAlignment.Center);
    }

    void DrawKey(ICanvas canvas, Theme theme, Key key, Rect r, bool pressed)
    {
        var layout = Geometry!.Layout;
        var rect = Inset(new RectF(r.X, r.Y, r.W, r.H), layout.MarginFor(key, Margin));
        bool mod = key.Tap is not (TextAction or SpaceAction);
        canvas.FillColor = C(pressed ? theme.KeyPressed : mod ? theme.ModKey : theme.Key);
        if (!key.Flat || pressed) canvas.FillRoundedRectangle(rect, Radius); // flat keys (emoji grid, tabs) show only when pressed
        if (key.Highlight) // the open tab: an accent bar along the bottom, like Gboard's emoji categories
        {
            canvas.FillColor = C(theme.Accent);
            float w = MathF.Min(rect.Width * 0.6f, 24), h = 3;
            canvas.FillRoundedRectangle(rect.Center.X - w / 2, rect.Bottom - h - 2, w, h, h / 2);
        }
        if (key == Selected)
        {
            canvas.StrokeColor = C(theme.Accent);
            canvas.StrokeSize = 2;
            canvas.DrawRoundedRectangle(rect, Radius);
            // The editor's resize handle: drag the right edge to change the width.
            canvas.FillColor = C(theme.Accent);
            canvas.FillRoundedRectangle(rect.Right - 3, rect.Center.Y - rect.Height * 0.2f, 6, rect.Height * 0.4f, 3);
        }
        rect = Inset(rect, layout.PaddingFor(key, Padding)); // label, icon and hints sit inside the padding

        // Text is sized for a key no taller than a normal letter key: taller keys (on a page with fewer rows) keep the
        // same space around their label instead of a bigger one. A row made taller on purpose (height > 1) counts in full.
        var row = Geometry!.Layer.Rows.FirstOrDefault(x => x.Keys.Contains(key));
        float textH = rect.Height - MathF.Max(0, r.H - Geometry.LabelKeyHeight * MathF.Max(1, row?.Height ?? 1));
        float size = MathF.Min(textH * 0.42f, rect.Width * 0.5f); // hints scale with the key, not the label
        if ((key.IconName ?? (key.Label is null ? Icon(key.Tap) : null)) is { } icon)
        {
            // Tab and bar icons are quiet, in the hint color, and accent-colored when they're the open one.
            canvas.FillColor = C(key.Highlight ? theme.Accent : key.IconName is not null ? theme.HintText : theme.Text);
            Icons.Draw(canvas, icon, rect, MathF.Min(textH * 0.5f, rect.Width * 0.6f) * Scale(key, s => s.Label));
        }
        else
        {
            var label = KeyLabel(key);
            // The space bar's label (the layout name) is a quiet hint, not a key legend.
            bool quiet = key.Tap is SpaceAction && key.Label is null;
            canvas.FontColor = C(key.Highlight ? theme.Accent : quiet || key.Flat && key.Tap is LayerAction ? theme.HintText : theme.Text);
            float fontSize = FitSize(label, rect.Width, textH * (quiet ? 0.3f : 0.42f)) * Scale(key, s => s.Label);
            canvas.FontSize = fontSize;
            if (key.Tap is SpaceAction && SpaceIcon?.Invoke() is { } mark)
            {
                // An icon before the layout name (incognito's mask), the pair centred.
                float iconSize = fontSize * 1.25f, gap = fontSize * 0.35f;
                float textW = canvas.GetStringSize(label, labelFont, fontSize).Width;
                float x = rect.Center.X - (iconSize + gap + textW) / 2;
                canvas.FillColor = C(theme.HintText);
                Icons.Draw(canvas, mark, new RectF(x, rect.Center.Y - iconSize / 2, iconSize, iconSize), iconSize);
                canvas.DrawString(label, new RectF(x + iconSize + gap, rect.Y, textW + 2, rect.Height), HorizontalAlignment.Left, VerticalAlignment.Center);
            }
            else canvas.DrawString(label, rect, HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        canvas.FontColor = C(theme.HintText);
        float flickScale = Scale(key, s => s.Flick), hintScale = Scale(key, s => s.Hint);
        canvas.FontSize = size * 0.45f * flickScale;
        if (ShowFlickHints && key.Flick.Count > 0)
        {
            // Labels sit toward the direction they're flicked.
            foreach (var (dir, action) in key.Flick)
            {
                if (dir == FlickDir.Return) continue;
                var (dx, dy) = Offset(dir);
                var cell = new RectF(rect.X + rect.Width * (0.35f + dx * 0.33f) , rect.Y + rect.Height * (0.35f + dy * 0.33f), rect.Width * 0.3f, rect.Height * 0.3f);
                if (Icon(action) is { } flickIcon)
                {
                    canvas.FillColor = C(theme.HintText);
                    Icons.Draw(canvas, flickIcon, cell, MathF.Min(cell.Width, cell.Height) * 0.8f * flickScale);
                }
                else canvas.DrawString(ActionLabel(action), cell, HorizontalAlignment.Center, VerticalAlignment.Center);
            }
        }
        else if (ShowLongPressHints && layout.LongPressFor(key) is [var first, ..])
        {
            var corner = new RectF(rect.Right - rect.Width * 0.4f, rect.Y + 1, rect.Width * 0.38f, rect.Height * 0.35f);
            if (Icon(first) is { } hintIcon)
            {
                canvas.FillColor = C(theme.HintText);
                float s = MathF.Min(corner.Height, corner.Width) * 0.8f * hintScale;
                Icons.Draw(canvas, hintIcon, new RectF(corner.Right - s - 2, corner.Y + 2, s, s), s);
            }
            else
            {
                var hint = ActionLabel(first);
                canvas.FontSize = FitSize(hint, corner.Width, size * 0.45f) * hintScale;
                canvas.DrawString(hint, corner, HorizontalAlignment.Right, VerticalAlignment.Top);
            }
        }
    }

    /// <summary>Shrinks a rect by d on every side, never below 1×1 (a huge margin or padding can't flip it).</summary>
    static RectF Inset(RectF r, float d)
    {
        float dx = Math.Clamp(d, 0, MathF.Max(0, (r.Width - 1) / 2)), dy = Math.Clamp(d, 0, MathF.Max(0, (r.Height - 1) / 2));
        return new RectF(r.X + dx, r.Y + dy, r.Width - 2 * dx, r.Height - 2 * dy);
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
        float scale = Scale(p.Box.Key, s => s.Popup);
        // One solid panel: each row is a rounded strip, and where two rows meet the corners are filled in, so no
        // background shows between choices. The chosen one is a rounded highlight on top.
        var cells = Enumerable.Range(0, items.Count).Select(i => geo.PopupCell(p.Box, items.Count, i)).ToList();
        var rows = cells.GroupBy(c => c.Y).Select(g => new RectF(g.Min(c => c.X), g.Key, g.Max(c => c.X + c.W) - g.Min(c => c.X), g.First().H)).OrderByDescending(r => r.Y).ToList();
        canvas.FillColor = C(theme.Popup);
        foreach (var row in rows) canvas.FillRoundedRectangle(row, Radius);
        for (int k = 0; k + 1 < rows.Count; k++)
        {
            var (below, above) = (rows[k], rows[k + 1]);
            float left = MathF.Max(below.X, above.X), right = MathF.Min(below.Right, above.Right);
            if (right > left) canvas.FillRectangle(left, below.Y - Radius, right - left, Radius * 2);
        }
        for (int i = 0; i < items.Count; i++)
        {
            var c = cells[i];
            var cell = new RectF(c.X, c.Y, c.W, c.H);
            bool chosen = i == p.Choice;
            if (chosen)
            {
                canvas.FillColor = C(theme.Accent);
                canvas.FillRoundedRectangle(cell.Inflate(-2, -2), Radius);
            }
            // Special actions draw their icon, as on the keys (the comma's emoji and settings).
            if (items[i] is not TextAction && Icon(items[i]) is { } icon)
            {
                canvas.FillColor = C(chosen ? theme.OnAccent : theme.Text);
                Icons.Draw(canvas, icon, cell, MathF.Min(c.W, c.H) * 0.5f * scale);
                continue;
            }
            canvas.FontColor = C(chosen ? theme.OnAccent : theme.Text);
            var text = ActionLabel(items[i]);
            canvas.FontSize = FitSize(text, c.W, c.H * 0.45f) * scale;
            canvas.DrawString(text, cell, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }

    /// <summary>What the finger would type if lifted now: a flick's own character, else the key's label.</summary>
    void DrawPreview(ICanvas canvas, Theme theme, Gestures.Pointer p)
    {
        var box = p.Box;
        var action = p.Flick is { } f ? box.Key.Resolve(f.Kind, f.Dir) : box.Key.Tap;
        var icon = p.Flick is not null && action is not TextAction ? Icon(action) : null;
        if (action is not TextAction && icon is null) return; // taps on non-text keys have no preview
        var r = box.Rect;
        RectF cell;
        if (PreviewOnKey) cell = Inset(new RectF(r.X, r.Y, r.W, r.H), Geometry!.Layout.MarginFor(box.Key, Margin));
        else if (r.Y < r.H * 0.5f) return; // top row: no room above inside the keyboard view
        else cell = new RectF(r.X, MathF.Max(0, r.Y - r.H * 1.1f), r.W, r.H); // kept inside the view: a short row above (digits) can't push it off the top
        canvas.FillColor = C(theme.Popup);
        canvas.FillRoundedRectangle(cell, Radius);
        if (icon is not null)
        {
            canvas.FillColor = C(theme.Text);
            Icons.Draw(canvas, icon, cell, MathF.Min(cell.Width, cell.Height) * 0.5f * Scale(box.Key, s => s.Preview));
            return;
        }
        canvas.FontColor = C(theme.Text);
        var label = p.Flick is null ? KeyLabel(box.Key) : ActionLabel(action);
        canvas.FontSize = FitSize(label, r.W, r.H * 0.5f) * Scale(box.Key, s => s.Preview);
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
        SpaceAction => "␣", NextLayoutAction => "Lang", LayerAction l => l.Target,
        KeyCodeAction k => k.Code.ToString(), ModifierAction m => m.Modifier.ToString(),
        ConvertAction => "変換", KanaCycleAction => "゛゜", _ => "",
    };
}

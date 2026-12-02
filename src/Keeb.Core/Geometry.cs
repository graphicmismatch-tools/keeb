namespace Keeb.Core;

public readonly record struct Point(float X, float Y)
{
    public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);
    public float Length => MathF.Sqrt(X * X + Y * Y);
}

public readonly record struct Rect(float X, float Y, float W, float H)
{
    public Point Center => new(X + W / 2, Y + H / 2);
    public bool Contains(Point p) => p.X >= X && p.X < X + W && p.Y >= Y && p.Y < Y + H;
    /// <summary>0 inside, else the distance to the nearest edge.</summary>
    public float DistanceTo(Point p)
    {
        float dx = MathF.Max(MathF.Max(X - p.X, 0), p.X - (X + W));
        float dy = MathF.Max(MathF.Max(Y - p.Y, 0), p.Y - (Y + H));
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}

public sealed record KeyBox(Key Key, Rect Rect, int Row);

/// <summary>
/// Lays out one layer of a layout in an abstract width x height box. Key widths are units of
/// (width / widest row); narrower rows are centered. Row heights are proportional to Row.Height.
/// </summary>
public sealed class Geometry
{
    public Layout Layout { get; }
    public Layer Layer { get; }
    public float Width { get; }
    public float Height { get; }
    /// <summary>Width of a 1-unit key.</summary>
    public float Unit { get; }
    public IReadOnlyList<KeyBox> Keys { get; }
    /// <summary>Center of the key that types each (lower-case) letter; used by swipe and edit distance.</summary>
    public IReadOnlyDictionary<char, Point> Centers { get; }
    /// <summary>Letters whose keys touch, including diagonals.</summary>
    public IReadOnlyDictionary<char, HashSet<char>> Neighbors { get; }

    /// <summary>Left and right edges of the keys: narrower than Width in one-handed mode.</summary>
    public float KeysLeft { get; }
    public float KeysRight { get; }

    /// <summary>Where the layer's ScrollArea shows, if it has one; its keys are clipped to it.</summary>
    public Rect? ScrollWindow { get; }
    /// <summary>How far it's scrolled, and can be, in rows; and a row's height, to turn finger travel into rows.</summary>
    public float Scroll { get; }
    public float ScrollMax { get; }
    public float ScrollRowHeight { get; } = 1;
    /// <summary>Whether a key is one of the scrolling ones.</summary>
    public bool Scrolls(KeyBox box) => ScrollWindow is not null && Layer.Scroll!.Contains(box.Row);

    /// <param name="landscape">Use the layer's landscape version (Layout.Landscape) when it has one.</param>
    /// <param name="fit">One-handed and split settings; null lays the keys out across the whole width.</param>
    /// <param name="scroll">How far the layer's ScrollArea is scrolled, in rows; clamped to what it has.</param>
    public Geometry(Layout layout, string layerId, float width, float height, bool landscape = false, Settings? fit = null, float scroll = 0)
    {
        Layout = layout;
        Layer = layout.Find(layerId, landscape) ?? throw new ArgumentException($"no layer '{layerId}'", nameof(layerId));
        Width = width;
        Height = height;
        var rows = Layer.Rows;
        var area = Layer.Scroll is { } sa && sa.From >= 0 && sa.From + sa.Count <= rows.Count && sa.Count > 0 ? sa : null;
        float areaUnits = area is null ? 0 : rows.Skip(area.From).Take(area.Count).Sum(r => r.Height);
        // Every page of a layout gets the base page's key size: a page with fewer keys across is centered rather than
        // stretched, and one with fewer rows sits at the bottom with the same row height. Only a page bigger than the
        // base shrinks to fit. (The scrolling emoji page sizes itself.)
        var (refUnits, refHeight) = area is null ? Reference(layout, landscape) : (0f, 0f);
        float layerUnits = rows.Count == 0 ? 1 : MathF.Max(1, rows.Max(r => r.Keys.Sum(k => k.Width)));
        float maxUnits = MathF.Max(layerUnits, refUnits);
        float layerH = area is null ? rows.Sum(r => r.Height) : rows.Sum(r => r.Height) - areaUnits + area.Visible;
        float totalH = MathF.Max(MathF.Max(layerH, refHeight), 1e-6f);
        float gap = fit is { } f && (f.Split == SplitMode.Always || f.Split == SplitMode.Landscape && landscape) ? Math.Clamp(f.SplitGap, 0, 10) : 0;
        float keysW = fit?.OneHanded is Hand.Left or Hand.Right ? width * Math.Clamp(fit.OneHandedWidth, 0.5f, 1) : width;
        KeysLeft = fit?.OneHanded == Hand.Right ? width - keysW : 0;
        KeysRight = KeysLeft + keysW;
        Unit = keysW / (maxUnits + gap);

        var keys = new List<KeyBox>();
        float y = height * (totalH - layerH) / totalH, windowTop = 0, windowBottom = 0; // a shorter page sits at the bottom
        if (area is not null)
        {
            ScrollMax = MathF.Max(0, areaUnits - area.Visible);
            Scroll = Math.Clamp(scroll, 0, ScrollMax);
            ScrollRowHeight = height / totalH;
        }
        for (int r = 0; r < rows.Count; r++)
        {
            float h = height * rows[r].Height / totalH;
            if (area is not null && r == area.From)
            {
                windowTop = y;
                windowBottom = y + area.Visible * ScrollRowHeight;
                ScrollWindow = new Rect(0, windowTop, width, windowBottom - windowTop);
                y -= Scroll * ScrollRowHeight;
            }
            if (area is not null && r == area.From + area.Count) y = windowBottom;
            bool inArea = area?.Contains(r) == true;
            float units = rows[r].Keys.Sum(k => k.Width), mid = units / 2, u = 0;
            bool split = gap == 0; // the gap is placed
            float x = KeysLeft + (keysW - (units + gap) * Unit) / 2;
            foreach (var k in rows[r].Keys)
            {
                // Split: a wide key across the middle (space) spans the gap; any other key goes to the half its center is in.
                float w = k.Width;
                if (!split && k.Width >= 2 && u < mid && u + k.Width > mid) (w, split) = (w + gap, true);
                else if (!split && u + k.Width / 2 > mid) (x, split) = (x + gap * Unit, true);
                if (!k.IsSpacer && (!inArea || y + h > windowTop && y < windowBottom)) keys.Add(new KeyBox(k, new Rect(x, y, w * Unit, h), r));
                x += w * Unit;
                u += k.Width;
            }
            y += h;
        }
        if (area is not null && area.From + area.Count == rows.Count) y = windowBottom;
        Keys = keys;

        var culture = Words.Culture(layout.Language);
        var centers = new Dictionary<char, Point>();
        var sizes = new Dictionary<char, Rect>();
        foreach (var kb in keys)
            if (kb.Key.Tap is TextAction { Text: [var c] } && Words.IsWordChar(c))
            {
                char lc = char.ToLower(c, culture);
                if (centers.TryAdd(lc, kb.Rect.Center)) sizes[lc] = kb.Rect;
            }
        Centers = centers;

        var neighbors = centers.Keys.ToDictionary(c => c, _ => new HashSet<char>());
        foreach (var a in centers)
            foreach (var b in centers)
            {
                if (a.Key == b.Key) continue;
                float dx = (a.Value.X - b.Value.X) / sizes[a.Key].W, dy = (a.Value.Y - b.Value.Y) / sizes[a.Key].H;
                if (dx * dx + dy * dy <= 1.6f * 1.6f) neighbors[a.Key].Add(b.Key);
            }
        Neighbors = neighbors;
    }

    /// <summary>
    /// The size every page of a layout is laid out against: its base page's widest row (in key units) and total row
    /// height, in the orientation shown. Zero for an empty base.
    /// </summary>
    public static (float Units, float Height) Reference(Layout layout, bool landscape = false)
    {
        var baseLayer = layout.Find(layout.Layers[0].Id, landscape) ?? layout.Layers[0];
        if (baseLayer.Rows.Count == 0 || baseLayer.Scroll is not null) return (0, 0);
        return (baseLayer.Rows.Max(r => r.Keys.Sum(k => k.Width)), baseLayer.Rows.Sum(r => r.Height));
    }

    /// <summary>The key under the point, else the nearest one. Null for an empty layer, or beside the keys in one-handed mode.</summary>
    public KeyBox? HitTest(Point p)
    {
        if (KeysRight - KeysLeft < Width && (p.X < KeysLeft || p.X >= KeysRight)) return null;
        KeyBox? best = null;
        float bestD = float.MaxValue;
        bool inWindow = ScrollWindow is { } win && win.Contains(p);
        foreach (var kb in Keys)
        {
            if (ScrollWindow is not null && Scrolls(kb) != inWindow) continue; // a half-hidden emoji doesn't take touches above or below the window
            if (kb.Rect.Contains(p)) return kb;
            float d = kb.Rect.DistanceTo(p);
            if (d < bestD) (best, bestD) = (kb, d);
        }
        return best;
    }

    public KeyBox? HitTest(float x, float y) => HitTest(new Point(x, y));

    /// <summary>Most long-press choices on one row of the popup; more wrap onto rows above.</summary>
    public const int PopupPerRow = 8;

    /// <summary>
    /// How a popup of <paramref name="count"/> choices is laid out: choices per row, rows, cell size, and where its
    /// first cell sits. Rows stack upward from just above the key, the first choices nearest the finger; the block
    /// starts at the key's X, shifted left to stay on screen, and moves down over the keys when the top row wouldn't fit.
    /// </summary>
    (int PerRow, int Rows, float W, float H, float X, float FirstY) Popup(KeyBox box, int count)
    {
        var r = box.Rect;
        int fit = Math.Max(1, (int)MathF.Floor(Width / MathF.Max(r.W, 1)));
        int perRow = Math.Clamp(Math.Min(count, PopupPerRow), 1, fit);
        int rows = (count + perRow - 1) / perRow;
        float w = perRow * r.W > Width ? Width / perRow : r.W;
        float h = MathF.Min(r.H, Height / rows);
        float x = Math.Clamp(r.X, 0, MathF.Max(0, Width - perRow * w));
        float first = r.Y - h;                                   // the bottom row, just above the key
        if (first - (rows - 1) * h < 0) first = (rows - 1) * h; // no room above: the top row at the top
        return (perRow, rows, w, h, x, first);
    }

    /// <summary>
    /// Cell i of a key's long-press popup (see <see cref="Popup"/>): row i / per-row counting up from the key, column
    /// i % per-row. The classifier and every renderer must use this.
    /// </summary>
    public Rect PopupCell(KeyBox box, int count, int i)
    {
        var (perRow, _, w, h, x, first) = Popup(box, count);
        return new Rect(x + i % perRow * w, first - i / perRow * h, w, h);
    }

    /// <summary>The popup cell under the finger, clamped to the nearest one (past the ends, above, below).</summary>
    public int PopupChoice(KeyBox box, int count, float x, float y)
    {
        var (perRow, rows, w, h, x0, first) = Popup(box, count);
        int col = Math.Clamp((int)MathF.Floor((x - x0) / w), 0, perRow - 1);
        int row = Math.Clamp((int)MathF.Floor((first + h - y) / h), 0, rows - 1);
        return Math.Min(row * perRow + col, count - 1);
    }

    public bool Adjacent(char a, char b) => Neighbors.TryGetValue(a, out var n) && n.Contains(b);

    HashSet<(char, char)>? foldedPairs;
    /// <summary>
    /// Adjacent with accents dropped: true when some keys that fold to a and b touch (ü next to p makes u, p adjacent).
    /// Where Adjacent(x, y) holds, AdjacentFolded(Fold(x), Fold(y)) does too, so a distance built on it never overestimates.
    /// </summary>
    public bool AdjacentFolded(char a, char b) => (foldedPairs ??= [.. Neighbors.SelectMany(kv => kv.Value.Select(n => (F(kv.Key), F(n))))]).Contains((a, b));

    static char F(char c) => Words.Fold(c.ToString()) is [var f, ..] ? f : c;
}

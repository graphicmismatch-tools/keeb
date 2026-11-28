namespace Keeb.Core;

/// <summary>
/// Switch-access scanning (Settings.Scanning): a highlight steps through the rows; one press picks the row, then the
/// highlight steps through its keys, and the next press types the key. A row whose keys go round twice untouched goes
/// back to scanning rows. Press is anything the shell counts as the switch: a tap anywhere, or a switch key.
/// </summary>
public sealed class Scanner(Geometry geometry)
{
    public const int Loops = 2;

    Geometry geometry = geometry;
    List<List<KeyBox>> rows = Rows(geometry);
    int index, steps;

    public Geometry Geometry
    {
        get => geometry;
        set { if (value == geometry) return; geometry = value; rows = Rows(value); Row = null; index = steps = 0; }
    }

    /// <summary>The row whose keys are being scanned, or null while scanning rows.</summary>
    public int? Row { get; private set; }

    /// <summary>What's highlighted: a whole row, or one key.</summary>
    public Rect? Highlight
    {
        get
        {
            if (rows.Count == 0) return null;
            if (Row is { } r) return rows[r][index].Rect;
            var row = rows[index];
            float x = row.Min(k => k.Rect.X), y = row.Min(k => k.Rect.Y);
            return new Rect(x, y, row.Max(k => k.Rect.X + k.Rect.W) - x, row.Max(k => k.Rect.Y + k.Rect.H) - y);
        }
    }

    /// <summary>The timer: move the highlight on.</summary>
    public void Step()
    {
        if (rows.Count == 0) return;
        int count = Row is { } r ? rows[r].Count : rows.Count;
        index = (index + 1) % count;
        if (Row is not null && ++steps >= count * Loops) (Row, index, steps) = (null, 0, 0);
    }

    /// <summary>The switch: pick the highlighted row (null comes back), or the highlighted key (scanning starts over).</summary>
    public Key? Press()
    {
        if (rows.Count == 0) return null;
        if (Row is { } r)
        {
            var key = rows[r][index].Key;
            (Row, index, steps) = (null, 0, 0);
            return key;
        }
        if (rows[index].Count == 1) { var only = rows[index][0].Key; index = 0; return only; } // one key: no second press
        (Row, index, steps) = (index, 0, 0);
        return null;
    }

    static List<List<KeyBox>> Rows(Geometry g) =>
        [.. g.Keys.GroupBy(k => k.Row).OrderBy(r => r.Key).Select(r => r.OrderBy(k => k.Rect.X).ToList())];
}

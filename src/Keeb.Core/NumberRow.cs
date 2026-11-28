namespace Keeb.Core;

/// <summary>
/// Settings.NumberRow: a row of digits above the letters, for every layout, the user's own included. Like Emoji.Expand,
/// it works on a copy made when the keyboard is built and is never saved.
/// </summary>
public static class NumberRow
{
    /// <summary>Its share of a letter row's height.</summary>
    public const float Height = 0.8f;

    /// <summary>
    /// A copy of the layout with "1234567890" on top of each letter layer: a layer whose first row is at least 8 letter
    /// keys and that has no digit key yet. Flick, 12-key, numpad and symbol layers are left alone. Layouts with nothing
    /// to change come back as is.
    /// </summary>
    public static Layout Add(Layout layout)
    {
        if (!layout.AllLayers.Any(Wants)) return layout;
        var copy = Json.LoadLayout(Json.Save(layout)); // resolved layouts have no base: this is a deep copy
        foreach (var layer in copy.AllLayers.Where(Wants))
            layer.Rows.Insert(0, new Row { Height = Height, Keys = [.. "1234567890".Select(c => Key.Plain(c.ToString()))] });
        return copy;
    }

    /// <summary>Whether the keyboard grows to fit the row: the base layer gets one.</summary>
    public static bool Adds(Layout layout) => Wants(layout.Layers[0]) || layout.Landscape?.Find(l => l.Id == layout.Layers[0].Id) is { } l && Wants(l);

    static bool Wants(Layer layer) =>
        layer.Rows is [var first, ..]
        && first.Keys.Count(k => k.Tap is TextAction { Text: [var c] } && char.IsLetter(c)) >= 8
        && !layer.Rows.SelectMany(r => r.Keys).Any(k => k.Tap is TextAction { Text: [var c] } && char.IsDigit(c));
}

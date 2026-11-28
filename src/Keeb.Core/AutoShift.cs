namespace Keeb.Core;

/// <summary>
/// Settings.AutoShift, after QMK's Auto Shift: holding a letter types its capital. The capital becomes the first choice of
/// the key's long-press popup, so holding a key without accents types the capital on release, and a key with accents
/// opens its popup with the capital picked. Like NumberRow, a copy made when the keyboard is built, never saved.
/// Layouts with a composer are left alone, since there a capital is a different letter.
/// </summary>
public static class AutoShift
{
    public static Layout Add(Layout layout)
    {
        if (layout.Composer is not null || !layout.AllLayers.SelectMany(l => l.Rows).SelectMany(r => r.Keys).Any(k => Capital(layout, k) is not null)) return layout;
        var copy = Json.LoadLayout(Json.Save(layout));
        foreach (var key in copy.AllLayers.SelectMany(l => l.Rows).SelectMany(r => r.Keys))
            if (Capital(copy, key) is { } cap) key.LongPress = [new TextAction(cap), .. copy.LongPressFor(key).Where(a => a != new TextAction(cap))];
        return copy;
    }

    static string? Capital(Layout layout, Key key) =>
        key.Tap is TextAction { Text: [var c] } t && char.IsLetter(c) && !key.HasFlicks && key.Behavior is null
        && Words.Upper(t.Text, layout.Language) is var up && up != t.Text ? up : null;
}

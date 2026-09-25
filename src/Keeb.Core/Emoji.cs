namespace Keeb.Core;

/// <summary>
/// The bundled emoji (Unicode emoji-test 15.1, Dict/emoji.txt): Unicode's groups and order, English names, and the
/// five one-tone skin variants where they exist.
/// </summary>
public static class Emoji
{
    public sealed record Entry(string Group, string Text, string Name, string[] Tones);

    static List<Entry>? all;
    public static IReadOnlyList<Entry> All => all ??= Load();

    static List<Entry> Load() =>
        Json.Resource("Dict/emoji.txt") is not { } text ? [] :
        [.. text.Split('\n').Select(l => l.Split('\t')).Where(f => f.Length == 4)
            .Select(f => new Entry(f[0], f[1], f[2], f[3].Length == 0 ? [] : f[3].Split(' ')))];

    public const int PerRow = 9, RowsPerPage = 4;

    /// <summary>
    /// A copy of the layout whose "emoji" layer is pages of every emoji the device can draw, a group at a time: ABC,
    /// one key per group (a group's own key turns its pages) and backspace along the bottom, skin tones on long-press.
    /// The first page keeps the id "emoji", so keys that open it still do. Layouts without an "emoji" layer come back as is.
    /// </summary>
    public static Layout Expand(Layout layout, Func<string, bool>? canDraw = null)
    {
        if (layout.Find("emoji") is null || All.Count == 0) return layout;
        var copy = Json.LoadLayout(Json.Save(layout)); // resolved layouts have no base: this is a deep copy
        var groups = All.Where(e => canDraw?.Invoke(e.Text) != false).GroupBy(e => e.Group)
            .Select(g => (Name: g.Key, Pages: g.Chunk(PerRow * RowsPerPage).ToList())).ToList();
        string Id(int g, int p) => g == 0 && p == 0 ? "emoji" : $"emoji-{g}-{p}";

        var pages = new List<Layer>();
        for (int g = 0; g < groups.Count; g++)
            for (int p = 0; p < groups[g].Pages.Count; p++)
            {
                var rows = groups[g].Pages[p].Chunk(PerRow).Select(chunk => new Row
                {
                    Keys = [.. chunk.Select(e => new Key
                    {
                        Tap = new TextAction(e.Text),
                        LongPress = [.. e.Tones.Where(t => canDraw?.Invoke(t) != false).Select(t => (KeyAction)new TextAction(t))],
                        Swipeable = false,
                    })],
                }).ToList();
                var bottom = new List<Key> { new() { Label = "ABC", Tap = new LayerAction(LayerMode.TO, copy.Layers[0].Id), Width = 1 } };
                for (int h = 0; h < groups.Count; h++)
                    bottom.Add(new Key
                    {
                        Label = groups[h].Pages[0][0].Text,
                        // This group's key turns the page; the others open their first page.
                        Tap = new LayerAction(LayerMode.TO, h == g ? Id(g, (p + 1) % groups[g].Pages.Count) : Id(h, 0)),
                        Width = (PerRow - 2.25f) / groups.Count,
                    });
                bottom.Add(new Key { Tap = new BackspaceAction(), Width = 1.25f });
                rows.Add(new Row { Keys = bottom });
                pages.Add(new Layer { Id = Id(g, p), Rows = rows });
            }
        int at = copy.Layers.FindIndex(l => l.Id == "emoji");
        copy.Layers.RemoveAt(at);
        copy.Layers.InsertRange(at, pages);
        copy.Landscape?.RemoveAll(l => l.Id == "emoji"); // the pages serve both orientations
        return copy;
    }

    /// <summary>The emoji a typed (English) word names: "pizza" 🍕, "cat" 🐈. Null when none does.</summary>
    public static string? For(string word)
    {
        if (word.Length < 3) return null;
        var w = word.ToLowerInvariant();
        return (All.FirstOrDefault(e => e.Name == w) ?? All.FirstOrDefault(e => e.Name.StartsWith(w + " ") && !e.Name.Contains(':')))?.Text;
    }
}

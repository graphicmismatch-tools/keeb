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

    public const int PerRow = 9, RowsPerPage = 4, KaomojiPerRow = 3;
    /// <summary>How many recent emoji keeb keeps: the recent page's first three rows.</summary>
    public const int RecentLimit = PerRow * 3;

    /// <summary>The recent page until something has been typed from the pages.</summary>
    public static readonly string[] Favorites = ["😂", "❤️", "👍", "🙏", "😊", "😭", "😍", "🔥", "✨", "🎉", "😅", "🥰", "👀", "💯", "🤔", "😎", "👏", "🤣"];

    /// <summary>Text-face emoticons, on their own pages after the emoji.</summary>
    public static readonly string[] Kaomoji =
    [
        "(^‿^)", "(◕‿◕)", "(≧▽≦)", "(｡•̀ᴗ-)✧", "ヽ(°〇°)ﾉ", "(╥﹏╥)", "(ಥ_ಥ)", "(¬_¬)", "(•_•)", "( ͡° ͜ʖ ͡°)", "¯\\_(ツ)_/¯", "(ノಠ益ಠ)ノ",
        "(╯°□°)╯︵ ┻━┻", "┬─┬ノ( º _ ºノ)", "(づ｡◕‿‿◕｡)づ", "(っ˘ω˘ς)", "(*^▽^*)", "(⌒‿⌒)", "(✿◠‿◠)", "(〃▽〃)", "(⁄ ⁄•⁄ω⁄•⁄ ⁄)", "(°ロ°)", "(⊙_⊙)", "(・_・;)",
        "(＃`Д´)", "(ง •̀_•́)ง", "ᕕ( ᐛ )ᕗ", "\\(^o^)/", "(ﾉ◕ヮ◕)ﾉ*:･ﾟ✧", "( ˘▽˘)っ♨", "(=^･ω･^=)", "ʕ•ᴥ•ʔ", "(・ω・)ノ", "(^_^)v", "<(￣︶￣)>", "(－‸ლ)",
    ];

    // The recent page of each expanded layout, so KeyboardState can refill it (only the IME's copies have one).
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Layer, object> recentPages = [];
    public static bool IsRecentPage(Layer layer) => recentPages.TryGetValue(layer, out _);

    /// <summary>
    /// A copy of the layout whose "emoji" layer is pages of every emoji the device can draw, a group at a time: ABC,
    /// search, one key per group (a group's own key turns its pages) and backspace along the bottom, skin tones on
    /// long-press. The first page, which keeps the id "emoji" so keys that open it still do, is the recent emoji (or
    /// <see cref="Favorites"/>); kaomoji come last. Layouts without an "emoji" layer come back as is.
    /// </summary>
    public static Layout Expand(Layout layout, Func<string, bool>? canDraw = null, IReadOnlyList<string>? recent = null)
    {
        if (layout.Find("emoji") is null || All.Count == 0) return layout;
        var copy = Json.LoadLayout(Json.Save(layout)); // resolved layouts have no base: this is a deep copy
        var groups = All.Where(e => canDraw?.Invoke(e.Text) != false).GroupBy(e => e.Group)
            .Select(g => (Name: g.Key, Pages: g.Select(e => e.Text).Chunk(PerRow * RowsPerPage).ToList())).ToList();
        groups.Insert(0, ("Recent", [RecentOrFavorites(recent, canDraw)]));
        groups.Add(("Kaomoji", [.. Kaomoji.Chunk(KaomojiPerRow * RowsPerPage)]));
        var tones = All.Where(e => e.Tones.Length > 0).DistinctBy(e => e.Text).ToDictionary(e => e.Text, e => e.Tones.Where(t => canDraw?.Invoke(t) != false).ToArray());
        string Id(int g, int p) => g == 0 && p == 0 ? "emoji" : $"emoji-{g}-{p}";

        var pages = new List<Layer>();
        for (int g = 0; g < groups.Count; g++)
            for (int p = 0; p < groups[g].Pages.Count; p++)
            {
                var rows = Rows(groups[g].Pages[p], groups[g].Name == "Kaomoji" ? KaomojiPerRow : PerRow, tones);
                var bottom = new List<Key>
                {
                    new() { Label = "ABC", Tap = new LayerAction(LayerMode.TO, copy.Layers[0].Id), Width = 1 },
                    new() { Tap = new UtilAction(Util.EmojiSearch), Width = 1 },
                };
                for (int h = 0; h < groups.Count; h++)
                    bottom.Add(new Key
                    {
                        Label = h == 0 ? "🕘" : groups[h].Name == "Kaomoji" ? ":-)" : groups[h].Pages[0][0],
                        // This group's key turns the page; the others open their first page.
                        Tap = new LayerAction(LayerMode.TO, h == g ? Id(g, (p + 1) % groups[g].Pages.Count) : Id(h, 0)),
                        Width = (PerRow - 3.25f) / groups.Count,
                    });
                bottom.Add(new Key { Tap = new BackspaceAction(), Width = 1.25f });
                rows.Add(new Row { Keys = bottom });
                var page = new Layer { Id = Id(g, p), Rows = rows };
                if (g == 0) recentPages.AddOrUpdate(page, tones);
                pages.Add(page);
            }
        int at = copy.Layers.FindIndex(l => l.Id == "emoji");
        copy.Layers.RemoveAt(at);
        copy.Layers.InsertRange(at, pages);
        copy.Landscape?.RemoveAll(l => l.Id == "emoji"); // the pages serve both orientations
        return copy;
    }

    static string[] RecentOrFavorites(IReadOnlyList<string>? recent, Func<string, bool>? canDraw) =>
        recent is { Count: > 0 } ? [.. recent.Take(RecentLimit)] : [.. Favorites.Where(f => canDraw?.Invoke(f) != false)];

    static List<Row> Rows(IEnumerable<string> texts, int perRow, Dictionary<string, string[]> tones) =>
        [.. texts.Chunk(perRow).Select(chunk => new Row
        {
            Keys = [.. chunk.Select(t => new Key
            {
                Tap = new TextAction(t),
                LongPress = [.. tones.GetValueOrDefault(t, []).Select(x => (KeyAction)new TextAction(x))],
                Swipeable = false,
            })],
        })];

    /// <summary>Puts the recent emoji on an expanded layout's recent page, keeping its bottom row.</summary>
    public static void FillRecent(Layer page, IReadOnlyList<string> recent)
    {
        if (!recentPages.TryGetValue(page, out var t) || recent.Count == 0) return;
        var bottom = page.Rows[^1];
        page.Rows = [.. Rows(recent.Take(RecentLimit), PerRow, (Dictionary<string, string[]>)t), bottom];
    }

    /// <summary>Emoji whose name has a word starting with each word of the query: "red heart", "cat fa" 🐱.</summary>
    public static IEnumerable<string> Search(string query)
    {
        var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];
        return All.Where(e =>
        {
            var name = e.Name.Split([' ', ':', '-', ','], StringSplitOptions.RemoveEmptyEntries);
            return words.All(w => name.Any(n => n.StartsWith(w, StringComparison.Ordinal)));
        }).OrderBy(e => e.Name.StartsWith(words[0], StringComparison.Ordinal) ? 0 : 1).ThenBy(e => e.Name.Length).Select(e => e.Text);
    }

    /// <summary>The emoji a typed (English) word names: "pizza" 🍕, "cat" 🐈. Null when none does.</summary>
    public static string? For(string word)
    {
        if (word.Length < 3) return null;
        var w = word.ToLowerInvariant();
        return (All.FirstOrDefault(e => e.Name == w) ?? All.FirstOrDefault(e => e.Name.StartsWith(w + " ") && !e.Name.Contains(':')))?.Text;
    }
}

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
    /// <summary>How many recent emoji keeb keeps: a full page.</summary>
    public const int RecentLimit = PerRow * RowsPerPage;

    /// <summary>The recent page until something has been typed from the pages.</summary>
    public static readonly string[] Favorites = ["😂", "❤️", "👍", "🙏", "😊", "😭", "😍", "🔥", "✨", "🎉", "😅", "🥰", "👀", "💯", "🤔", "😎", "👏", "🤣"];

    /// <summary>Text emoticons, Gboard's ":-)" tab: a category per tab, faces per row (short ones more to a row).</summary>
    public static readonly (string Name, string Tab, int PerRow, string[] Faces)[] Emoticons =
    [
        ("Classic", ":-)", 5, [":-)", ";-)", ":-D", ":-P", ":-(", ":'(", ":-O", ":-/", ":-|", ":-*", "<3", "</3", "XD", "B-)", ">:(", "O:-)", ":-S", "^_^", "-_-", "o_O", "^^;", "T_T", ">_<", "(y)", ":3"]),
        ("Happy", "(^‿^)", 3, ["(^‿^)", "(◕‿◕)", "(≧▽≦)", "(*^▽^*)", "(⌒‿⌒)", "(✿◠‿◠)", "\\(^o^)/", "(ﾉ◕ヮ◕)ﾉ*:･ﾟ✧", "ᕕ( ᐛ )ᕗ", "(^_^)v", "<(￣︶￣)>", "(｡•̀ᴗ-)✧"]),
        ("Love", "♥‿♥", 3, ["(♥‿♥)", "(｡♥‿♥｡)", "(づ｡◕‿‿◕｡)づ", "(っ˘ω˘ς)", "(〃▽〃)", "(⁄ ⁄•⁄ω⁄•⁄ ⁄)", "( ˘ ³˘)♥", "(´｡• ω •｡`) ♡", "♡＾▽＾♡"]),
        ("Sad", "(╥﹏╥)", 3, ["(╥﹏╥)", "(ಥ_ಥ)", "(;_;)", "(T_T)", "(｡•́︿•̀｡)", "(-_-;)", "(・_・;)", "(´；ω；`)", "( ´_ゝ`)"]),
        ("Angry", "ಠ_ಠ", 3, ["ಠ_ಠ", "(＃`Д´)", "(ノಠ益ಠ)ノ", "(╯°□°)╯︵ ┻━┻", "(¬_¬)", "(ง •̀_•́)ง", "(－‸ლ)", "(╬ Ò﹏Ó)", "( ︶︿︶)"]),
        ("Surprised", "(°ロ°)", 3, ["(°ロ°)", "(⊙_⊙)", "ヽ(°〇°)ﾉ", "(O_O)", "(・o・)", "Σ(°△°|||)", "(ʘᗩʘ')", "w(°ｏ°)w", "(⊙ˍ⊙)"]),
        ("Animals", "ʕ•ᴥ•ʔ", 3, ["ʕ•ᴥ•ʔ", "(=^･ω･^=)", "(^・ω・^ )", "U・ᴥ・U", "(・⊝・)", "><((((º>", "~(˘▾˘~)", "(=①ω①=)", "ʕ·ᴥ·ʔ♡"]),
        ("More", "¯\\_(ツ)_/¯", 3, ["¯\\_(ツ)_/¯", "( ͡° ͜ʖ ͡°)", "┬─┬ノ( º _ ºノ)", "( ˘▽˘)っ♨", "(•_•)", "( •_•)>⌐■-■", "(⌐■_■)", "(・ω・)ノ", "(._.)"]),
    ];

    /// <summary>Gboard's category icons (Material Symbols), by Unicode group.</summary>
    static readonly Dictionary<string, string> GroupIcons = new()
    {
        ["Smileys & Emotion"] = "sentiment_satisfied", ["People & Body"] = "emoji_people", ["Animals & Nature"] = "emoji_nature",
        ["Food & Drink"] = "emoji_food_beverage", ["Travel & Places"] = "emoji_transportation", ["Activities"] = "emoji_events",
        ["Objects"] = "emoji_objects", ["Symbols"] = "emoji_symbols", ["Flags"] = "emoji_flags",
    };

    // The emoji page of each expanded layout, so KeyboardState can refill its recent part (only the IME's copies have one).
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Layer, Page> recentPages = [];
    public static bool IsRecentPage(Layer layer) => recentPages.TryGetValue(layer, out _);

    /// <summary>The first emoticons page; its tab on the bottom bar opens it.</summary>
    public const string EmoticonsId = "emoticons";

    /// <summary>
    /// A copy of the layout whose "emoji" layer is Gboard's emoji panel, drawn by the keyboard: a row of category tabs
    /// (search, recent, then Unicode's groups, as outline icons), every category's emoji one after another in a grid
    /// that scrolls under the tabs (four rows show; drag it, or tap a tab to jump there, and the tab of the category in
    /// view is underlined), skin tones on long-press, and the bottom bar ABC, emoji, GIF, emoticons and backspace. The
    /// emoticons are a scrolling page of their own the same way, <see cref="EmoticonsId"/>. The emoji page starts with
    /// the recent emoji (or <see cref="Favorites"/>). Layouts without an "emoji" layer come back as is.
    /// </summary>
    public static Layout Expand(Layout layout, Func<string, bool>? canDraw = null, IReadOnlyList<string>? recent = null)
    {
        if (layout.Find("emoji") is null || All.Count == 0) return layout;
        var copy = Json.LoadLayout(Json.Save(layout)); // resolved layouts have no base: this is a deep copy
        var baseId = copy.Layers[0].Id;
        var tones = All.Where(e => e.Tones.Length > 0).DistinctBy(e => e.Text).ToDictionary(e => e.Text, e => e.Tones.Where(t => canDraw?.Invoke(t) != false).ToArray());

        var emoji = new List<Group> { new("Recent", "schedule", null, PerRow, RecentOrFavorites(recent, canDraw)) };
        emoji.AddRange(All.Where(e => canDraw?.Invoke(e.Text) != false).GroupBy(e => e.Group)
            .Select(g => new Group(g.Key, GroupIcons.GetValueOrDefault(g.Key, "mood"), null, PerRow, [.. g.Select(e => e.Text)])));
        var emoticons = Emoticons.Select(e => new Group(e.Name, null, e.Tab, e.PerRow, e.Faces)).ToList();

        var emojiPage = new Page(emoji, tones, search: true, Bottom(baseId, Mode.Emoji));
        var emojiLayer = new Layer { Id = "emoji" };
        emojiPage.Build(emojiLayer);
        var emoticonLayer = new Layer { Id = EmoticonsId };
        new Page(emoticons, tones, search: false, Bottom(baseId, Mode.Emoticons)).Build(emoticonLayer);
        recentPages.AddOrUpdate(emojiLayer, emojiPage);
        int at = copy.Layers.FindIndex(l => l.Id == "emoji");
        copy.Layers.RemoveAt(at);
        copy.Layers.InsertRange(at, [emojiLayer, emoticonLayer]);
        copy.Landscape?.RemoveAll(l => l.Id == "emoji"); // the pages serve both orientations
        return copy;
    }

    sealed record Group(string Name, string? Icon, string? Tab, int PerRow, string[] Items);
    enum Mode { Emoji, Emoticons }

    /// <summary>One scrolling page: its tabs, each group's rows one after another, and the bottom bar.</summary>
    sealed class Page(List<Group> groups, Dictionary<string, string[]> tones, bool search, Row bottom)
    {
        public void Build(Layer layer)
        {
            var tabs = new Row { Height = TabHeight, Keys = [] };
            if (search) tabs.Keys.Add(new Key { Label = "Search emoji", IconName = "search", Tap = new UtilAction(Util.EmojiSearch), Flat = true });
            var rows = new List<Row> { tabs };
            var sections = new List<(float, Key)>();
            for (int g = 0; g < groups.Count; g++)
            {
                var tab = new Key
                {
                    Label = groups[g].Icon is null ? groups[g].Tab : groups[g].Name, // an icon tab's label is what TalkBack says
                    IconName = groups[g].Icon,
                    Tap = new NoneAction(),
                    ScrollTo = g,
                    Highlight = g == 0,
                    Flat = true,
                };
                tabs.Keys.Add(tab);
                sections.Add((rows.Count - 1, tab));
                rows.AddRange(Grid(groups[g].Items, groups[g].PerRow, tones));
            }
            foreach (var t in tabs.Keys) t.Width = (float)PerRow / tabs.Keys.Count;
            while (rows.Count - 1 < RowsPerPage) rows.Add(new Row { Keys = [] });
            int count = rows.Count - 1;
            rows.Add(bottom);
            layer.Rows = rows;
            layer.Scroll = new ScrollArea(1, count, RowsPerPage, sections);
        }

        /// <summary>New recent emoji at the top of the page.</summary>
        public void Refill(Layer layer, IReadOnlyList<string> recent)
        {
            groups[0] = groups[0] with { Items = [.. recent.Take(RecentLimit)] };
            Build(layer);
        }
    }

    static string[] RecentOrFavorites(IReadOnlyList<string>? recent, Func<string, bool>? canDraw) =>
        recent is { Count: > 0 } ? [.. recent.Take(RecentLimit)] : [.. Favorites.Where(f => canDraw?.Invoke(f) != false)];

    /// <summary>The tab row's height, against 1 for a row of emoji.</summary>
    public const float TabHeight = 0.75f;

    /// <summary>Rows of emoji, perRow to a row, each key 1/perRow of the page wide (kaomoji are 3 to a row, 3 keys wide each).</summary>
    static List<Row> Grid(IEnumerable<string> texts, int perRow, Dictionary<string, string[]> tones)
    {
        List<Row> rows = [.. texts.Chunk(perRow).Select(chunk => new Row
        {
            Keys = [.. chunk.Select(t => new Key
            {
                Tap = new TextAction(t),
                LongPress = [.. tones.GetValueOrDefault(t, []).Select(x => (KeyAction)new TextAction(x))],
                Swipeable = false,
                Width = (float)PerRow / perRow,
                Flat = true,
            })],
        })];
        return rows;
    }

    /// <summary>Gboard's bottom bar: ABC, then emoji, GIF and emoticons (the open one underlined), then backspace.</summary>
    static Row Bottom(string baseLayer, Mode mode) => new()
    {
        Keys =
        [
            new() { Label = "ABC", Tap = new LayerAction(LayerMode.TO, baseLayer), Width = 1.5f },
            new() { Label = "Emoji", IconName = "mood", Tap = new LayerAction(LayerMode.TO, "emoji"), Width = 2, Flat = true, Highlight = mode == Mode.Emoji },
            new() { Label = "GIFs", IconName = "gif_box", Tap = new UtilAction(Util.Gifs), Width = 2, Flat = true },
            new() { Label = ":-)", Tap = new LayerAction(LayerMode.TO, EmoticonsId), Width = 2, Flat = true, Highlight = mode == Mode.Emoticons },
            new() { Tap = new BackspaceAction(), Width = 1.5f },
        ],
    };

    /// <summary>Puts the recent emoji at the top of an expanded layout's emoji page, keeping everything else.</summary>
    public static void FillRecent(Layer page, IReadOnlyList<string> recent)
    {
        if (!recentPages.TryGetValue(page, out var p) || recent.Count == 0) return;
        p.Refill(page, recent);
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

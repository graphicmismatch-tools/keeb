// Rebuilds the bundled dictionaries in src/Keeb.Core/Dict from their upstream sources.
// Run from the repo root:  . ./env.sh && dotnet run tools/build-dicts.cs
// Only the English next-word pairs, from the en.txt.gz already there:  dotnet run tools/build-dicts.cs en-next
// Raw downloads are cached in data/raw/ (gitignored). Sources and licenses: THIRD_PARTY_NOTICES.md.
using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

var raw = Path.GetFullPath("data/raw");
var outDir = Path.GetFullPath("src/Keeb.Core/Dict");
var composers = Path.GetFullPath("src/Keeb.Core/Composers");
Directory.CreateDirectory(raw);
using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };

const int WordCap = 20_000;
const int PairWords = 5_000; // next-word pairs are kept for this many of the most frequent words

if (args is ["en-next"])
{
    var kept = new List<(string, long)>();
    using (var r = new StreamReader(new GZipStream(File.OpenRead(Path.Combine(outDir, "en.txt.gz")), CompressionMode.Decompress)))
        while (r.ReadLine() is { } line)
            if (line.Split('\t') is [var w, var f]) kept.Add((w, long.Parse(f)));
    await EnglishPairs(kept);
    return;
}

// ---- Word lists: word<TAB>freq, most frequent first, gzipped ----

// Helium314/aosp-dictionaries: only lists with an explicit permissive license.
// Leipzig-derived experimental lists: CC BY 4.0. main_bn: CC BY 4.0. main_th: CC0-1.0. he experimental: CC BY-SA 4.0.
const string Aosp = "https://codeberg.org/Helium314/aosp-dictionaries/raw/branch/main/";
var aosp = new (string Path, string Lang)[]
{
    ("wordlists_experimental/main_ar", "ar"), ("wordlists_experimental/main_bg", "bg"), ("wordlists_experimental/main_cs", "cs"),
    ("wordlists_experimental/main_da", "da"), ("wordlists_experimental/main_de", "de"), ("wordlists_experimental/main_es", "es"),
    ("wordlists_experimental/main_fa_IR", "fa"), ("wordlists_experimental/main_fi", "fi"), ("wordlists_experimental/main_fr", "fr"),
    ("wordlists_experimental/main_hu", "hu"), ("wordlists_experimental/main_id", "id"), ("wordlists_experimental/main_it", "it"),
    ("wordlists_experimental/main_nb", "nb"), ("wordlists_experimental/main_nl", "nl"), ("wordlists_experimental/main_pl", "pl"),
    ("wordlists_experimental/main_pt_PT", "pt"), ("wordlists_experimental/main_ro", "ro"), ("wordlists_experimental/main_ru", "ru"),
    ("wordlists_experimental/main_sv", "sv"), ("wordlists_experimental/main_tl", "tl"), ("wordlists_experimental/main_tr", "tr"),
    ("wordlists_experimental/main_uk", "uk"), ("wordlists_experimental/main_vi", "vi"), ("wordlists_experimental/main_he", "he"),
    ("wordlists/main_bn", "bn"), ("wordlists/main_th", "th"),
};
foreach (var (path, lang) in aosp)
{
    // The lists are sorted by f, so the first few MB hold the top words; the last (cut) line is dropped.
    var file = await Fetch(Aosp + path + ".combined", path.Replace('/', '_') + ".combined", 6_000_000);
    var lines = File.ReadAllLines(file);
    var words = new List<(string, long)>();
    var bigrams = new List<(string Prev, string Next, int F)>();
    string? prev = null;
    foreach (var line in lines.Take(lines.Length - 1))
    {
        bool bigram = line.StartsWith("  bigram=");
        if (!bigram && !line.StartsWith(" word=")) continue;
        var kv = line.Trim().Split(',').Select(p => p.Trim().Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
        int.TryParse(kv.GetValueOrDefault("f"), out var f);
        if (bigram) { if (prev is not null && f > 0) bigrams.Add((prev, kv["bigram"], f)); continue; }
        prev = null;
        if (kv.GetValueOrDefault("not_a_word") == "true" || kv.GetValueOrDefault("possibly_offensive") == "true") continue;
        if (f == 0) continue;
        words.Add((kv["word"], (long)Math.Round(Math.Exp(f * Math.Log(1e6) / 255)))); // log scale 0..255 -> 1..1e6
        prev = kv["word"];
    }
    var kept = WriteWords(lang, words, WordCap);
    WritePairs(lang, kept, bigrams);
}

// hermitdave/FrequencyWords (OpenSubtitles 2018), CC-BY-SA-4.0: languages without a permissive AOSP list.
const string Fw = "https://raw.githubusercontent.com/hermitdave/FrequencyWords/master/content/2018/";
foreach (var lang in new[] { "en", "el", "ka", "hy", "hi", "ta", "te", "ml", "ms", "sr", "ur" })
{
    bool full = lang is "ur" or "hy" or "hi" or "ta" or "te"; // no _50k file upstream; the _full lists are sorted, so take the head
    var name = full ? $"{lang}/{lang}_full.txt" : $"{lang}/{lang}_50k.txt";
    var file = await Fetch(Fw + name, "fw_" + name.Replace('/', '_'), full ? 3_000_000 : null);
    var words = new List<(string, long)>();
    foreach (var line in File.ReadLines(file))
    {
        var parts = line.Split(' ');
        if (parts.Length != 2 || !long.TryParse(parts[1], out var n)) continue;
        var w = parts[0];
        if (lang == "en")
        {
            // The tokenizer split "don't" into "don" + "'t": fold the negation fragments back, drop other tails.
            if (w is "ll" or "ve" or "re" or "ain" || (w.Length == 1 && w is not ("a" or "i"))) continue;
            if (w is "don" or "didn" or "doesn" or "isn" or "wasn" or "weren" or "aren" or "couldn" or "wouldn" or "shouldn" or "haven" or "hasn" or "hadn") w += "'t";
        }
        if (lang == "sr") w = SerbianToCyrillic(w); // the subtitles are Latin script; Serbian maps 1:1 to Cyrillic
        words.Add((w, n));
    }
    var listed = WriteWords(lang, words, lang == "en" ? 10_000 : WordCap);
    if (lang == "en") await EnglishPairs(listed);
}

// ---- Japanese kana->kanji: Mozc OSS dictionary (BSD-3-Clause + IPADIC notice) ----
{
    const string Mozc = "https://raw.githubusercontent.com/google/mozc/master/src/data/dictionary_oss/";
    var best = new Dictionary<(string, string), int>();
    for (int i = 0; i < 10; i++)
        foreach (var line in File.ReadLines(await Fetch($"{Mozc}dictionary0{i}.txt", $"mozc_dictionary0{i}.txt")))
        {
            var p = line.Split('\t');
            if (p.Length < 5 || !int.TryParse(p[3], out var cost)) continue;
            var (reading, surface) = (p[0], p[4]);
            if (surface == reading || surface == Katakana(reading)) continue; // the composer always offers these
            if (!best.TryGetValue((reading, surface), out var c) || cost < c) best[(reading, surface)] = cost;
        }
    await Fetch(Mozc + "README.txt", "mozc_dictionary_oss_README.txt");
    await Fetch("https://raw.githubusercontent.com/google/mozc/master/LICENSE", "mozc_LICENSE");
    // ponytail: capped at the 200k cheapest (most common) entries to keep the APK lean; users can import the rest.
    WriteConv("ja", best.OrderBy(kv => kv.Value).Take(200_000).Select(kv => (kv.Key.Item1, kv.Key.Item2, (long)kv.Value)));
}

// ---- Chinese: CC-CEDICT (CC BY-SA 4.0) readings, ranked by FrequencyWords zh_cn and Unihan kHanyuPinlu ----
var charFreq = new Dictionary<(string Char, string Pinyin), long>(); // Unihan kHanyuPinlu: per-reading counts
var cangjie = new List<(string Code, string Char)>();
var syllables = new HashSet<string>();
{
    var zip = await Fetch("https://www.unicode.org/Public/UCD/latest/ucd/Unihan.zip", "Unihan.zip");
    await Fetch("https://www.unicode.org/license.txt", "unicode_license.txt");
    using var archive = ZipFile.OpenRead(zip);
    foreach (var entry in archive.Entries)
    {
        using var reader = new StreamReader(entry.Open());
        while (reader.ReadLine() is { } line)
        {
            var p = line.Split('\t');
            if (p.Length < 3) continue;
            var ch = char.ConvertFromUtf32(Convert.ToInt32(p[0][2..], 16));
            if (p[1] == "kCangjie") cangjie.Add((p[2].ToLowerInvariant(), ch));
            else if (p[1] == "kHanyuPinlu")
                foreach (Match m in Regex.Matches(p[2], @"(\S+?)\((\d+)\)"))
                {
                    var py = Toneless(m.Groups[1].Value);
                    syllables.Add(py);
                    charFreq[(ch, py)] = charFreq.GetValueOrDefault((ch, py)) + long.Parse(m.Groups[2].Value);
                }
            else if (p[1] == "kMandarin") foreach (var r in p[2].Split(' ')) syllables.Add(Toneless(r));
        }
    }
}
{
    var zhFreq = new Dictionary<string, long>();
    foreach (var line in File.ReadLines(await Fetch(Fw + "zh_cn/zh_cn_50k.txt", "fw_zh_cn_50k.txt")))
        if (line.Split(' ') is [var w, var n] && long.TryParse(n, out var c)) zhFreq[w] = c;

    var gz = await Fetch("https://www.mdbg.net/chinese/export/cedict/cedict_1_0_ts_utf-8_mdbg.txt.gz", "cedict_1_0_ts_utf-8_mdbg.txt.gz");
    var entries = new Dictionary<(string, string), long>();
    using var reader = new StreamReader(new GZipStream(File.OpenRead(gz), CompressionMode.Decompress));
    var rx = new Regex(@"^\S+ (\S+) \[([^\]]+)\]");
    while (reader.ReadLine() is { } line)
    {
        if (line.StartsWith('#') || rx.Match(line) is not { Success: true } m) continue;
        var simp = m.Groups[1].Value;
        var reading = Regex.Replace(m.Groups[2].Value.ToLowerInvariant().Replace("u:", "v"), @"[\d\s]", "");
        if (!Regex.IsMatch(reading, "^[a-z]+$") || !simp.All(c => char.GetUnicodeCategory(c) == UnicodeCategory.OtherLetter)) continue;
        long f = new StringInfo(simp).LengthInTextElements == 1
            ? charFreq.GetValueOrDefault((simp, reading)) + zhFreq.GetValueOrDefault(simp) / 1000
            : zhFreq.GetValueOrDefault(simp);
        if (f > 0) entries[(reading, simp)] = Math.Max(f, entries.GetValueOrDefault((reading, simp)));
    }
    WriteConv("zh-pinyin", entries.OrderByDescending(e => e.Value).Take(50_000)
        .Select(e => (e.Key.Item1, e.Key.Item2, Cost(e.Value))));

    long CharFreq(string ch) => charFreq.Where(kv => kv.Key.Char == ch).Sum(kv => kv.Value) + zhFreq.GetValueOrDefault(ch) / 1000;
    var freqByChar = cangjie.Select(c => c.Char).Distinct().ToDictionary(c => c, CharFreq);
    WriteConv("zh-cangjie", cangjie.Select(c => (c.Code, c.Char, Cost(freqByChar[c.Char]))).OrderBy(c => c.Item3));
}

// ---- Zhuyin -> pinyin syllable table, derived from the pinyin syllables Unihan uses ----
{
    var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
    foreach (var s in syllables.Where(s => Regex.IsMatch(s, "^[a-z]+$")))
        if (Zhuyin(s) is { } z)
        {
            map[z] = s;
            foreach (var tone in new[] { "ˊ", "ˇ", "ˋ", "˙" }) map[z + tone] = s;
        }
    foreach (var tone in new[] { "ˊ", "ˇ", "ˋ", "˙" }) map.TryAdd(tone, "");
    var json = new StringBuilder("{\n  \"map\": {\n");
    json.AppendJoin(",\n", map.Select(kv => $"    \"{kv.Key}\": \"{kv.Value}\""));
    json.Append("\n  }\n}\n");
    File.WriteAllText(Path.Combine(composers, "zhuyin-pinyin.json"), json.ToString());
    Console.WriteLine($"zhuyin-pinyin.json: {map.Count} entries");
}

// ---- Emoji: Unicode emoji-test.txt (Unicode License v3) ----
// emoji.txt.gz: group<TAB>emoji<TAB>name<TAB>skin-tone variants (space-separated), in Unicode's order.
// Only fully-qualified emoji; a variant is "<base>: <one> skin tone". Two-tone and other mixed variants are left out.
{
    var file = await Fetch("https://www.unicode.org/Public/emoji/15.1/emoji-test.txt", "emoji-test-15.1.txt");
    var rows = new List<(string Group, string Emoji, string Name, List<string> Tones)>();
    var byName = new Dictionary<string, int>();
    string group = "";
    foreach (var line in File.ReadLines(file))
    {
        if (line.StartsWith("# group: ")) { group = line[9..].Trim(); continue; }
        if (group == "Component" || !line.Contains("; fully-qualified")) continue;
        var m = Regex.Match(line, @"#\s+(\S+)\s+E\d+\.\d+\s+(.+)$");
        if (!m.Success) continue;
        var (emoji, name) = (m.Groups[1].Value, m.Groups[2].Value.Trim());
        if (name.Contains("skin tone"))
        {
            var t = Regex.Match(name, @"^(.+): (light|medium-light|medium|medium-dark|dark) skin tone$");
            if (t.Success && byName.TryGetValue(t.Groups[1].Value, out var i)) rows[i].Tones.Add(emoji);
            continue;
        }
        byName.TryAdd(name, rows.Count);
        rows.Add((group, emoji, name, []));
    }
    WriteGz("emoji.txt.gz", rows.Select(r => $"{r.Group}\t{r.Emoji}\t{r.Name}\t{string.Join(' ', r.Tones)}"));
}

// ---------------------------------------------------------------------------------------------

/// <summary>
/// English next-word pairs, counted from the Leipzig Corpora Collection's English news 2023 corpus (1M sentences,
/// CC BY 4.0): two listed words next to each other in a sentence, with nothing but a space between them. Per previous
/// word (one of the PairWords most frequent), the 6 most frequent followers seen at least 3 times. Only these counts
/// are kept, never the sentences.
/// </summary>
async Task EnglishPairs(List<(string Word, long Freq)> kept)
{
    const string corpus = "eng_news_2023_1M";
    var tgz = await Fetch($"https://downloads.wortschatz-leipzig.de/corpora/{corpus}.tar.gz", $"leipzig_{corpus}.tar.gz");
    var prevs = kept.Take(PairWords).Select(x => x.Word.ToLowerInvariant()).ToHashSet();
    var listed = kept.Select(x => x.Word.ToLowerInvariant()).ToHashSet();
    var counts = new Dictionary<(string, string), int>();
    var token = new Regex(@"[\p{L}\p{M}'’]+|\S", RegexOptions.Compiled);
    using var gz = new GZipStream(File.OpenRead(tgz), CompressionMode.Decompress);
    using var tar = new TarReader(gz);
    while (tar.GetNextEntry() is { } entry)
    {
        if (!entry.Name.EndsWith("-sentences.txt") || entry.DataStream is null) continue;
        using var reader = new StreamReader(entry.DataStream);
        while (reader.ReadLine() is { } line)
        {
            var text = line[(line.IndexOf('\t') + 1)..].Replace('’', '\'');
            string? prev = null;
            foreach (Match m in token.Matches(text))
            {
                var w = m.Value.ToLowerInvariant().Trim('\'');
                if (!IsWord(w)) { prev = null; continue; } // punctuation breaks the pair
                if (prev is not null && prevs.Contains(prev) && listed.Contains(w) && prev != w)
                    counts[(prev, w)] = counts.GetValueOrDefault((prev, w)) + 1;
                prev = w;
            }
        }
    }
    var top = counts.Where(kv => kv.Value >= 3).GroupBy(kv => kv.Key.Item1)
        .SelectMany(g => g.OrderByDescending(kv => kv.Value).Take(6))
        .Select(kv => (kv.Key.Item1, kv.Key.Item2, kv.Value)).ToList();
    Console.WriteLine($"en: {top.Count} pairs after {top.Select(t => t.Item1).Distinct().Count()} words");
    WritePairs("en", kept, top);
}

async Task<string> Fetch(string url, string name, long? maxBytes = null)
{
    var path = Path.Combine(raw, name);
    if (File.Exists(path)) return path;
    Console.WriteLine($"GET {url}");
    using var req = new HttpRequestMessage(HttpMethod.Get, url);
    if (maxBytes is { } n) req.Headers.Range = new(0, n - 1);
    using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
    res.EnsureSuccessStatusCode();
    await using (var fs = File.Create(path + ".part")) await res.Content.CopyToAsync(fs);
    File.Move(path + ".part", path);
    return path;
}

static bool IsWord(string w) => w.Length > 0 && w.All(c => char.IsLetter(c) ||
    char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark || c is '\'' or '’');

/// <summary>
/// Next-word pairs, "prev&lt;TAB&gt;next&lt;TAB&gt;weight": only between listed words, only after the PairWords most
/// frequent ones. The weight is the list's own f; it only ranks the words that follow one prev.
/// </summary>
void WritePairs(string lang, List<(string Word, long Freq)> kept, List<(string Prev, string Next, int F)> bigrams)
{
    var spelled = kept.ToDictionary(x => x.Word.ToLowerInvariant(), x => x.Word);
    var rank = kept.Take(PairWords).Select((x, i) => (x.Word.ToLowerInvariant(), i)).ToDictionary(x => x.Item1, x => x.i);
    var rows = bigrams
        .Select(b => (Prev: b.Prev.ToLowerInvariant(), Next: b.Next.ToLowerInvariant(), b.F))
        .Where(b => rank.ContainsKey(b.Prev) && spelled.ContainsKey(b.Next) && b.Prev != b.Next)
        .GroupBy(b => (b.Prev, b.Next)).Select(g => (g.Key.Prev, g.Key.Next, F: g.Max(b => b.F)))
        .OrderBy(b => rank[b.Prev]).ThenByDescending(b => b.F).ThenBy(b => b.Next, StringComparer.Ordinal)
        .Select(b => $"{b.Prev}\t{spelled[b.Next]}\t{b.F}").ToList();
    if (rows.Count > 0) WriteGz($"{lang}.next.gz", rows);
}

List<(string Word, long Freq)> WriteWords(string lang, IEnumerable<(string Word, long Freq)> words, int cap)
{
    // One spelling per lower-case form (prefer the lower-case spelling), frequencies summed.
    var byLower = new Dictionary<string, (string Word, long Freq)>();
    foreach (var (w, f) in words.Where(x => IsWord(x.Word)))
    {
        var lower = w.ToLowerInvariant();
        if (byLower.TryGetValue(lower, out var e)) byLower[lower] = (w == lower ? w : e.Word, e.Freq + f);
        else byLower[lower] = (w, f);
    }
    var top = byLower.Values.OrderByDescending(x => x.Freq).Take(cap).ToList();
    WriteGz($"{lang}.txt.gz", top.Select(x => $"{x.Word}\t{x.Freq}"));
    return top;
}

void WriteConv(string name, IEnumerable<(string Reading, string Surface, long Cost)> rows) =>
    WriteGz($"{name}.conv.gz", rows.Select(r => $"{r.Reading}\t{r.Surface}\t{r.Cost}"));

void WriteGz(string name, IEnumerable<string> lines)
{
    var path = Path.Combine(outDir, name);
    using (var gz = new GZipStream(File.Create(path), CompressionLevel.SmallestSize))
    using (var w = new StreamWriter(gz, new UTF8Encoding(false)) { NewLine = "\n" })
        foreach (var l in lines) w.WriteLine(l);
    Console.WriteLine($"{name}: {new FileInfo(path).Length / 1024} KB");
}

static long Cost(long freq) => (long)Math.Round(1000 * (25 - Math.Log(freq + 1)));

static string Katakana(string s) => new(s.Select(c => c is >= 'ぁ' and <= 'ゖ' ? (char)(c + 0x60) : c).ToArray());

static string Toneless(string pinyin)
{
    var d = pinyin.ToLowerInvariant().Normalize(NormalizationForm.FormD).Replace("ü", "v").Replace("ü", "v");
    return new string(d.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && !char.IsDigit(c)).ToArray());
}

static string SerbianToCyrillic(string latin)
{
    var pairs = new (string, string)[] { ("dž", "џ"), ("lj", "љ"), ("nj", "њ") };
    const string from = "abcčćdđefghijklmnoprsštuvzž", to = "абцчћдђефгхијклмнопрсштувзж";
    var s = latin.ToLowerInvariant();
    foreach (var (a, b) in pairs) s = s.Replace(a, b);
    return new string(s.Select(c => from.IndexOf(c) is var i and >= 0 ? to[i] : c).ToArray());
}

static string? Zhuyin(string py)
{
    var whole = new Dictionary<string, string>
    {
        ["zhi"] = "ㄓ", ["chi"] = "ㄔ", ["shi"] = "ㄕ", ["ri"] = "ㄖ", ["zi"] = "ㄗ", ["ci"] = "ㄘ", ["si"] = "ㄙ",
        ["yi"] = "ㄧ", ["ya"] = "ㄧㄚ", ["yo"] = "ㄧㄛ", ["ye"] = "ㄧㄝ", ["yai"] = "ㄧㄞ", ["yao"] = "ㄧㄠ", ["you"] = "ㄧㄡ",
        ["yan"] = "ㄧㄢ", ["yin"] = "ㄧㄣ", ["yang"] = "ㄧㄤ", ["ying"] = "ㄧㄥ", ["yong"] = "ㄩㄥ", ["yu"] = "ㄩ", ["yue"] = "ㄩㄝ",
        ["yuan"] = "ㄩㄢ", ["yun"] = "ㄩㄣ", ["wu"] = "ㄨ", ["wa"] = "ㄨㄚ", ["wo"] = "ㄨㄛ", ["wai"] = "ㄨㄞ", ["wei"] = "ㄨㄟ",
        ["wan"] = "ㄨㄢ", ["wen"] = "ㄨㄣ", ["wang"] = "ㄨㄤ", ["weng"] = "ㄨㄥ", ["er"] = "ㄦ",
    };
    if (whole.TryGetValue(py, out var w)) return w;
    var initials = new (string, string)[]
    {
        ("zh", "ㄓ"), ("ch", "ㄔ"), ("sh", "ㄕ"), ("b", "ㄅ"), ("p", "ㄆ"), ("m", "ㄇ"), ("f", "ㄈ"), ("d", "ㄉ"), ("t", "ㄊ"),
        ("n", "ㄋ"), ("l", "ㄌ"), ("g", "ㄍ"), ("k", "ㄎ"), ("h", "ㄏ"), ("j", "ㄐ"), ("q", "ㄑ"), ("x", "ㄒ"), ("r", "ㄖ"),
        ("z", "ㄗ"), ("c", "ㄘ"), ("s", "ㄙ"),
    };
    var finals = new Dictionary<string, string>
    {
        ["a"] = "ㄚ", ["o"] = "ㄛ", ["e"] = "ㄜ", ["ai"] = "ㄞ", ["ei"] = "ㄟ", ["ao"] = "ㄠ", ["ou"] = "ㄡ", ["an"] = "ㄢ",
        ["en"] = "ㄣ", ["ang"] = "ㄤ", ["eng"] = "ㄥ", ["ong"] = "ㄨㄥ", ["i"] = "ㄧ", ["ia"] = "ㄧㄚ", ["ie"] = "ㄧㄝ",
        ["iao"] = "ㄧㄠ", ["iu"] = "ㄧㄡ", ["ian"] = "ㄧㄢ", ["in"] = "ㄧㄣ", ["iang"] = "ㄧㄤ", ["ing"] = "ㄧㄥ", ["iong"] = "ㄩㄥ",
        ["u"] = "ㄨ", ["ua"] = "ㄨㄚ", ["uo"] = "ㄨㄛ", ["uai"] = "ㄨㄞ", ["ui"] = "ㄨㄟ", ["uan"] = "ㄨㄢ", ["un"] = "ㄨㄣ",
        ["uang"] = "ㄨㄤ", ["ue"] = "ㄩㄝ", ["v"] = "ㄩ", ["ve"] = "ㄩㄝ", ["van"] = "ㄩㄢ", ["vn"] = "ㄩㄣ",
    };
    foreach (var (ini, z) in initials)
    {
        if (!py.StartsWith(ini)) continue;
        var fin = py[ini.Length..];
        if (ini is "j" or "q" or "x" && fin.StartsWith('u')) fin = "v" + fin[1..]; // ju = jü
        return finals.TryGetValue(fin, out var f) ? z + f : null;
    }
    return finals.TryGetValue(py, out var bare) && !py.StartsWith('i') && !py.StartsWith('u') && !py.StartsWith('v') ? bare : null;
}

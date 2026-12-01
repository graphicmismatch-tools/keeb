using System.IO.Compression;
using Keeb.Core;
using Keeb.Core.Composers;
using Layout = Keeb.Core.Layout;

namespace Keeb.App;

/// <summary>
/// Everything keeb persists, as plain files in the app's private dir (shared by the settings app and the IME):
///   settings.json, layouts/NAME.json (user layouts, override built-ins by name),
///   dict/LANG.txt (imported word lists, replace the built-in), conv/NAME.* (imported SKK/CEDICT), learned/LANG.txt.
/// </summary>
public sealed class Store(string dir)
{
    string P(params string[] parts) => Path.Combine([dir, .. parts]);
    string SettingsPath => P("settings.json");

    public DateTime Stamp => new[] { SettingsPath, P("layouts"), P("dict"), P("conv") }
        .Select(p => File.Exists(p) ? File.GetLastWriteTimeUtc(p) : Directory.Exists(p) ? Directory.GetLastWriteTimeUtc(p) : default)
        .Max();

    /// <summary>
    /// Changes when anything a dictionary is built from changes, learned words included (the IME saves them on each
    /// close, and the replace-by-rename touches the folder).
    /// </summary>
    public DateTime DictionaryStamp => new[] { Stamp, Directory.Exists(P("learned")) ? Directory.GetLastWriteTimeUtc(P("learned")) : default }.Max();

    public Settings LoadSettings() =>
        File.Exists(SettingsPath) ? Json.LoadSettings(File.ReadAllText(SettingsPath)) : new Settings { EnabledLayouts = ["qwerty"] };

    public void Save(Settings s) => Write(SettingsPath, Json.Save(s));

    public IEnumerable<string> UserLayoutNames =>
        Directory.Exists(P("layouts")) ? Directory.EnumerateFiles(P("layouts"), "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>().Order() : [];

    public IEnumerable<string> LayoutNames => UserLayoutNames.Union(Json.BuiltinLayoutNames).Order();

    public bool IsUserLayout(string name) => File.Exists(P("layouts", name + ".json"));

    /// <summary>Layouts that type no language of their own: they're grouped under <see cref="OtherLanguage"/>.</summary>
    static readonly HashSet<string> Utility = ["numpad", "symbols"];
    public const string OtherLanguage = "";
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> builtinLanguage = new();

    /// <summary>
    /// The language a layout types, as a primary tag ("en", "zh": Simplified and Traditional together), from its
    /// Language field; "" for utility layouts and for layouts that can't be read.
    /// </summary>
    public string LanguageOf(string name)
    {
        if (Utility.Contains(name) && !IsUserLayout(name)) return OtherLanguage;
        if (!IsUserLayout(name) && builtinLanguage.TryGetValue(name, out var cached)) return cached; // built-ins never change
        string lang;
        try { lang = Layout(name) is { } l ? Words.PrimaryTag(l.Language) : OtherLanguage; }
        catch { lang = OtherLanguage; } // a broken user layout is still listed, so it can be fixed or deleted
        if (!IsUserLayout(name)) builtinLanguage[name] = lang;
        return lang;
    }

    /// <summary>Every layout, grouped by language: groups in order of their English name, Other last.</summary>
    public List<(string Language, List<string> Layouts)> LayoutsByLanguage() =>
        [.. LayoutNames.GroupBy(LanguageOf)
            .OrderBy(g => g.Key == OtherLanguage).ThenBy(g => LanguageName(g.Key).English, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, g.ToList()))];

    /// <summary>A language's own name ("Deutsch") and its English one ("German"); the tag itself when .NET doesn't know it.</summary>
    public static (string Native, string English) LanguageName(string tag)
    {
        if (tag == OtherLanguage) return ("Other", "Other");
        try
        {
            var c = System.Globalization.CultureInfo.GetCultureInfo(tag);
            if (c.ThreeLetterISOLanguageName == "" || c.EnglishName.StartsWith("Unknown")) return (tag, tag);
            // Capitalized like a menu item ("Deutsch"), but not Georgian, whose capitals (Mtavruli) aren't used that way.
            var native = c.NativeName is [var first, .. var rest] && first is not (>= '\u10D0' and <= '\u10FF') ? char.ToUpper(first, c) + rest : c.NativeName;
            return (native, c.EnglishName);
        }
        catch (System.Globalization.CultureNotFoundException) { return (tag, tag); }
    }

    /// <summary>A user layout wins over the built-in of the same name; bases resolve the same way.</summary>
    public Layout? Layout(string name)
    {
        var path = P("layouts", name + ".json");
        if (File.Exists(path)) return Json.LoadLayout(File.ReadAllText(path), Layout);
        return Json.BuiltinLayoutNames.Contains(name) ? Json.BuiltinLayout(name) : null;
    }

    public List<Layout> EnabledLayouts(Settings s)
    {
        var list = s.EnabledLayouts.Select(n => { try { return Layout(n); } catch { return null; } }).OfType<Layout>().ToList();
        return list.Count > 0 ? list : [Json.BuiltinLayout("qwerty")];
    }

    public void Save(Layout layout) => Write(P("layouts", Safe(layout.Name) + ".json"), Json.Save(layout));
    public void DeleteLayout(string name) => File.Delete(P("layouts", name + ".json"));

    /// <summary>Validates before saving so a bad import never breaks the keyboard.</summary>
    public Layout ImportLayout(string json)
    {
        // A keeb layout has layers; anything else is tried as keyboard-layout-editor.com data.
        var layout = json.Contains("\"layers\"") ? Json.LoadLayout(json, Layout) : Kle.Import(json, "kle-" + DateTime.Now.ToString("MMdd-HHmm"));
        if (layout.Validate() is [_, ..] errors) throw new FormatException(string.Join("\n", errors));
        Save(layout);
        return layout;
    }

    // ---- Dictionaries ----

    readonly List<Dictionary> loaded = [];

    /// <summary>For KeyboardState: an imported list or the built-in one, plus the user's learned words.</summary>
    public Dictionary? Dictionary(string language)
    {
        var lang = Words.PrimaryTag(language);
        var imported = P("dict", lang + ".txt");
        var d = File.Exists(imported) ? ParseWordList(File.ReadAllText(imported), lang) : Json.BuiltinDictionary(lang);
        if (d is null) return null;
        if (File.Exists(P("learned", lang + ".txt"))) d.ImportUserWords(File.ReadAllText(P("learned", lang + ".txt")));
        if (File.Exists(P("learned", lang + ".pairs.txt"))) d.ImportPairs(File.ReadAllText(P("learned", lang + ".pairs.txt")), learned: true);
        if (File.Exists(P("learned", lang + ".once.txt"))) d.ImportSeenOnce(File.ReadAllText(P("learned", lang + ".once.txt")));
        d.TrimLearned(); // files from before there were limits
        lock (loaded) { loaded.Add(d); savedVersion.AddOrUpdate(d, d.Version); }
        return d;
    }

    /// <summary>Accepts "word&lt;TAB&gt;freq", "word freq" or AOSP combined ("word=foo,f=123").</summary>
    public static Dictionary ParseWordList(string text, string lang) =>
        text.Contains(" word=") || text.StartsWith("dictionary=") ? Core.Dictionary.ParseAospCombined(text, lang)
        : Core.Dictionary.Parse(text, lang);

    public void ImportWordList(string lang, string text)
    {
        ParseWordList(text, lang); // throws on garbage before we overwrite anything
        Write(P("dict", Words.PrimaryTag(lang) + ".txt"), text);
    }

    readonly System.Runtime.CompilerServices.ConditionalWeakTable<Dictionary, object> savedVersion = [];
    public string LearnedDir => P("learned");
    static readonly object writing = new();
    static Task pending = Task.CompletedTask;

    /// <summary>
    /// Saves the learned words of every dictionary that learned (or forgot) something since it was loaded or last saved,
    /// trimmed to the limits first. The text is taken here; the files are written in the background, in order, so
    /// closing the keyboard doesn't wait on storage.
    /// </summary>
    public void SaveLearned()
    {
        var writes = new List<(string Path, string Text)>();
        lock (loaded)
            foreach (var d in loaded)
            {
                // Also when the last word was forgotten (long-press on a suggestion): the old file must not bring it back.
                if (savedVersion.TryGetValue(d, out var v) && (int)v == d.Version) continue;
                d.TrimLearned();
                writes.Add((P("learned", d.Language + ".txt"), d.ExportUserWords()));
                writes.Add((P("learned", d.Language + ".pairs.txt"), d.ExportUserPairs()));
                writes.Add((P("learned", d.Language + ".once.txt"), d.ExportSeenOnce()));
                savedVersion.AddOrUpdate(d, d.Version);
            }
        if (writes.Count == 0) return;
        lock (writing) pending = pending.ContinueWith(_ => { lock (writing) foreach (var (path, text) in writes) Write(path, text); }, TaskScheduler.Default);
    }

    /// <summary>Waits for learned words being written in the background (tests, and before reading them back).</summary>
    public static void Flush() { Task t; lock (writing) t = pending; t.Wait(); }

    /// <summary>Languages with learned words on disk.</summary>
    public IEnumerable<string> LearnedLanguages =>
        Directory.Exists(P("learned")) ? Directory.EnumerateFiles(P("learned"), "*.txt").Select(Path.GetFileNameWithoutExtension)
            .OfType<string>().Where(n => !n.EndsWith(".pairs") && !n.EndsWith(".once")).Order() : [];

    /// <summary>A language's learned words, as saved by the IME (the words and pairs only, no word list).</summary>
    Dictionary Learned(string lang)
    {
        var d = new Dictionary(lang);
        if (File.Exists(P("learned", lang + ".txt"))) d.ImportUserWords(File.ReadAllText(P("learned", lang + ".txt")));
        if (File.Exists(P("learned", lang + ".pairs.txt"))) d.ImportPairs(File.ReadAllText(P("learned", lang + ".pairs.txt")), learned: true);
        if (File.Exists(P("learned", lang + ".once.txt"))) d.ImportSeenOnce(File.ReadAllText(P("learned", lang + ".once.txt")));
        return d;
    }

    public List<string> LearnedWords(string lang) => [.. Learned(lang).UserWords.OrderByDescending(kv => kv.Value).Select(kv => kv.Key)];

    public void ForgetWord(string lang, string word)
    {
        var d = Learned(lang);
        d.Forget(word);
        Write(P("learned", lang + ".txt"), d.ExportUserWords());
        Write(P("learned", lang + ".pairs.txt"), d.ExportUserPairs());
        Write(P("learned", lang + ".once.txt"), d.ExportSeenOnce());
        Save(LoadSettings()); // bumps Stamp so the IME reloads instead of saving its copy back over this
    }

    public void ForgetLearned()
    {
        Flush();
        if (Directory.Exists(P("learned"))) Directory.Delete(P("learned"), true);
        lock (loaded) loaded.Clear();
        Save(LoadSettings()); // bumps Stamp so the IME (another process) rebuilds instead of saving its in-memory words back
    }

    /// <summary>Imported SKK (ja) / CEDICT (zh-pinyin) file if present, else the bundled table.</summary>
    public ConversionDictionary? Conversion(string name)
    {
        if (File.Exists(P("conv", name + ".skk"))) return ConversionDictionary.ParseSkk(File.ReadAllText(P("conv", name + ".skk")));
        if (File.Exists(P("conv", name + ".cedict"))) return ConversionDictionary.ParseCedict(File.ReadAllText(P("conv", name + ".cedict")));
        return Json.BuiltinConversion(name);
    }

    public void ImportConversion(string name, string format, string text)
    {
        _ = format == "skk" ? ConversionDictionary.ParseSkk(text) : ConversionDictionary.ParseCedict(text);
        Write(P("conv", $"{name}.{format}"), text);
    }

    static string Safe(string name) => string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));

    // ---- Backup ----

    static readonly string[] BackupParts = ["settings.json", "layouts", "dict", "conv", "learned", "clips"];

    // ---- Apps the keyboard opened in, newest first, so the settings app can offer them for per-app settings. ----

    string AppsPath => P("apps.json");
    public List<string> RecentApps() { try { return File.Exists(AppsPath) ? Json.LoadList(File.ReadAllText(AppsPath)) : []; } catch (System.Text.Json.JsonException) { return []; } }
    public void NoteApp(string package)
    {
        var apps = RecentApps();
        if (apps is [var first, ..] && first == package) return;
        apps.Remove(package);
        apps.Insert(0, package);
        Write(AppsPath, Json.Save(apps.Take(15).ToList()));
    }

    // ---- Typing statistics (counts only). Written by the IME; reset by the settings app, which bumps Stamp. ----

    string StatsPath => P("stats.json");
    public Stats LoadStats() { try { return File.Exists(StatsPath) ? Json.LoadStats(File.ReadAllText(StatsPath)) : new(); } catch (System.Text.Json.JsonException) { return new(); } }
    public void SaveStats(Stats stats) => Write(StatsPath, Json.Save(stats));
    public void ResetStats() { SaveStats(new Stats()); Save(LoadSettings()); }

    // ---- Your GIFs: files in gifs/, newest first. Not in cloud backup (they can be big), not in Stamp. ----

    public string GifsDir => P("gifs");

    public List<string> Gifs() =>
        Directory.Exists(GifsDir) ? [.. new DirectoryInfo(GifsDir).EnumerateFiles("*.gif").OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName)] : [];

    /// <summary>Keeps a GIF; refuses anything that isn't one (by its GIF87a/GIF89a header) or is over 20 MB.</summary>
    public string AddGif(Stream gif)
    {
        using var ms = new MemoryStream();
        gif.CopyTo(ms);
        var bytes = ms.ToArray();
        if (bytes.Length < 6 || System.Text.Encoding.ASCII.GetString(bytes, 0, 6) is not ("GIF87a" or "GIF89a")) throw new InvalidDataException("That isn't a GIF.");
        if (bytes.Length > 20_000_000) throw new InvalidDataException("That GIF is over 20 MB.");
        Directory.CreateDirectory(GifsDir);
        var path = Path.Combine(GifsDir, Guid.NewGuid().ToString("N")[..12] + ".gif");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    public void DeleteGif(string path)
    {
        if (Path.GetDirectoryName(Path.GetFullPath(path)) == Path.GetFullPath(GifsDir)) File.Delete(path);
    }

    // ---- Pinned clips: what the user chose to keep. Not in Stamp (only the IME writes them), not in cloud backup. ----

    string PinnedPath => P("clips", "pinned.json");
    public List<string> LoadPinned() { try { return File.Exists(PinnedPath) ? Json.LoadList(File.ReadAllText(PinnedPath)) : []; } catch (System.Text.Json.JsonException) { return []; } }
    public void SavePinned(List<string> pinned) => Write(PinnedPath, Json.Save(pinned));

    /// <summary>Everything above, zipped: settings, the user's layouts, imported lists, learned words and pinned clips.</summary>
    public void Backup(string zipPath)
    {
        Flush();
        File.Delete(zipPath);
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        // Always there, even if no setting was ever changed: it's what marks the file as a keeb backup.
        using (var w = new StreamWriter(zip.CreateEntry("settings.json").Open())) w.Write(Json.Save(LoadSettings()));
        foreach (var part in BackupParts.Skip(1))
        {
            if (Directory.Exists(P(part)))
                foreach (var f in Directory.EnumerateFiles(P(part), "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".tmp")))
                    zip.CreateEntryFromFile(f, Path.GetRelativePath(dir, f).Replace('\\', '/'));
        }
    }

    /// <summary>
    /// Replaces everything with a backup. Refuses anything that isn't one (no settings.json, entries outside the
    /// known parts or the app's folder) before touching a file.
    /// </summary>
    public void Restore(Stream zipStream)
    {
        using var zip = new ZipArchive(zipStream, ZipArchiveMode.Read);
        var files = zip.Entries.Where(e => !e.FullName.EndsWith('/')).ToList();
        if (zip.GetEntry("settings.json") is not { } settings) throw new InvalidDataException("Not a keeb backup: no settings.json.");
        Json.LoadSettings(new StreamReader(settings.Open()).ReadToEnd()); // throws on a broken one
        var root = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
        foreach (var e in files)
            if (!BackupParts.Any(p => e.FullName == p || e.FullName.StartsWith(p + "/")) || !Path.GetFullPath(P(e.FullName)).StartsWith(root))
                throw new InvalidDataException($"Not a keeb backup: unexpected {e.FullName}.");
        // Read it all before deleting anything: a broken entry must not leave the user with nothing.
        var contents = files.OrderBy(e => e.FullName == "settings.json") // settings last: its new time tells the IME to reload
            .Select(e => (e.FullName, Text: new StreamReader(e.Open()).ReadToEnd())).ToList();
        foreach (var part in BackupParts.Skip(1))
            if (Directory.Exists(P(part))) Directory.Delete(P(part), true);
        foreach (var (name, text) in contents) Write(P(name), text);
        lock (loaded) loaded.Clear();
    }

    static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, true); // atomic: the IME never reads a half-written file
    }
}

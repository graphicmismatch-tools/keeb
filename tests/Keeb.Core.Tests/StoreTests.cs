using System.IO.Compression;
using Keeb.App;
using Keeb.Core;

public class StoreTests
{
    static string TempDir() => Directory.CreateTempSubdirectory("keeb-").FullName;

    [Fact]
    public void BackupRestoresEverything()
    {
        var a = new Store(TempDir());
        a.Save(new Settings { EnabledLayouts = ["ko"], Height = 1.3f });
        a.Save(Json.LoadLayout("""{"name":"mine","language":"en","layers":[{"id":"base","rows":["ab"]}]}"""));
        var en = a.Dictionary("en")!;
        en.Learn("zorblax", confirmed: true);
        a.SaveLearned();
        Store.Flush();
        a.SavePinned(["line one\nline two"]);
        var zip = Path.Combine(TempDir(), "backup.zip");
        a.Backup(zip);

        var b = new Store(TempDir());
        b.Save(new Settings { EnabledLayouts = ["qwerty"] });
        using (var s = File.OpenRead(zip)) b.Restore(s);
        Assert.Equal(["ko"], b.LoadSettings().EnabledLayouts);
        Assert.Equal(1.3f, b.LoadSettings().Height);
        Assert.True(b.IsUserLayout("mine"));
        Assert.Contains("zorblax", b.LearnedWords("en"));
        Assert.Equal(["line one\nline two"], b.LoadPinned());
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("layouts/../../evil.txt")]
    [InlineData("somewhere/else.txt")]
    public void RestoreRefusesStrangeEntries(string entry)
    {
        var zip = Path.Combine(TempDir(), "bad.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("settings.json").Open())) w.Write(Json.Save(new Settings()));
            using (var w = new StreamWriter(z.CreateEntry(entry).Open())) w.Write("x");
        }
        var dir = TempDir();
        var store = new Store(dir);
        store.Save(new Settings { EnabledLayouts = ["ko"] });
        using var s = File.OpenRead(zip);
        Assert.Throws<InvalidDataException>(() => store.Restore(s));
        Assert.Equal(["ko"], store.LoadSettings().EnabledLayouts); // nothing touched
    }

    [Fact]
    public void RestoreRefusesANonBackup()
    {
        var zip = Path.Combine(TempDir(), "other.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create)) z.CreateEntry("layouts/a.json");
        using var s = File.OpenRead(zip);
        Assert.Throws<InvalidDataException>(() => new Store(TempDir()).Restore(s));
    }

    [Fact]
    public void AFreshInstallBacksUpAndRestores()
    {
        var zip = Path.Combine(TempDir(), "fresh.zip");
        new Store(TempDir()).Backup(zip); // nothing was ever saved
        using var s = File.OpenRead(zip);
        var b = new Store(TempDir());
        b.Restore(s);
        Assert.Equal(["qwerty"], b.LoadSettings().EnabledLayouts);
    }
}

public class DictionaryStampTests
{
    [Fact]
    public void SavingLearnedWordsChangesTheStamp()
    {
        var store = new Store(Directory.CreateTempSubdirectory("keeb-").FullName);
        var before = store.DictionaryStamp;
        Thread.Sleep(20);
        store.Dictionary("en")!.Learn("zorblax");
        store.SaveLearned();
        Store.Flush();
        Assert.NotEqual(before, store.DictionaryStamp);
        var mid = store.DictionaryStamp;
        Thread.Sleep(20);
        store.Dictionary("en")!.Learn("quibbet");
        store.SaveLearned();
        Store.Flush();
        Assert.NotEqual(mid, store.DictionaryStamp); // a rewrite, not only the first file
    }

    [Fact]
    public void OnlyChangedWordsAreSaved()
    {
        var store = new Store(Directory.CreateTempSubdirectory("keeb-").FullName);
        store.Dictionary("en")!.Learn("zorblax");
        store.SaveLearned();
        Store.Flush();
        var file = Path.Combine(store.LearnedDir, "en.txt");
        var first = File.GetLastWriteTimeUtc(file);
        Thread.Sleep(20);
        store.SaveLearned(); // nothing new: no write
        Store.Flush();
        Assert.Equal(first, File.GetLastWriteTimeUtc(file));
    }
}

public class LayoutGroupTests
{
    [Fact]
    public void EveryLayoutIsInItsLanguage()
    {
        var store = new Store(Directory.CreateTempSubdirectory("keeb-").FullName);
        store.Save(Json.LoadLayout("""{"name":"mine","language":"de-CH","layers":[{"id":"base","rows":["ab"]}]}"""));
        var groups = store.LayoutsByLanguage();
        var of = groups.SelectMany(g => g.Layouts.Select(l => (l, g.Language))).ToDictionary(x => x.l, x => x.Language);
        Assert.Equal(store.LayoutNames.Count(), of.Count); // each layout once
        Assert.Equal("en", of["qwerty"]);
        Assert.Equal("en", of["thumbkey-en"]);
        Assert.Equal("fr", of["azerty"]);
        Assert.Equal("de", of["qwertz"]);
        Assert.Equal("de", of["mine"]);
        Assert.Equal("zh", of["zh-zhuyin"]); // Traditional and Simplified together
        Assert.Equal("zh", of["zh-pinyin"]);
        Assert.Equal(Store.OtherLanguage, of["numpad"]);
        Assert.Equal(Store.OtherLanguage, groups[^1].Language); // Other last
        Assert.All(groups.SkipLast(1), g => Assert.NotEqual(g.Language, Store.LanguageName(g.Language).English)); // every language has a name
        Assert.Equal(("Deutsch", "German"), Store.LanguageName("de"));
        Assert.Equal("ქართული", Store.LanguageName("ka").Native); // Georgian isn't capitalized
    }
}

public class GifStoreTests
{
    [Fact]
    public void KeepsOnlyGifs()
    {
        var store = new Store(Directory.CreateTempSubdirectory("keeb-").FullName);
        var path = store.AddGif(new MemoryStream([.. "GIF89a"u8, 1, 2, 3]));
        Assert.Equal([path], store.Gifs());
        Assert.Throws<InvalidDataException>(() => store.AddGif(new MemoryStream("<html>"u8.ToArray())));
        store.DeleteGif("/etc/passwd"); // outside gifs/: ignored
        store.DeleteGif(path);
        Assert.Empty(store.Gifs());
    }

    [Fact]
    public void RemembersTheGifFolder()
    {
        var store = new Store(Directory.CreateTempSubdirectory("keeb-").FullName);
        const string tree = "content://com.android.externalstorage.documents/tree/primary%3APictures%2FGIFs";
        Assert.Null(store.LoadSettings().GifFolder);
        store.Save(new Settings { GifFolder = tree });
        Assert.Equal(tree, store.LoadSettings().GifFolder);
    }
}

public class GiphyTests
{
    [Fact]
    public void CacheKeepsTheNewestUnderTheLimit()
    {
        var dir = Directory.CreateTempSubdirectory("keeb-").FullName;
        Directory.CreateDirectory(Path.Combine(dir, "folder"));
        File.WriteAllBytes(Path.Combine(dir, "folder", "copy.gif"), new byte[500]); // the GIF folder's copies aren't this cache's
        for (int i = 0; i < 5; i++)
        {
            var f = Path.Combine(dir, $"{i}.gif");
            File.WriteAllBytes(f, new byte[100]);
            File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddMinutes(i - 10)); // 4 is the newest
        }
        Giphy.Prune(dir, 250);
        Assert.Equal(["3.gif", "4.gif"], Directory.GetFiles(dir).Select(Path.GetFileName).Order());
        Assert.True(File.Exists(Path.Combine(dir, "folder", "copy.gif")));
    }

    [Fact]
    public void ReadsTheResponse()
    {
        // The shape of a GIPHY search response, trimmed to what keeb reads.
        using var doc = System.Text.Json.JsonDocument.Parse("""
            {"data":[
              {"id":"a1","title":"Cat","url":"https://giphy.com/gifs/a1","images":{
                "fixed_width_small":{"url":"https://media.giphy.com/a1/100w.gif"},
                "fixed_width":{"url":"https://media.giphy.com/a1/200w.gif"}}},
              {"id":"broken","images":{}}
            ],"meta":{"status":200}}
            """);
        var gifs = Giphy.Parse(doc.RootElement);
        var g = Assert.Single(gifs);
        Assert.Equal(("a1", "Cat", "https://media.giphy.com/a1/100w.gif", "https://media.giphy.com/a1/200w.gif", "https://giphy.com/gifs/a1"),
            (g.Id, g.Title, g.PreviewUrl, g.GifUrl, g.PageUrl));
        Assert.Empty(Giphy.Parse(System.Text.Json.JsonDocument.Parse("{}").RootElement));
    }
}

public class GiphyKeyTests
{
    const string Key = "aBcD1234eFgH5678iJkL9012mNoP3456"; // 32 letters and digits, like GIPHY's (not a real key)

    [Theory]
    [InlineData(Key)]
    [InlineData("  " + Key + "\n")]
    [InlineData("\"" + Key + "\"")]
    [InlineData("https://api.giphy.com/v1/gifs/trending?api_key=" + Key + "&limit=25")]
    public void PastedKeysAreCleaned(string pasted) => Assert.Equal(Key, Giphy.CleanKey(pasted));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("not a key at all, just some text I had copied")]
    [InlineData("aBcD1234eFgH5678iJkL9012mNoP345!")]
    public void OtherTextIsRefused(string? pasted) => Assert.Null(Giphy.CleanKey(pasted));
}

public class KeyTimeTests
{
    [Fact]
    public void KeyTimesAreKeptPerDayForTwoWeeks()
    {
        var s = new Stats();
        var day = new DateTime(2026, 12, 1);
        s.NoteKeyTime(day, 2);
        s.NoteKeyTime(day, 20);
        Assert.Equal(11, s.KeyTimes["2026-12-01"].AverageMs, 3);
        Assert.Equal(1, s.KeyTimes["2026-12-01"].Slow);
        for (int i = 1; i <= 20; i++) s.NoteKeyTime(day.AddDays(i), 1);
        Assert.Equal(Stats.KeyTimeDays, s.KeyTimes.Count);
        Assert.False(s.KeyTimes.ContainsKey("2026-12-01")); // the oldest went
        var back = Json.LoadStats(Json.Save(s));
        Assert.Equal(1, back.KeyTimes["2026-12-21"].Keys);
    }
}

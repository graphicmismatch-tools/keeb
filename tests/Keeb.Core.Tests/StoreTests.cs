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
        en.Learn("zorblax");
        a.SaveLearned();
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
        Assert.NotEqual(before, store.DictionaryStamp);
        var mid = store.DictionaryStamp;
        Thread.Sleep(20);
        store.Dictionary("en")!.Learn("quibbet");
        store.SaveLearned();
        Assert.NotEqual(mid, store.DictionaryStamp); // a rewrite, not only the first file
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

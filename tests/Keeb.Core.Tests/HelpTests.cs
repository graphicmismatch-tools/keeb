using System.Text.RegularExpressions;
using Keeb.Core;

public class HelpTests
{
    static string Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Keeb.App"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("repo root");
    }

    [Fact]
    public void EveryTopicThePhoneEditorUsesExists()
    {
        var used = Directory.EnumerateFiles(Path.Combine(Repo(), "src", "Keeb.App"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"(?:\.Help|UI\.Explain|Help\.Get)\(""([a-z-]+)""\)|(?:Field|ActionField|Section)\(""[^""]*"",\s*""([a-z-]+)""")
                .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value))
            .Distinct().ToList();
        Assert.True(used.Count > 40, $"only {used.Count} help ids found");
        Assert.All(used, id => Assert.True(Help.Topics.ContainsKey(id), $"no help topic '{id}'"));
        foreach (var (name, _, _) in LabelScale.Parts) Assert.True(Help.Topics.ContainsKey("scale-" + name.ToLowerInvariant()));
    }

    [Fact]
    public void TopicsAreShort()
    {
        Assert.All(Help.Topics, t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Value.Title));
            Assert.InRange(t.Value.Text.Length, 20, 320); // a sentence or two, not a manual
            Assert.EndsWith(".", t.Value.Text.TrimEnd(')'));
        });
        Assert.Throws<KeyNotFoundException>(() => Help.Get("no-such-thing"));
    }

    [Fact]
    public void EveryPaletteActionIsExplained()
    {
        var layout = Json.BuiltinLayout("qwerty");
        Assert.All(Keycodes.For(layout).SelectMany(g => g.Actions), a => Assert.False(string.IsNullOrEmpty(Help.Explain(a)), ActionSyntax.Format(a)));
        Assert.Equal("Shows the nav layer while held.", Help.Explain(new LayerAction(LayerMode.MO, "nav")));
    }
}

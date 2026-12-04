using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Keeb.Core.Composers;

namespace Keeb.Core;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    AllowTrailingCommas = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowOutOfOrderMetadataProperties = true)]
[JsonSerializable(typeof(Layout))]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(Stats))]
[JsonSerializable(typeof(KeyTime))]
[JsonSerializable(typeof(TranslitTable))]
[JsonSerializable(typeof(VietTable))]
public partial class KeebJsonContext : JsonSerializerContext;

/// <summary>Load/save helpers plus access to the embedded Layouts/*.json, Dict/*.txt and Composers/*.json.</summary>
public static class Json
{
    static readonly Assembly Asm = typeof(Json).Assembly;
    static KeebJsonContext Ctx => KeebJsonContext.Default;

    /// <summary>
    /// Parses a layout and resolves its Base (by default against the built-in layouts), so the result is self-contained:
    /// Base is null and no row is null.
    /// </summary>
    public static Layout LoadLayout(string json, Func<string, Layout?>? resolveBase = null)
    {
        var layout = JsonSerializer.Deserialize(json, Ctx.Layout) ?? throw new JsonException("empty layout");
        resolveBase ??= name => BuiltinLayoutNames.Contains(name) ? BuiltinLayout(name) : null;
        if (layout.Base is null)
        {
            foreach (var l in layout.AllLayers) l.Rows.RemoveAll(r => r is null);
            return layout;
        }
        var parent = resolveBase(layout.Base) ?? throw new JsonException($"base layout '{layout.Base}' not found");
        var merged = JsonSerializer.Deserialize(Save(parent), Ctx.Layout)!; // deep copy of the resolved parent
        Merge(merged.Layers, layout.Layers);
        if (layout.Landscape is not null) Merge(merged.Landscape ??= [], layout.Landscape);
        merged.Name = layout.Name;
        merged.Language = layout.Language;
        merged.Font = layout.Font ?? merged.Font;
        merged.Composer = layout.Composer ?? merged.Composer;
        merged.Theme = layout.Theme ?? merged.Theme;
        merged.KeyMargin = layout.KeyMargin ?? merged.KeyMargin;
        merged.KeyPadding = layout.KeyPadding ?? merged.KeyPadding;
        merged.LabelScale = layout.LabelScale ?? merged.LabelScale;
        foreach (var (k, v) in layout.Accents) merged.Accents[k] = v;
        foreach (var (k, v) in layout.Shifted) merged.Shifted[k] = v;
        merged.Combos.AddRange(layout.Combos);
        merged.Leaders.AddRange(layout.Leaders);
        merged.Chords.AddRange(layout.Chords);
        merged.Base = null;
        return merged;

        // A layer with a known id replaces rows by index (a null row keeps the base row); a new id is added.
        static void Merge(List<Layer> into, List<Layer> from)
        {
            foreach (var layer in from)
            {
                if (into.Find(l => l.Id == layer.Id) is not { } target) { layer.Rows.RemoveAll(r => r is null); into.Add(layer); continue; }
                for (int i = 0; i < layer.Rows.Count; i++)
                    if (layer.Rows[i] is { } row)
                    {
                        if (i < target.Rows.Count) target.Rows[i] = row;
                        else target.Rows.Add(row);
                    }
            }
        }
    }
    public static string Save(Layout layout) => JsonSerializer.Serialize(layout, Ctx.Layout);

    public static Settings LoadSettings(string json) => JsonSerializer.Deserialize(json, Ctx.Settings) ?? new();
    public static string Save(Settings settings) => JsonSerializer.Serialize(settings, Ctx.Settings);
    public static Stats LoadStats(string json) => JsonSerializer.Deserialize(json, Ctx.Stats) ?? new();
    public static string Save(Stats stats) => JsonSerializer.Serialize(stats, Ctx.Stats);
    public static List<string> LoadList(string json) => JsonSerializer.Deserialize(json, Ctx.ListString) ?? [];
    public static string Save(List<string> list) => JsonSerializer.Serialize(list, Ctx.ListString);

    /// <summary>Names of embedded resources, e.g. "Layouts/qwerty.json".</summary>
    public static IEnumerable<string> Resources => Asm.GetManifestResourceNames();

    /// <summary>Embedded resource text, or null if it doesn't exist. Path like "Dict/en.txt"; "X.gz" is found and unzipped too.</summary>
    public static string? Resource(string path)
    {
        using var s = Asm.GetManifestResourceStream(path);
        if (s is not null) return new StreamReader(s).ReadToEnd();
        using var gz = Asm.GetManifestResourceStream(path + ".gz");
        return gz is null ? null : new StreamReader(new GZipStream(gz, CompressionMode.Decompress)).ReadToEnd();
    }

    public static IEnumerable<string> BuiltinLayoutNames =>
        Resources.Where(r => r.StartsWith("Layouts/")).Select(r => r[8..^5]).Order();

    public static Layout BuiltinLayout(string name) =>
        LoadLayout(Resource($"Layouts/{name}.json") ?? throw new FileNotFoundException(name));

    public static List<Layout> BuiltinLayouts() => [.. BuiltinLayoutNames.Select(BuiltinLayout)];

    /// <summary>The bundled dictionary for a language ("en"), or null if none ships.</summary>
    public static Dictionary? BuiltinDictionary(string language)
    {
        var lang = Words.PrimaryTag(language);
        if (Resource($"Dict/{lang}.txt") is not { } text) return null;
        var d = Dictionary.Parse(text, lang);
        if (Resource($"Dict/{lang}.next") is { } next) d.ImportPairs(next);
        return d;
    }

    /// <summary>A bundled conversion dictionary: "ja" (kana→kanji), "zh-pinyin", "zh-cangjie". Null if none ships.</summary>
    public static ConversionDictionary? BuiltinConversion(string name) =>
        Resource($"Dict/{name}.conv") is { } text ? ConversionDictionary.ParseTsv(text) : null;

    internal static VietTable VietTable(string name) =>
        JsonSerializer.Deserialize(ComposerText(name), Ctx.VietTable)!;
    internal static Dictionary<string, string> ComposerMap(string name) =>
        JsonSerializer.Deserialize(ComposerText(name), Ctx.DictionaryStringString)!;
    internal static TranslitTable TranslitTable(string name) =>
        JsonSerializer.Deserialize(ComposerText(name), Ctx.TranslitTable)!;
    static string ComposerText(string name) =>
        Resource($"Composers/{name}.json") ?? throw new FileNotFoundException($"composer table {name}");
}

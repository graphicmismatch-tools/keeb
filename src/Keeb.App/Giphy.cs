using System.Text.Json;

namespace Keeb.App;

/// <summary>
/// GIF search on GIPHY, for the GIF panel. Only used when online GIFs are switched on (Settings.OnlineGifs) with the
/// user's own API key, never in password fields or incognito (KeyboardState.CanSearchGifs). It sends the search words
/// and the key to api.giphy.com, and nothing else; results are rated G.
/// </summary>
public static class Giphy
{
    public sealed record Gif(string Id, string Title, string PreviewUrl, string GifUrl, string PageUrl);

    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Where to get a key: GIPHY's developer dashboard (a free account, then Create an API Key).</summary>
    public const string KeyPage = "https://developers.giphy.com/dashboard/";

    /// <summary>
    /// A pasted key, cleaned up: spaces, quotes and line breaks dropped, and the key taken out of a pasted
    /// "api_key=…" URL. Null when what's left doesn't look like a GIPHY key (letters and digits, 20 to 64 of them;
    /// GIPHY's are 32). keeb never ships or fetches a key of its own: each user pastes theirs.
    /// </summary>
    public static string? CleanKey(string? pasted)
    {
        if (pasted is null) return null;
        var s = pasted.Trim().Trim('"', '\'', '`');
        if (System.Text.RegularExpressions.Regex.Match(s, @"api_key=([A-Za-z0-9]+)") is { Success: true } m) s = m.Groups[1].Value;
        s = string.Concat(s.Where(c => !char.IsWhiteSpace(c)));
        return s.Length is >= 20 and <= 64 && s.All(char.IsAsciiLetterOrDigit) ? s : null;
    }

    /// <summary>Trending GIFs for an empty query, else search results.</summary>
    public static async Task<List<Gif>> Find(string key, string query, CancellationToken ct = default)
    {
        var url = query.Length == 0
            ? $"https://api.giphy.com/v1/gifs/trending?api_key={Uri.EscapeDataString(key)}&limit=30&rating=g"
            : $"https://api.giphy.com/v1/gifs/search?api_key={Uri.EscapeDataString(key)}&q={Uri.EscapeDataString(query)}&limit=30&rating=g&lang=en";
        using var res = await http.GetAsync(url, ct);
        if ((int)res.StatusCode is 401 or 403) throw new InvalidOperationException("GIPHY refused the API key. Check it in keeb → Emoji & GIFs.");
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        return Parse(doc.RootElement);
    }

    /// <summary>The GIFs in a GIPHY response: a small preview to show, the full GIF to send, and its GIPHY page.</summary>
    public static List<Gif> Parse(JsonElement root)
    {
        var list = new List<Gif>();
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return list;
        foreach (var g in data.EnumerateArray())
        {
            if (!g.TryGetProperty("images", out var images)) continue;
            string? Url(string kind) => images.TryGetProperty(kind, out var i) && i.TryGetProperty("url", out var u) ? u.GetString() : null;
            var preview = Url("fixed_width_small") ?? Url("fixed_width") ?? Url("downsized");
            var gif = Url("fixed_width") ?? Url("downsized") ?? Url("original");
            if (preview is null || gif is null) continue;
            list.Add(new Gif(g.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "", g.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "",
                preview, gif, g.TryGetProperty("url", out var page) ? page.GetString() ?? gif : gif));
        }
        return list;
    }

    /// <summary>Most the GIPHY cache keeps; past it, the least recently used files go (each search adds 30 previews).</summary>
    public const long CacheLimit = 40_000_000;

    /// <summary>
    /// Trims the cache to <paramref name="limit"/> bytes, least recently used first. Only its own files: the GIF folder's
    /// copies live in a subfolder with their own clean-up.
    /// </summary>
    public static void Prune(string cacheDir, long limit = CacheLimit)
    {
        if (!Directory.Exists(cacheDir)) return;
        var files = new DirectoryInfo(cacheDir).EnumerateFiles().OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        long kept = 0;
        foreach (var f in files)
        {
            kept += f.Length;
            bool stale = f.Name.EndsWith(".part") && f.LastWriteTimeUtc < DateTime.UtcNow.AddMinutes(-1); // a download that died
            if (kept > limit || stale) try { f.Delete(); } catch (IOException) { }
        }
    }

    /// <summary>Downloads one file (a preview or a GIF) into the cache, once; a cached one counts as just used.</summary>
    public static async Task<string> Download(string url, string cacheDir, CancellationToken ct = default)
    {
        Directory.CreateDirectory(cacheDir);
        var name = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(url)))[..16] + ".gif";
        var path = Path.Combine(cacheDir, name);
        if (File.Exists(path)) { try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); } catch (IOException) { } return path; }
        var bytes = await http.GetByteArrayAsync(url, ct);
        await File.WriteAllBytesAsync(path + ".part", bytes, ct);
        File.Move(path + ".part", path, true);
        return path;
    }
}

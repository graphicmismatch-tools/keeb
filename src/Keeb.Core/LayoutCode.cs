using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Keeb.Core;

/// <summary>
/// A layout as text for QR codes: its JSON, deflated, in base64url, cut into parts that fit one code each.
/// Each part reads "KEEB1 i/n id payload", where id is a checksum of the whole, so parts can be scanned in any order,
/// from several codes in one picture, and parts of two different layouts never mix.
/// </summary>
public static class LayoutCode
{
    public const string Prefix = "KEEB1";
    /// <summary>Payload characters per code: about a version 25 QR at medium error correction, still easy to read from a screen.</summary>
    public const int PartChars = 1000;

    public static List<string> Encode(Layout layout, int partChars = PartChars)
    {
        var json = Encoding.UTF8.GetBytes(Json.Save(layout));
        using var ms = new MemoryStream();
        using (var z = new DeflateStream(ms, CompressionLevel.SmallestSize)) z.Write(json); // Deflate, not Brotli: the web editor runs in WebAssembly, which has no Brotli
        var data = Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var id = Id(data);
        var chunks = data.Chunk(partChars).Select(c => new string(c)).ToList();
        return [.. chunks.Select((c, i) => $"{Prefix} {i + 1}/{chunks.Count} {id} {c}")];
    }

    /// <summary>Whether a scanned text is one of these parts (not some other QR code in the picture).</summary>
    public static bool IsPart(string text) => text.StartsWith(Prefix + " ");

    /// <summary>
    /// The layout from its parts, in any order, duplicates allowed, other codes ignored. Throws FormatException when
    /// parts are missing (naming which), or when they come from more than one layout.
    /// </summary>
    public static Layout Decode(IEnumerable<string> scanned, Func<string, Layout?>? resolveBase = null)
    {
        var parts = new Dictionary<int, string>();
        int total = 0;
        string? id = null;
        foreach (var text in scanned.Where(IsPart))
        {
            var f = text.Split(' ', 4);
            if (f.Length != 4 || f[1].Split('/') is not [var a, var b] || !int.TryParse(a, out var i) || !int.TryParse(b, out var n) || i < 1 || i > n)
                throw new FormatException("a keeb QR code is damaged");
            if (id is not null && (f[2] != id || n != total)) throw new FormatException("the codes come from more than one layout: scan one layout at a time");
            (id, total) = (f[2], n);
            parts[i] = f[3];
        }
        if (id is null) throw new FormatException("no keeb QR codes found");
        var missing = Enumerable.Range(1, total).Where(i => !parts.ContainsKey(i)).ToList();
        if (missing.Count > 0) throw new FormatException($"missing code{(missing.Count == 1 ? "" : "s")} {string.Join(", ", missing)} of {total}");
        var data = string.Concat(Enumerable.Range(1, total).Select(i => parts[i]));
        if (Id(data) != id) throw new FormatException("the codes don't add up: scan them again");
        var b64 = data.Replace('-', '+').Replace('_', '/');
        b64 += new string('=', (4 - b64.Length % 4) % 4);
        using var z = new DeflateStream(new MemoryStream(Convert.FromBase64String(b64)), CompressionMode.Decompress);
        using var reader = new StreamReader(z, Encoding.UTF8);
        return Json.LoadLayout(reader.ReadToEnd(), resolveBase);
    }

    static string Id(string data) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(data)))[..8].ToLowerInvariant();
}

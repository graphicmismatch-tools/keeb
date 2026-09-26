using System.Globalization;

namespace Keeb.Core.Composers;

/// <summary>X11-style compose / dead keys: a table of sequences (' e → é). Text that can't start or continue one passes through.</summary>
public sealed class ComposeKey(Dictionary<string, string> table) : IComposer
{
    string buffer = "";

    public string Composing => buffer;

    bool IsPrefix(string s) => table.Keys.Any(k => k.Length > s.Length && k.StartsWith(s, StringComparison.Ordinal));

    public string Input(string text, long ms)
    {
        var commit = "";
        foreach (char c in text)
        {
            var seq = buffer + c;
            if (IsPrefix(seq)) buffer = seq;
            else if (table.TryGetValue(seq, out var result)) { commit += result; buffer = ""; }
            else if (buffer.Length > 0) { commit += Flush(); commit += Input(c.ToString(), ms); }
            else commit += c;
        }
        return commit;
    }

    public bool Backspace()
    {
        if (buffer.Length == 0) return false;
        buffer = buffer[..^1];
        return true;
    }

    public string Flush()
    {
        var s = table.GetValueOrDefault(buffer, buffer);
        buffer = "";
        return s;
    }
}

/// <summary>Morse: "." and "-" build a code; it commits after TimeoutMs of silence, or on space. Space with nothing pending is a space.</summary>
public sealed class Morse(Dictionary<string, string> table) : IComposer
{
    public int TimeoutMs { get; set; } = 800;
    string code = "";
    long last;

    public string Composing => code;
    public bool ShiftsOutput => true;

    public string Input(string text, long ms)
    {
        var commit = "";
        foreach (char c in text)
        {
            if (c is '.' or '-' or '·' or '−') { code += c is '.' or '·' ? '.' : '-'; last = ms; }
            else if (c == ' ' && code.Length > 0) commit += Flush();
            else commit += Flush() + c;
        }
        return commit;
    }

    public string Tick(long ms) => code.Length > 0 && ms - last >= TimeoutMs ? Flush() : "";

    public bool Backspace()
    {
        if (code.Length == 0) return false;
        code = code[..^1];
        return true;
    }

    /// <summary>Unknown codes are dropped, like Gboard.</summary>
    public string Flush()
    {
        var s = table.GetValueOrDefault(code, "");
        code = "";
        return s;
    }
}

/// <summary>Unicode hex entry: hex digits, then space, enter or any other key commits the code point.</summary>
public sealed class UnicodeHex : IComposer
{
    string hex = "";

    /// <summary>True once the code point was committed; KeyboardState then leaves hex mode.</summary>
    public bool Done { get; private set; }

    public string Composing => Done ? "" : "U+" + hex;

    public string Input(string text, long ms)
    {
        var commit = "";
        foreach (char c in text)
        {
            if (Done) commit += c;
            else if (Uri.IsHexDigit(c) && hex.Length < 6) hex += char.ToUpperInvariant(c);
            else commit += Flush() + (c == ' ' ? "" : c.ToString());
        }
        return commit;
    }

    public bool Backspace()
    {
        if (hex.Length == 0) return false;
        hex = hex[..^1];
        return true;
    }

    public string Flush()
    {
        Done = true;
        bool ok = int.TryParse(hex, NumberStyles.HexNumber, null, out var cp) && cp is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF);
        hex = "";
        return ok ? char.ConvertFromUtf32(cp) : "";
    }
}

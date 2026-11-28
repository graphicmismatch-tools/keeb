using System.Text;
using System.Text.Json;

namespace Keeb.Core;

/// <summary>
/// Imports a keyboard-layout-editor.com layout (its "Raw data" or downloaded JSON) as a one-layer keeb layout. Each row
/// becomes a row; a key's width (w) and gaps (x) carry over; legends become keys: the bottom legend is what the key types,
/// a different top legend becomes its Shift override ("!" over "1"), and names like Shift, Backspace, Enter, Tab, Ctrl,
/// arrows and F-keys become those keys. Heights, offsets down (y) and rotation are ignored.
/// </summary>
public static class Kle
{
    public static Layout Import(string text, string name = "kle")
    {
        using var doc = JsonDocument.Parse(Normalize(text), new JsonDocumentOptions { AllowTrailingCommas = true });
        var layout = new Layout { Name = name };
        var layer = new Layer { Id = "base" };
        var root = doc.RootElement;
        // One row of Raw data is a bare array of keys; several are an array of rows.
        var rows = root.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.Array) ? root.EnumerateArray().ToList() : [root];
        foreach (var rowEl in rows)
        {
            if (rowEl.ValueKind != JsonValueKind.Array) continue; // the metadata object
            var row = new Row();
            float w = 1;
            foreach (var item in rowEl.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object)
                {
                    if (item.TryGetProperty("x", out var x) && x.TryGetSingle(out var gap) && gap > 0) row.Keys.Add(new Key { Width = gap });
                    if (item.TryGetProperty("w", out var wEl) && wEl.TryGetSingle(out var ww)) w = ww;
                    continue;
                }
                if (item.ValueKind != JsonValueKind.String) continue;
                var key = KeyFor(item.GetString()!, w, layout);
                key.Width = w;
                row.Keys.Add(key);
                w = 1; // w applies to the next key only
            }
            if (row.Keys.Count > 0) layer.Rows.Add(row);
        }
        if (layer.Rows.Count == 0) throw new FormatException("no keys found: paste KLE's Raw data or its downloaded JSON");
        layout.Layers.Add(layer);
        return layout;
    }

    static Key KeyFor(string legend, float width, Layout layout)
    {
        // Legends are by position, top-left first; empty lines are unused positions.
        var parts = legend.Split('\n').Select(p => System.Net.WebUtility.HtmlDecode(p).Trim()).Where(p => p.Length > 0).ToList();
        if (parts.Count == 0) return width >= 3 ? new Key { Tap = new SpaceAction() } : new Key { Label = "", Tap = new NoneAction() };
        var main = parts[^1];
        if (Named(main) is { } special) return new Key { Tap = special };
        if (main.Length == 1 && char.IsLetter(main[0])) return Key.Plain(main.ToLowerInvariant());
        var key = Words.Graphemes(main).Count == 1 ? Key.Plain(main) : new Key { Label = main, Tap = new NoneAction() };
        if (parts.Count > 1 && key.Tap is TextAction && Words.Graphemes(parts[0]).Count == 1 && parts[0] != main) layout.Shifted[main] = parts[0];
        return key;
    }

    static KeyAction? Named(string legend) => legend.ToLowerInvariant().Replace(" ", "") switch
    {
        "shift" or "⇧" => new ShiftAction(),
        "capslock" or "caps" or "⇪" => new CapsLockAction(),
        "backspace" or "bksp" or "back" or "⌫" => new BackspaceAction(),
        "enter" or "return" or "⏎" or "↵" => new EnterAction(),
        "space" or "spacebar" => new SpaceAction(),
        "tab" or "⇥" => new KeyCodeAction(KeyCode.Tab),
        "esc" or "escape" => new KeyCodeAction(KeyCode.Esc),
        "del" or "delete" or "⌦" => new KeyCodeAction(KeyCode.Delete),
        "ins" or "insert" => new KeyCodeAction(KeyCode.Insert),
        "home" => new KeyCodeAction(KeyCode.Home), "end" => new KeyCodeAction(KeyCode.End),
        "pgup" or "pageup" => new KeyCodeAction(KeyCode.PageUp), "pgdn" or "pagedown" => new KeyCodeAction(KeyCode.PageDown),
        "←" or "left" => new KeyCodeAction(KeyCode.Left), "→" or "right" => new KeyCodeAction(KeyCode.Right),
        "↑" or "up" => new KeyCodeAction(KeyCode.Up), "↓" or "down" => new KeyCodeAction(KeyCode.Down),
        "ctrl" or "control" or "⌃" => new ModifierAction(Mods.Ctrl),
        "alt" or "option" or "⌥" or "altgr" => new ModifierAction(Mods.Alt),
        "win" or "cmd" or "command" or "super" or "meta" or "⌘" => new ModifierAction(Mods.Meta),
        ['f', .. var n] when int.TryParse(n, out var f) && f is >= 1 and <= 12 => new KeyCodeAction(KeyCode.F1 + (f - 1)),
        _ => null,
    };

    /// <summary>
    /// KLE's Raw data is JavaScript, not JSON: the rows aren't wrapped in [ ] and property names aren't quoted
    /// ({w:1.5}). Quote bare names outside strings and wrap the rows.
    /// </summary>
    static string Normalize(string text)
    {
        var sb = new StringBuilder();
        bool inString = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (inString)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < text.Length) sb.Append(text[++i]);
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') { inString = true; sb.Append(c); continue; }
            if ((char.IsAsciiLetter(c) || c == '_') && PrevSignificant(sb) is '{' or ',')
            {
                int j = i;
                while (j < text.Length && (char.IsAsciiLetterOrDigit(text[j]) || text[j] == '_')) j++;
                int k = j;
                while (k < text.Length && char.IsWhiteSpace(text[k])) k++;
                if (k < text.Length && text[k] == ':') { sb.Append('"').Append(text, i, j - i).Append('"'); i = j - 1; continue; }
            }
            sb.Append(c);
        }
        var s = sb.ToString().Trim();
        // "[...],\n[...]" is several rows; "[[...],[...]]" is already one array.
        bool wrapped = s.StartsWith('[') && Depth0Arrays(s) == 1;
        return wrapped ? s : "[" + s + "]";
    }

    static char? PrevSignificant(StringBuilder sb)
    {
        for (int i = sb.Length - 1; i >= 0; i--) if (!char.IsWhiteSpace(sb[i])) return sb[i];
        return null;
    }

    /// <summary>How many arrays sit at the top level (outside strings).</summary>
    static int Depth0Arrays(string s)
    {
        int depth = 0, count = 0;
        bool inString = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (inString) { if (c == '\\') i++; else if (c == '"') inString = false; continue; }
            if (c == '"') inString = true;
            else if (c is '[' or '{') { if (depth == 0 && c == '[') count++; depth++; }
            else if (c is ']' or '}') depth--;
        }
        return count;
    }
}

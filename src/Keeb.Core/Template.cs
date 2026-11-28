namespace Keeb.Core;

/// <summary>
/// Placeholders in text shortcuts and in the text of macros: {date} and {time} (in the layout's language), {clipboard}
/// (the newest copy in clipboard history, else nothing) and {cursor} (where the cursor ends up). "{{" types a "{".
/// </summary>
public static class Template
{
    public static bool Has(string text) => text.Contains('{');

    /// <summary>The text to type, and how many characters of it come after {cursor} (0 without one).</summary>
    public static (string Text, int CursorBack) Expand(string template, DateTime now, string language, string? clip)
    {
        if (!Has(template)) return (template, 0);
        var culture = Words.Culture(language);
        var sb = new System.Text.StringBuilder();
        int cursorAt = -1;
        for (int i = 0; i < template.Length; i++)
        {
            if (template[i] != '{') { sb.Append(template[i]); continue; }
            if (i + 1 < template.Length && template[i + 1] == '{') { sb.Append('{'); i++; continue; }
            int end = template.IndexOf('}', i);
            string? value = end < 0 ? null : template[(i + 1)..end].ToLowerInvariant() switch
            {
                "date" => now.ToString("d", culture),
                "time" => now.ToString("t", culture),
                "clipboard" => clip ?? "",
                "cursor" => "",
                _ => null,
            };
            if (value is null) { sb.Append('{'); continue; } // not a placeholder: typed as written
            if (template[(i + 1)..end].Equals("cursor", StringComparison.OrdinalIgnoreCase)) cursorAt = sb.Length;
            sb.Append(value);
            i = end;
        }
        return (sb.ToString(), cursorAt < 0 ? 0 : sb.Length - cursorAt);
    }
}

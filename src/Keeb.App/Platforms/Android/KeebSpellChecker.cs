using Android.App;
using Android.Service.Textservice;
using Android.Views.TextService;
using Keeb.Core;

namespace Keeb.App;

/// <summary>
/// keeb's word lists as the system spell checker, for every app, whichever keyboard is in use: a word that isn't
/// listed or learned is underlined, with keeb's corrections. The framework splits sentences into words.
/// </summary>
[Service(Name = "com.graphicmismatch.keeb.KeebSpellChecker", Label = "keeb", Process = ":spell", Permission = "android.permission.BIND_TEXT_SERVICE", Exported = true)]
[IntentFilter(["android.service.textservice.SpellCheckerService"])]
[MetaData("android.view.textservice.scs", Resource = "@xml/spellchecker")]
public sealed class KeebSpellChecker : SpellCheckerService
{
    readonly Dictionary<string, Suggest?> byLanguage = [];
    DateTime loaded;

    public override Session CreateSession() => new SpellSession(this);

    /// <summary>
    /// One Suggest per language: the word list plus the user's learned words, loaded again when either changes on disk
    /// (a word learned while typing stops being underlined after the keyboard closes).
    /// </summary>
    Suggest? For(string locale)
    {
        var lang = Words.PrimaryTag(locale.Length > 0 ? locale : Java.Util.Locale.Default.Language!);
        var store = new Store(FilesDir!.AbsolutePath);
        lock (byLanguage)
        {
            if (store.DictionaryStamp is var stamp && stamp != loaded) { byLanguage.Clear(); loaded = stamp; }
            return byLanguage.TryGetValue(lang, out var s) ? s
                : byLanguage[lang] = store.Dictionary(lang) is { } d ? new Suggest(d) : null;
        }
    }

    sealed class SpellSession(KeebSpellChecker owner) : Session
    {
        Suggest? suggest;
        long checkedMs;

        public override void OnCreate() => suggest = owner.For(Locale ?? "");

        public override SuggestionsInfo? OnGetSuggestions(TextInfo? textInfo, int suggestionsLimit)
        {
            // A few file times, at most every 2 s: sessions live as long as the text field.
            if (Environment.TickCount64 - checkedMs > 2000) { checkedMs = Environment.TickCount64; suggest = owner.For(Locale ?? ""); }
            var word = textInfo?.Text?.Trim('\'', '’') ?? "";
            // Unknown language, numbers, names with digits, URLs: not ours to judge.
            if (suggest is null || word.Length < 2 || !word.All(c => Words.IsWordChar(c) || Words.IsApostrophe(c)))
                return new SuggestionsInfo((int)SuggestionsAttributes.InTheDictionary, []);
            lock (suggest) // sessions are called from binder threads; Suggest caches per word
            {
                if (suggest.Dictionary.Contains(word)) return new SuggestionsInfo((int)SuggestionsAttributes.InTheDictionary, []);
                var fixes = suggest.For(word, Math.Max(1, suggestionsLimit));
                var attrs = SuggestionsAttributes.LooksLikeTypo;
                if (suggest.Correction(word) is not null) attrs |= SuggestionsAttributes.HasRecommendedSuggestions;
                return new SuggestionsInfo((int)attrs, [.. fixes]);
            }
        }
    }
}

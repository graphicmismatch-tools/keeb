# Dictionary sources

Licenses and required notices: [THIRD_PARTY_NOTICES.md](../../../THIRD_PARTY_NOTICES.md).
Regenerate everything with `. ./env.sh && dotnet run tools/build-dicts.cs` from the repo root. Raw downloads are cached in `data/raw/`, which is gitignored.
Everything here was fetched on 2026-09-24.

## Word lists: `<lang>.txt.gz`, `word<TAB>frequency`, most frequent first

Rules for every list:
- Keep only words made of letters, combining marks and apostrophes.
- Merge case variants, preferring the lower-case spelling, and sum their frequencies.
- Keep the top 20,000 words (10,000 for `en`).

**AOSP combined lists** (Helium314/aosp-dictionaries) are sorted by `f`, so only the first 6 MB of each is fetched and the cut-off last line is dropped. Entries marked `not_a_word`, `possibly_offensive` or `f=0` are skipped. `f` is a 0–255 log frequency, converted with `exp(f · ln(10⁶) / 255)`.
- `wordlists_experimental/` (Leipzig corpora, CC BY 4.0): ar bg cs da de es fa (fa_IR) fi fr hu id it nb nl pl pt (pt_PT) ro ru sv tl tr uk vi
- `wordlists_experimental/main_he` (CC BY-SA 4.0): he
- `wordlists/main_bn` (CC BY 4.0): bn
- `wordlists/main_th` (PyThaiNLP, CC0): th
- **Not used:** the unlabeled `wordlists/main_*` files (openboard/AOSP origin, license not stated) and the GPL ones (hi, ta, te, ml, mr, gu, pa, kn, or, ur, …).

**FrequencyWords 2018** (hermitdave, CC BY-SA 4.0) covers the languages without a permissive AOSP list: en el ka hy hi ta te ml ms sr ur.
- The `_50k` files are used where they exist. Otherwise the first 3 MB of the sorted `_full` file is used (hy, hi, ta, te, ur).
- `en`: the tokenizer split contractions. `don/didn/doesn/isn/wasn/weren/aren/couldn/wouldn/shouldn/haven/hasn/hadn` were rebuilt as `don't`… and each kept its fragment's count. That makes them derived data, not raw data. `ll/ve/re/ain` and single letters other than a/i were dropped.
- `sr`: the subtitles are in Latin script. They were transliterated 1:1 to Cyrillic (lj→љ, nj→њ, dž→џ) to match the Cyrillic layout.

## Emoji: `emoji.txt.gz`, `group<TAB>emoji<TAB>name<TAB>skin-tone variants`

- From Unicode `emoji-test.txt` 15.1 (Unicode License v3), in Unicode's order.
- Fully-qualified emoji only, without the Component group.
- A skin-tone variant is kept only as one of its base emoji's five one-tone variants. Two-tone and other mixed variants are left out.

## Next-word pairs: `<lang>.next.gz`, `prev<TAB>next<TAB>weight`

- Made from the `bigram=` lines of the same AOSP lists, for every language above that has them (not th).
- Only pairs between listed words are kept, and only after the 5,000 most frequent words.
- The weight is the list's own `f`. It only ranks the words that follow one `prev`.
- `en`: counted by keeb from the Leipzig Corpora Collection's English news 2023 corpus (`eng_news_2023_1M`, 1M sentences, CC BY 4.0, fetched 2026-11-28): two listed words next to each other with only a space between, `’` read as `'`. For each of the 5,000 most frequent words, the 6 most frequent followers seen at least 3 times. The weight is the count. Rebuild with `dotnet run tools/build-dicts.cs en-next`.
- The other FrequencyWords languages have no pairs, so they predict only from the pairs you type.

**No bundled list:** mr pa gu kn or my km am sw ko. Users can import any `word<TAB>freq` or AOSP `.combined` list.

## Conversion dictionaries: `<name>.conv.gz`, `reading<TAB>surface<TAB>cost`, lowest cost first

- `ja`: Mozc `dictionary_oss/dictionary00–09.txt` (`reading, lid, rid, cost, surface`).
  - Deduplicated on (reading, surface), keeping the minimum cost.
  - Entries whose surface is just the reading, or its katakana, were dropped, because the composer always offers those.
  - Trimmed to the 200,000 cheapest entries.
- `zh-pinyin`: CC-CEDICT, simplified form, keyed by toneless pinyin (ü→v).
  - Words are ranked by FrequencyWords `zh_cn_50k` counts.
  - Single characters are ranked by Unihan `kHanyuPinlu` per-reading counts.
  - Only entries with a frequency signal are kept, capped at 50,000.
  - `cost = round(1000 · (25 − ln(freq + 1)))`.
- `zh-cangjie`: Unihan `kCangjie` (code → character), ranked by the same character frequency.

## Composer tables derived from data

- `Composers/zhuyin-pinyin.json` maps every syllable in Unihan `kMandarin`/`kHanyuPinlu` (toneless) to zhuyin, using the standard pinyin→bopomofo rules. Each syllable is also listed with each tone mark. A bare tone mark maps to nothing.

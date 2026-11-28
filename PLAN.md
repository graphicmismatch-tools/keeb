# keeb: plan and handoff

For the next Claude session working on this repo. Read this first, then `README.md`.

Last updated 2026-11-28. The published progress page (the owner's, private) is
https://claude.ai/artifact/Wo86u2yMFTECeMS8CKt8mn

## Where things stand

A survey compared keeb with Gboard, SwiftKey, HeliBoard, FlorisBoard and Unexpected Keyboard and found 23 gaps.
19 are done (commits `87ac113` … `dbbbdd4`, 22 commits after `2fe7520`). 505 tests pass.

Done, one line each (details in `git log`):
- Auto-caps and smart punctuation, TalkBack (every key is an accessibility node), keyboard height, next-word
  predictions (bundled pairs for 25 languages, English from Leipzig news 2023), physical keyboards through the layout's composer.
- Emoji picker, clipboard history, reopening a word to fix it, email/URL field keys, forgetting single learned words,
  backup/restore, system spell checker, vibration/click tuning.
- One-handed and split (`Settings.OneHanded`/`Split`, laid out in `Geometry`); chorded typing (`Layout.Chords`,
  resolved in `Behaviors`), with the braille and chord-en layouts.
- Background dictionary loading, trie-pruned corrections, incognito key, persistent macros, no landscape extract
  view, text shortcuts.
- Bugs fixed on the way: bilingual learning never saved; reopened-word space; backup of a fresh install; macro
  recorded partly in a password field got saved; incognito reset on settings change; shortcut keys autocorrected.

### Second round (2026-11-28)

A second survey picked the features that don't cost typing speed or memory. Done, one commit each on
`ccr-5fcbcbc2-0xczjd`: number row (`NumberRow`), Shift + space drag selects (`MoveCursor.Select`), autocorrect strength
and never-correct words (`Suggest.Threshold`/`Never`), placeholders in shortcuts and macros (`Template`), pinned clips
(`KeyboardState.Pinned`, `Store.SavePinned`), emoji recents, kaomoji and search (`Emoji.Expand`/`FillRecent`/`Search`,
`Util.EmojiSearch`), key overrides (`Layout.Shifted`), `@lt:` layer-tap, hold for capitals (`AutoShift`), per-app settings
(`Settings.AppProfiles`, `Store.NoteApp`), typing statistics (`Stats`), a high-contrast-light theme and large print,
KLE import (`Kle`) and override export (`LayoutEdit.AsOverride`, used by the web editor), and the touch overlay
(`Settings.ShowTouches`, `Gestures.Last`). None of the Android-side parts were tried on the emulator yet: install and
check the strip (pins, emoji search), selection, number-row height and the overlay first.

Then, on "continue": spell checker reloads learned words (`Store.DictionaryStamp`), all conversion candidates in the
scrolling row (capped at 50 views), spoken echo (`Settings.Echo`, `Speak` effect, TTS started lazily, `<queries>` for the
TTS service), switch scanning (`Scanner`, `Settings.Scanning`), TalkBack custom actions for accents and flicks
(`ExtraActions`), swipe pruning, and a candidate-only strip with a physical keyboard. Also untried on the emulator.

Then, with the owner's go-ahead: English next-word pairs (`Dict/en.next.gz`, counted from Leipzig `eng_news_2023_1M`
by `dotnet run tools/build-dicts.cs en-next`; confirm Leipzig's CC BY 4.0 terms on their download page, which blocks
scripts), and layout QR codes (`LayoutCode`: Deflate + base64url parts "KEEB1 i/n id …"; QRCoder 1.8.1 draws them in
the app and the web editor, ZXing.Net 0.16.11 reads them from picked pictures, no camera permission). The QR reading
is tested on desktop (`QrRoundTripTests`), not on a phone. The floating keyboard waits, by the owner's choice.

Left out on purpose, because they'd cost speed or memory: a per-user touch model, a trigram language model, per-word
language detection, background images in themes, recorded sound packs. Not done yet: a floating keyboard (needs
a device to get the IME window's touchable region right), scanning the suggestion row and long-press popups.

## Ground rules (the owner's)

- Commit messages: plain, no `Co-Authored-By`, no session link. Credit and copyright: "graphicmismatch", MIT.
- Never test or automate on the owner's phone (a OnePlus, serial 3C161G0073H00000). Emulator only, and pin it:
  `export ANDROID_SERIAL=emulator-5554` in every script, even when only the emulator is attached.
- Commit each finished item separately, with a README update when behavior changes, and PRIVACY.md when anything
  touches what's stored, read or shared. The owner said "continue" to go down the list and commit as you go.
- The code style is terse and ponytail-flavoured: `// ponytail:` marks a deliberate shortcut and its upgrade path.
  Match the surrounding code; one runnable test per non-trivial change.

## Build, test, run

```sh
. ./env.sh
dotnet test tests/Keeb.Core.Tests                     # Core + Store (Store.cs is compiled into the tests)
dotnet publish src/Keeb.App -f net10.0-android -c Release -p:AndroidPackageFormat=apk
```

Emulator (headless AVD `keeb`, in `.android-sdk/avd`):

```sh
export ANDROID_SERIAL=emulator-5554 ANDROID_AVD_HOME=$PWD/.android-sdk/avd ANDROID_SDK_ROOT=$PWD/.android-sdk
(nohup .android-sdk/emulator/emulator -avd keeb -no-window -no-audio -no-snapshot-save -gpu swiftshader_indirect >/dev/null 2>&1 &)
A=.android-sdk/platform-tools/adb; $A wait-for-device
for i in $(seq 60); do [ "$($A shell getprop sys.boot_completed | tr -d '\r')" = 1 ] && break; sleep 3; done
$A install -r src/Keeb.App/bin/Release/net10.0-android/publish/com.graphicmismatch.keeb-Signed.apk
$A shell ime enable com.graphicmismatch.keeb/.KeebService; $A shell ime set com.graphicmismatch.keeb/.KeebService
$A shell monkey -p com.graphicmismatch.keeb -c android.intent.category.LAUNCHER 1; sleep 6; $A shell input tap 540 900   # "Try it here"
```

Gotchas that cost time:
- `-no-snapshot-save` means every boot starts without keeb installed: install every time.
- `am force-stop com.graphicmismatch.keeb` and `pm clear com.graphicmismatch.keeb` kill the IME process; Android falls back to Gboard.
  Run `ime set` again and check `settings get secure default_input_method`.
- TalkBack off: `settings delete secure enabled_accessibility_services` (putting `""` doesn't stick). While it's on,
  `input tap` becomes explore-by-touch.
- Key positions: `uiautomator dump --windows` lists every keeb key by its `content-desc` (the TalkBack nodes), with
  bounds. Screenshots are 1080x2400 shown at 900x2000: multiply screenshot coordinates by 1.2.
- `input text` bypasses the IME (types straight into the app); `input keyevent` goes through `KeebService.OnKeyDown`.
- Landscape: `wm user-rotation lock 1`; back with `wm user-rotation free`.
- The keeb main thread can stall for seconds on the emulator: read the field after a few seconds, not one.
- Temporary debug logging: `Android.Util.Log.Info("keebdbg", …)` then `logcat -s keebdbg`. Remove before committing.

## Architecture pointers

- `KeyboardState` (Core) is the brain: gestures/actions in, `Effect` records out. The shell applies effects to the
  `InputConnection`. New behavior goes in Core with a test; the shell stays thin.
- `KeebService` (Android): `Apply` runs effects in one batch edit; `OnUpdateSelection` resets and may `Resume` a word
  (reset + resume must stay one batch, or the editor's updates undo each other in a loop); `UpdateCaps` after edits.
- `Settings.Effective(sensitive)` forces privacy-relevant features off in password-type fields. Every new feature
  gets a `Feature` switch (and a `FeatureText` row in `MainPage`) and, if it touches text, goes off there.
- Dictionaries: `Dictionary` (trie over folded words, learned words and pairs, `Near` = pruned correction walk),
  `Suggest` (strip + autocorrect), `Store` (files, learned words, backup). `KeyboardState.Preload` warms them.
- Emoji pages are generated per layout in the IME only (`Emoji.Expand` on a copy), never saved.
- Bundled data is rebuilt by `dotnet run tools/build-dicts.cs` (raw downloads cached in `data/raw/`, gitignored);
  sources in `src/Keeb.Core/Dict/SOURCES.md`, licenses in `THIRD_PARTY_NOTICES.md`.

## Open work, in suggested order

2. **"Was this our own edit?"** One `ignoreNextSelection` flag per batch (`KeebService.cs`, ponytail note): fields that
   reformat their text can cut off the word being typed. Count expected selection updates, or compare against the
   cursor keeb expects.
8. **Swipe on huge imports.** Done in part: `Swipe.Decode` now walks the trie and skips words with a letter whose key the
   path never comes within 1.2 key widths of, in order (200k random words: ~70 ms → ~35 ms). A true beam search would
   go further.
9. **Memory.** Every enabled language loads at start and again after any settings change; PSS measured 131–205 MB
    across runs and couldn't be isolated. Measure properly before optimizing (`dumpsys meminfo com.graphicmismatch.keeb:ime`).

## Waiting on the owner

- **#9 password-manager suggestions** (inline autofill, API 30+): needs `Xamarin.AndroidX.AutoFill`, a new dependency,
  and a password manager with saved logins to test. Ask before adding.
- **#13 per-language subtypes** (`method.xml` has one empty-locale subtype): check whether
  `InputMethodManager.SetAdditionalInputMethodSubtypes` still works on current Android before building it.
- **Clipboard history is on by default.** Before Android 13 copied passwords can't be marked sensitive and stay for up
  to an hour. The owner may want it off by default.

## Still on the README roadmap

Chorded input beyond braille and chord-en (GKOS, grade 2 braille), 8VIM, Plover steno; chords under TalkBack; kanji conversion segment editing and SKK okuri-ari.
Out of scope by the owner's choice: Dasher, handwriting, voice.

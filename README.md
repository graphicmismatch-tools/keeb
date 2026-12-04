# keeb

<img src="src/Keeb.App/Platforms/Android/Resources/mipmap-xxxhdpi/appicon.png" width="128" alt="The keeb icon: an old IBM Model M keyboard with a red pencil across it">

An on-screen keyboard where the keyboard itself is data, in the spirit of QMK/VIA. Every key, layer, gesture, flick angle, theme and input method is set in a layout file, and you can edit it all visually on the phone. Typing, suggestions and learning happen entirely on the device. The only thing that can go online is GIF search on GIPHY, which is off until you turn it on.

- **Typing styles.** Gboard-style keys with long-press popups (qwerty follows Gboard's arrangement: digits on the top row's long-press, symbols on the others, `?123`, comma, globe, space, period, enter along the bottom in every language, and Gboard's two symbol pages; **qwerty-numbers** adds a number row), flick keys in the Thumbkey/MessagEase/Japanese 12-key style, and swipe typing.
- **Suggestions.** A suggestion row with autocomplete, autocorrect and next-word predictions (bundled word pairs for 25 languages, English included). Backspace right after an autocorrect undoes it, **Autocorrect strength** (Mild, Normal, Strong) sets how sure it must be, **Never correct** lists words it leaves alone, and new words and word pairs are learned: a word keeb doesn't know once you've typed it twice (undoing its autocorrect, or tapping it in the suggestion row, counts at once), so a typo made once is never suggested back (up to 4,000 new words and 30,000 pairs; the least used go first, so a typo typed once doesn't stay forever and typing doesn't slow down with age). Text shortcuts (**Settings → Dictionaries → Text shortcuts**) offer a phrase for what you type, like "brb" → "be right back". A phrase can hold `{date}`, `{time}`, `{clipboard}` (your newest copy) and `{cursor}` (where the cursor lands), e.g. "sig" → `Best,{cursor}\n— R`; the same placeholders work in the text of a macro (`@macro:{date}|@enter`), and `{{` types a `{`. Tap at the end of a word, or slide the space bar cursor there, to get its suggestions back and fix it. Long-press a suggestion to forget a word keeb learned by mistake, or remove words under **Settings → Dictionaries → Learned words**.
- **Sentences.** Capitals at the start of a sentence, wherever the text field asks for them. Double space types ". ", and punctuation after a picked suggestion goes before its space.
- **QMK behaviors.** Layers (MO/TG/TO/OSL), mod-tap, layer-tap, tap-dance, combos, leader sequences, key overrides, auto shift, macros, Ctrl/Alt/Meta, arrow keys and F-keys.
- **Emoji, emoticons and GIFs.** Gboard's panel: long-press the comma key, and the bar along the bottom switches between emoji, GIFs and text emoticons (:-) and kaomoji, by mood). Emoji are one list you scroll with a finger (flick it and it keeps going), recent ones first, then every category; the outline tabs on top jump to a category and underline the one you're in (TalkBack: Scroll down/up in a key's actions). Skin tones are on long-press; the search tab finds them by name (type "red heart", "pizz" on the letters). GIFs are your own (add them in the app, or keep ones from GIPHY), or come from a folder on your phone that you pick (**Emoji & GIFs → GIF folder**: its GIFs, subfolders included, get their own tab, newest first, and new ones show up as you save them there), inserted into apps that take GIFs; GIF search on GIPHY is there too once you turn it on and paste in your own free GIPHY API key (**Emoji & GIFs → Your GIPHY API key**: get one at developers.giphy.com, copy it, tap **Paste**). keeb doesn't come with a key. In English, a word that names an emoji offers it in the suggestion row ("pizza" gives 🍕).
- **Per-app settings.** Give an app its own layout and switches, like Colemak and no autocorrect in Termux (**Settings → Typing → Per-app settings**). keeb switches to that layout in the app and back when you leave it.
- **Email and web fields.** The comma key types `@` in email fields and `/` in web address fields, and autocorrect, smart punctuation and predictions stay off there.
- **Settings app.** A short main menu (Languages & layouts, Theme, Look & feel, Text correction, Gestures & swiping, Sound & vibration, Clipboard & privacy, Accessibility, Dictionaries, Advanced, Backup & restore, About), each row with a summary of what's set, and a page per topic.
- **Clipboard.** Gboard's clipboard panel, from the toolbar's clipboard button: your copies as tiles, pinned ones first. Tap to paste, long-press to pin or delete.
- **Toolbar.** Like Gboard's: while there are no suggestions, the row above the keys has buttons for settings, clipboard (your copies and pins) and incognito, which turns the mask icon to the accent color while it's on. Off under **Settings → Look → Toolbar**.
- **Number row.** Digits above the letters on any layout, on or off under **Settings → Look**.
- **One-handed and split.** Shrink the keys to one side for a thumb, or split them into two halves (always, or only sideways). **Settings → Look**.
- **Chorded typing.** Braille 6-dot typing, and an easy 8-key chord layout: hold keys together, and the chord types when the last finger lifts.
- **Gestures.** Drag on the space bar to move the cursor, tap Shift first and then drag on space to select text, and swipe left from backspace to delete whole words.
- **Languages.** 69 built-in layouts across Latin, Cyrillic, Greek, Hebrew, Arabic, Persian, Urdu, 9 Indic scripts, Thai, Burmese, Khmer, Amharic, Georgian, Armenian, Korean, Japanese and Chinese.
- **On/off switches.** Every feature can be turned off: suggestions, autocorrect, auto-capitalize, smart punctuation, next-word predictions, clipboard history, swipe, flick, long-press, learning, haptics, sound, key preview, space trackpad and behaviors.
- **Spell checker.** keeb can be the system spell checker, so its word lists and your learned words underline typos in every app, whatever keyboard you use. Words keeb learns count there too, once the keyboard has closed. Pick it under **Android Settings → System → Languages → Spell checker** (the path varies by phone).
- **Switch scanning.** For one switch: a highlight steps through the rows, then the keys of the row you pick, and the next press types the key (**Settings → Look → Switch scanning**, with its speed). The switch is a tap anywhere on the keys, or space, enter or a gamepad button on a connected switch. Keys type as taps, so long-press popups, flicks and the suggestion row aren't reachable this way yet.
- **Spoken echo.** keeb can say each character as you type it, or each word when it's done, with the phone's own text-to-speech (**Settings → Typing → Spoken echo**). Never in password fields.
- **Screen readers.** With TalkBack on, every key is read aloud by name ("Shift on", "Delete", "Search"), and typing works by lifting your finger or double-tapping, whichever you set in TalkBack. A key's accents and flicks are in TalkBack's actions menu ("Type é", "Flick N: a").
- **Typing statistics.** Words per minute, words, characters, suggestions picked and the characters they saved, autocorrections and swiped words, and how long the keyboard takes to handle a key press each day (so a slowdown shows as a number), under **Settings → Statistics**. Counts only, never in password fields or incognito.
- **QR codes.** A layout's menu has **Show as QR codes**: all its codes on one page (2–4 for the built-in layouts; your own layouts that build on one need fewer). Take a screenshot, or a photo from another phone, and on the other phone use **Layouts → From QR pictures…** and pick the picture or pictures. keeb reads only the pictures you pick and never uses the camera. The web editor can show the codes too.
- **Backup.** **Settings → Backup** saves settings, your layouts, imported lists and learned words as one zip, through the share sheet, so you pick where it goes. **Restore** puts it all back on a new phone.
- **Privacy.** In password fields, and in fields that ask for no suggestions or no personalized learning, suggestions, swipe and learning are always off, whatever the switches say.

## Layout of the repo

| Project | What it is |
|---|---|
| `src/Keeb.Core` | All the logic, in plain .NET with no platform code: layouts, gestures, behaviors, composers, dictionaries, swipe and settings. The iOS version will reuse it unchanged. |
| `src/Keeb.Render` | `KeyboardDrawable`, which draws the keyboard with Microsoft.Maui.Graphics. The keyboard itself, the editor preview and a future iOS extension all use it. |
| `src/Keeb.App` | The MAUI app: settings and the visual editor. It also contains the Android keyboard service, `Platforms/Android/KeebService.cs`, which is plain Android code, runs in its own process, and doesn't use MAUI's UI. |
| `tests/Keeb.Core.Tests` | xUnit tests for everything in Core. |
| `tools/build-dicts.cs` | Rebuilds the bundled dictionaries from their sources. |
| `tools/render` | Draws keyboard pages to PNGs with the phone's own renderer, for checking layouts or making screenshots without a phone: `dotnet run --project tools/render -- out/ qwerty:base "qwerty:emoji:dark:Noto Color Emoji"` |

## Build

The toolchain lives in the repo and is gitignored. You need JDK 17 or newer.

```sh
curl -sSL https://dot.net/v1/dotnet-install.sh -o .dotnet-install.sh
bash .dotnet-install.sh --channel 10.0 --install-dir .dotnet
. ./env.sh
dotnet workload install maui-android
dotnet build src/Keeb.App -t:InstallAndroidDependencies -f net10.0-android \
  -p:AndroidSdkDirectory=$AndroidSdkDirectory -p:AcceptAndroidSDKLicenses=True

dotnet test                                        # core tests
dotnet publish src/Keeb.App -f net10.0-android -c Release -p:AndroidPackageFormat=apk
.android-sdk/platform-tools/adb install -r src/Keeb.App/bin/Release/net10.0-android/publish/com.graphicmismatch.keeb-Signed.apk
```

Use the Release build. A Debug build installed with plain `adb install` leaves out the app's assemblies, so it won't start.

To start using it, open the **keeb** app and tap **Enable keeb in system settings**. Then tap **Switch keyboard**, and choose which layouts the globe key cycles through: **Layouts** lists them by language (your own layouts too, by their `language`), tap a language for its layouts, and the line on top shows the 🌐 order.

## Publishing on Google Play

Play takes an app bundle (`.aab`) signed with your upload key. Make the key once and keep it out of the repo:

```sh
keytool -genkeypair -v -keystore ~/keeb-upload.jks -alias upload -keyalg RSA -keysize 4096 -validity 10000
export KEEB_KEY_PASS=...   # the password you chose
dotnet publish src/Keeb.App -f net10.0-android -c Release -p:AndroidPackageFormat=aab \
  -p:AndroidKeyStore=true -p:AndroidSigningKeyStore=$HOME/keeb-upload.jks -p:AndroidSigningKeyAlias=upload \
  -p:AndroidSigningStorePass=env:KEEB_KEY_PASS -p:AndroidSigningKeyPass=env:KEEB_KEY_PASS
```

Raise `ApplicationVersion` in `Keeb.App.csproj` for every upload.

The app already meets Play's technical requirements: it targets API 36, ships 64-bit only (arm64-v8a, x86_64), and its native libraries are aligned for 16 KB pages.

In Play Console:
- **Privacy policy**: link to [`PRIVACY.md`](PRIVACY.md). The app also shows it under **About**.
- **Data safety**: nothing is collected. keeb has the internet permission only for GIF search on GIPHY, which is off by default; when a user turns it on, their GIF search words go to GIPHY at their request (declare that as shared with a third party, optional, user-initiated, if Play asks). Learned words stay on the device and are left out of cloud backup.
- **App access**: nothing is restricted and there is no login.
- **Ads**: none.
- **Category**: Tools. Screenshots should show the keyboard in use and the settings app.

## App icon

The icon is an old IBM Model M with a red pencil across it, photobashed from two CC0 photos (credits in `THIRD_PARTY_NOTICES.md`) by `python3 tools/make-icons.py`, which needs Pillow and numpy and writes every file below. To use your own logo instead, replace these PNGs and keep their names and sizes:

| File | Sizes (mdpi / hdpi / xhdpi / xxhdpi / xxxhdpi) | What it is |
|---|---|---|
| `mipmap-*/appicon_foreground.png` | 108 / 162 / 216 / 324 / 432 | Adaptive icon (Android 8+), top layer, transparent. Keep the logo inside the middle 61% (66 of 108 dp); launchers crop the rest to their shape |
| `mipmap-*/appicon_background.png` | same | Adaptive icon, bottom layer, opaque |
| `mipmap-*/appicon_monochrome.png` | same | Themed icons (Android 13+): one color on transparent, only the alpha is used |
| `mipmap-*/appicon.png` | 48 / 72 / 96 / 144 / 192 | Square icon for Android 5–7 |
| `mipmap-*/appicon_round.png` | same | Round icon for Android 7.1 launchers |

They're all in `src/Keeb.App/Platforms/Android/Resources/`. For Play, `store/icon-512.png` (512×512, 32-bit PNG) is the store icon and `store/feature-graphic-1024x500.png` is the feature graphic. iOS, Mac and Windows still generate their icons from `Resources/AppIcon/*.svg`.

## Layout files

A layout is JSON. You can edit it in three places:
- **On the phone**, in the visual editor: tap a key to edit it, drag a key to move it, and drag the selected key's right edge (the accent bar) to change its width in quarter-key steps. **Choose…** picks what a key does from a list (letters, keys, layers, editing, media, system, special, each with a line on what it does), so no syntax is needed; flicks are a 3×3 grid of buttons, one per direction. A key's settings come in sections (Basics, Gestures, Look, Advanced, Keys and rows), the rarely used ones folded. **Long-press any button or label for a short explanation** of what it does (TalkBack reads it too). It has undo and redo, asks before leaving with unsaved changes, and has a JSON page for everything else.
- **In a browser**, with the VIA-style desktop/web editor kept in its own repo, [keeb-editor](https://github.com/graphicmismatch-tools/keeb-editor). It explains everything the same way (hold any control for help), and clicking into a key's field makes the palette fill it. Download the result and import it on the phone.
- **By hand**, then import the file.
- **From [keyboard-layout-editor.com](http://www.keyboard-layout-editor.com)**: import its Raw data or downloaded JSON (on the phone with **Import…**, or in the web editor). Widths and gaps carry over, the bottom legend is what a key types, a different top legend becomes its Shift override, and names like Shift, Backspace, Enter, Tab, Ctrl, arrows and F-keys become those keys.

```jsonc
{
  "name": "my-de",
  "language": "de",                 // BCP-47: drives the dictionary, casing and autocorrect rules
  "base": "qwertz",                 // optional: inherit everything, override below
  "composer": null,                 // optional input method, see below
  "accents": { "a": "äàá", "s": "ß" },  // long-press alternatives for plain text keys
  "flickZones": { "N": { "from": 45, "to": 135 } },  // optional, see "Flick angles"
  "keyMargin": 2, "keyPadding": 4,  // optional, dp: space around / inside each key. Blank = the app setting
  "labelScale": { "label": 1.2, "flick": 0.9, "hint": 1, "popup": 1, "preview": 1.5 },  // optional size multipliers; any part can be left out
  "theme": { "background": "#FF1E1F24", "key": "#FF3A3C43", "accent": "#FF6FA8FF" },  // optional: overrides the app theme
  "layers": [
    { "id": "base", "rows": [
      "qwertzuiopü",                // shorthand: one plain key per character
      null,                         // with a base: keep the base layout's row
      { "height": 1, "keys": [
        { "tap": { "type": "shift" }, "width": 1.5 },
        "yxcvbnm",
        { "tap": { "type": "backspace" }, "width": 1.5, "margin": 4, "padding": 6, "labelScale": { "label": 0.8 } }  // per-key overrides
      ]}
    ]}
  ],
  "landscape": [                    // optional: layers to use instead when the phone is sideways, matched by id
    { "id": "base", "rows": [ "qwertzuiopü" ] }   // with a base, null rows keep the inherited landscape row
  ],
  "combos":  [ { "keys": ["j", "k"], "action": { "type": "keycode", "code": "Esc" } } ],
  "leaders": [ { "sequence": "sig", "action": { "type": "text", "text": "— graphicmismatch" } } ]
}
```

The web editor can also save a layout as an override of the one it started from: only the rows, layers, accents and extras that differ, with `base` set, so later fixes to the built-in reach you too.

Any layer can have a separate landscape version. When the phone is sideways, a layer listed under `landscape` replaces the layer with the same id, and a layer without one keeps its portrait keys. Layer switching doesn't change: `@mo:sym` opens the landscape `sym` if there is one. In the phone editor, set **Orientation** to Landscape and tap **Make landscape keys** to start from a copy of the portrait layer.

A key can have these fields:
- `tap`: what a normal tap does.
- `label`: the text shown on the key.
- `width`: in key units.
- `longPress`: a list of actions for the long-press popup.
- `flick`: an action for each direction, `N`/`NE`/`E`/`SE`/`S`/`SW`/`W`/`NW`, plus `Return` for a flick out and back.
- `flickBack`: an action per direction for a flick out and back to the start, e.g. the capital of that flick's letter. Falls back to `flick.Return`, then to the plain flick.
- `longFlick`: an action per direction for a flick that goes well past the key. Directions without one flick normally.
- `circle`: an action for drawing a loop on the key, e.g. its capital letter. The built-in flick layouts use `circle` and `flickBack` for capitals.
- `flickZones`: angle ranges for this key only.
- `swipeable`: whether swipe typing can start on the key.
- `behavior`: a mod-tap or tap-dance behavior.
- `id`: the key's name, used by combos, chords and leader sequences.

A layout can also have `shifted`, QMK-style key overrides: what a text key types with Shift or caps instead of its capital, e.g. `"shifted": { ",": ";", ".": ":" }`. The key shows it while Shift is on.

Action types are `text`, `keycode`, `shift`, `capslock`, `backspace`, `enter`, `space`, `layer` (with `mode` set to MO/TG/TO/OSL and a `target`), `nextLayout`, `toggleFeature`, `modifier`, `macro`, `unicodeHex`, `leader`, `convert`, `kanaCycle` and `none`.

### Short action syntax (used by the editor)

| Write | Means |
|---|---|
| `a`, `ß`, `@@x` | type that text (`@@` types a literal `@`) |
| `@shift` `@caps` `@bksp` `@enter` `@space` `@next` | the special keys; `@next` is the globe key |
| `@mo:nav` `@tg:sym` `@to:base` `@osl:sym` | switch layers, with QMK meanings |
| `@key:Left` `@key:Tab` `@key:F5` | send a key |
| `@mod:Ctrl` | one-shot modifier |
| `@toggle:Swipe` | turn a feature on/off from the keyboard |
| `@macro:h\|i\|@enter` | run a sequence of actions |
| `@hex` `@leader` `@convert` `@kana` `@none` | Unicode hex entry, leader key, kanji/hanzi convert, the ゛゜小 key, nothing |
| `@cut` `@copy` `@paste` `@pasteplain` `@selectall` `@undo` `@redo` `@find` | editing (QMK `KC_CUT`, `KC_COPY`, `KC_PSTE`, `KC_UNDO`, `KC_AGIN`, `KC_FIND`) |
| `@clipboard` | the clipboard panel, like Gboard's: pinned copies and your last 20 (kept in memory for an hour) as tiles. Tap to paste; long-press to pin or delete; a switch turns history on or off |
| `@incognito` | nothing is learned and no copies are kept until you tap it again or the keyboard restarts; the space bar shows a mask icon |
| `@gifs` | the GIF panel: your own GIFs, your GIF folder, and GIPHY search once it's turned on |
| `@emojisearch` | search emoji by name: the letters type into the search, matches show in the suggestion row; backspace on an empty search, or any other key, ends it |
| `@onehanded` | cycle one-handed mode: off → left → right (saved, like the setting) |
| `@wordleft` `@wordright` `@deleteword` `@deletewordforward` | move or delete by word |
| `@capsword` | QMK Caps Word: capitals until the word ends |
| `@togglecase` | cycle the selection, or the word before the cursor: lower → UPPER → Title |
| `@repeat` | QMK Repeat Key: do the last key again |
| `@macrorecord` `@macroplay` | QMK dynamic macro: record keys, then replay them. The macro is kept across restarts, unless any of it was recorded in a password field or incognito |
| `@mediaplaypause` `@medianext` `@mediaprevious` `@volumeup` `@volumedown` `@volumemute` | media keys |
| `@hidekeyboard` `@switchkeyboard` `@opensettings` | hide keeb, go back to the previous keyboard, open settings |
| `@modtap:@mo:nav:200` | a behavior: tap types the key, holding for 200 ms or more gives the hold action |
| `@lt:nav` or `@lt:nav:200` | a behavior, QMK `LT()`: tap types the key, holding gives the `nav` layer while held (the same as `@modtap:@mo:nav:200`) |
| `@dance:a\|b\|c` | a behavior: 1, 2 or 3 taps give different actions |

In JSON, a utility is `{ "type": "util", "util": "Copy" }`.

The built-in layouts have two utility layers:
- **nav**: open it by long-pressing **?123**, or **ABC** on the second symbols page. On thumbkey, messagease and flickboard, flick up on the key that opens the numbers. It has arrows, Home/End, PgUp/PgDn, undo/redo, word jumps, select all, cut, copy, paste, delete word, Caps Word and case toggle.
- **tools**: open it from nav. It has media and volume keys, Repeat, macro record and play, find, plain-text paste, clipboard history, incognito, one-handed mode, switching keyboards, hiding the keyboard, and settings.

### Flick angles

To see what your fingers do, turn on **Settings → Gestures → Show touches**: each touch draws its path, a ring at the flick distance (and the long-flick one), the zone edges with their names, and what it counted as (tap, Flick N, ReturnFlick E…). The last touch stays drawn until the next one.

By default the eight flick directions each cover 45°. `flickZones` lets you set any direction's angle range, either for the whole layout or for a single key. A key's own zones replace the layout's. Angles are in degrees measured counter-clockwise from east: 0 is east, 90 north, 180 west, 270 south. A range that crosses east is written `315-45`.

A drag that lands in no zone counts as a tap, so gaps between zones act as dead zones. If zones overlap, the first match in the order N, NE, E, SE, S, SW, W, NW wins.

The editor uses the same short form: `N=45-135 E=315-45 S=225-315 W=135-225`.

## Keyboard height

For low vision, pick the **high-contrast** or **high-contrast-light** theme, and **Settings → Look → Label sizes → Large print** for bigger legends, hints, popups and preview.

**Settings → Look → Keyboard height** scales the keys: 1 is normal (about a third of the screen upright), from 0.6 to 1.6. The keyboard never takes more than 70% of the screen.

## Hold for capitals

**Settings → Typing → Hold for capitals** is QMK's Auto Shift for the screen: hold a letter and it types its capital. On letters that have accents, the capital is the first choice in the popup, so letting go types it and sliding picks an accent. It needs **Long-press popups** on, and layouts with an input method (Korean, Japanese…) are left as they are, since there a capital is another letter.

## Number row

**Settings → Look → Number row** puts `1234567890` above the letters on every layout that has a letter row and no digits on that page, your own layouts included. Flick, 12-key, numpad and symbol pages are left as they are. The keyboard grows by the row's height (0.8 of a letter row) instead of squeezing the letters. The row is added when the keyboard starts and is never saved into the layout.

## One-handed and split

**Settings → Look → One-handed** (Off, Left, Right) shrinks the keys to **One-handed width** of the screen (0.5 to 1, default 0.8) against that side. Touches in the empty strip beside them type nothing. The ✋ key on the **tools** layer (`@onehanded`) cycles Off, Left and Right from the keyboard.

**Settings → Look → Split keyboard** (Off, Landscape, Always) opens a gap of **Split gap** key widths (default 2) in the middle of every row. A key goes to the half its center is in, and a wide key across the middle, like the space bar, stretches over the gap. Both work with every layout, including your own.

## Chorded typing

A layout can list `chords`: keys held together, in any order and rolled or not, that type something when the last one is lifted.

```jsonc
"chords": [ { "keys": ["d1", "d2"], "action": { "type": "text", "text": "b" } } ]
```

Keys are named as in combos (`id`, else label, else text). In the phone editor, **Chords** edits them as text, one per line (`d1 d2 = b`, `a s = @enter`), and lists the key names you can use; give a key an **Id** (under Advanced) to name it. The web editor has the same field under Layout. A key in any chord types only through chords: alone, it types its own one-key chord if there is one, else its tap. A set of keys with no chord types nothing. Chords work even with **Advanced key behaviors** off, since a chord layout can't type without them. With TalkBack on they can't be typed, since TalkBack types one key at a time.

Two built-in layouts use them:
- **braille**: six dot keys in Perkins order (3 2 1, then 4 5 6). Letters are grade 1 braille (a = 1, b = 12, c = 14…), plus `, . ? ! ' - ; :` as in Unified English Braille. Digits and symbols are on **?123**.
- **chord-en**: keeb's own 8-key scheme, in the spirit of ASETNIOP but not its chart. `a s e t` and `n i o r` sit under the fingers and type on their own; every other letter and some punctuation is a pair:

| | pairs |
|---|---|
| left hand | as w · ae x · at q · se d · st c · et f |
| right hand | ni h · no u · nr m · io l · ir k · or p |
| across | tn b · ti v · to g · tr y · en j · sn z · ei , · si . · eo - · so ; · er ' · sr ? · an ! · ai ( · ao ) · ar : |

## Themes

One theme colors both the keyboard and the settings app. Pick it under **Settings → Look → Theme**, which shows a live keyboard preview. The choices are:
- **Follow system**: switches between light and dark with the phone.
- **Presets**: dark, light, amoled, high-contrast, high-contrast-light, nord, solarized-light, gruvbox and catppuccin.
- **Custom**: edit every color yourself. The editor shows the contrast ratio for each color pair.

`ThemeTests` holds every preset to WCAG contrast:
- Key labels on keys: at least 7:1.
- Hints, the suggestion highlight and the selected popup: at least 4.5:1.

A layout can bring its own colors with `"theme": { … }`, which override the app theme for that layout only. In the phone editor this is under Colors, where "Use the app theme instead" clears it. Colors are written `#AARRGGBB` or `#RRGGBB`, and the fields are:
- `background`, `key`, `modKey`, `keyPressed`
- `text`, `hintText`
- `accent`, `onAccent`
- `popup`

Key icons are Material Symbols (Apache-2.0), stored as vector path data in `Keeb.Render/Icons.cs`. They're drawn in the theme's text color, so they recolor with any theme. To add an icon, paste its path from the `materialsymbolsrounded/<name>_24px.svg` file in google/material-design-icons.

## Input methods (`composer`)

| Composer | What it does |
|---|---|
| `hangul` | Korean 2-beolsik: jamo are combined into syllables as you type |
| `translit:itrans-hi` | ITRANS phonetic typing, e.g. `namaste` → नमस्ते |
| `translit:itrans-hi@bn` | The same table output in Bengali; also `@pa` `@gu` `@or` `@ta` `@te` `@kn` `@ml` |
| `translit:latin-ru`, `translit:sera-am` | Phonetic Russian, and Amharic (Ge'ez) |
| `telex`, `vni` | Vietnamese, with tone marks placed automatically |
| `kanakanji:romaji-hiragana` | Japanese: romaji → hiragana → kanji, with candidates shown in the suggestion row (more than three scroll sideways, up to 50) |
| `kanakanji` | Kanji conversion only, for the direct kana layouts (flick and JIS) |
| `pinyin`, `zhuyin`, `cangjie` | Chinese |
| `compose` | Dead keys / X11-style compose sequences, e.g. `'` `e` → é |
| `multitap`, `t9` | Phone keypad: cycle letters by tapping repeatedly, or dictionary-predicted T9 |
| `morse` | Dot and dash keys; a pause commits the letter |
| `hex` | Type a Unicode code point in hex |

With a physical keyboard, a layout with a composer still types through it. Each key goes through the key in the same place on the on-screen layout, so R gives ㄱ on Korean and ㄲ with Shift, and `namaste` on Hindi gives नमस्ते. Digits 1-9 pick a candidate, and only the candidate row shows, not the on-screen keys. Ctrl, Alt and Meta shortcuts go to the app. So do all keys on layouts without a composer, and on layouts whose letter rows don't line up with QWERTY (12-key flick, T9).

Composer tables are JSON in `src/Keeb.Core/Composers/`. To add a transliteration scheme, write a new table there.

## Dictionaries

Bundled word lists cover about 37 languages, capped at 20k words each. Japanese conversion uses the Mozc dictionary, and Chinese uses CC-CEDICT and Unihan. `src/Keeb.Core/Dict/SOURCES.md` records where each came from, and `THIRD_PARTY_NOTICES.md` holds the licenses.

To get better suggestions, or to add a language that has none, go to **Settings → Dictionaries → Import word list**. It accepts these formats:

- `word<TAB>frequency` (or separated by a space), one word per line; `#` starts a comment. A higher frequency means a more common word, and a bare word counts as frequency 1.
- AOSP/HeliBoard `.combined` lists (the lines look like ` word=hello,f=200`). Unzip `.gz` files first. Their `bigram=` lines become next-word predictions.

For Japanese and Chinese, use **Import SKK** or **Import CC-CEDICT**. SKK files are often EUC-JP encoded, so convert them to UTF-8 first (`iconv -f euc-jp -t utf-8`).

Where to get bigger lists (check each file's license before you redistribute it; using a file privately is fine):

| Source | Covers | License |
|---|---|---|
| [Helium314/aosp-dictionaries](https://codeberg.org/Helium314/aosp-dictionaries) `wordlists/` | Many languages, in AOSP combined format | Varies per file (Apache, CC-BY, GPL) |
| [hermitdave/FrequencyWords](https://github.com/hermitdave/FrequencyWords) `content/2018/<lang>/<lang>_full.txt` | About 60 languages, from subtitles | CC-BY-SA 4.0 |
| [rspeer/wordfreq](https://github.com/rspeer/wordfreq) | About 40 languages, very clean. Export with `python -c "import wordfreq; [print(w, int(wordfreq.word_frequency(w,'de')*1e9)) for w in wordfreq.top_n_list('de', 100000)]"` | Apache-2.0 (data CC-BY-SA 4.0) |
| [wolfgarbe/SymSpell](https://github.com/wolfgarbe/SymSpell) `frequency_dictionary_en_82_765.txt` | English | MIT |
| [skk-dev/dict](https://github.com/skk-dev/dict) `SKK-JISYO.L` | Japanese kana→kanji, larger than the bundled one | GPL-2.0+ (fine to import, not bundled) |
| [CC-CEDICT](https://www.mdbg.net/chinese/dictionary?page=cc-cedict) | Chinese, full version | CC-BY-SA 4.0 |

Run `dotnet run tools/build-dicts.cs` to rebuild the bundled data.

## iOS

Core and Render are plain .NET, so an iOS keyboard extension is a thin shell. It would be a `net10.0-ios` app-extension project that hosts `KeyboardDrawable` in a `PlatformGraphicsView`, sends touches to `Gestures` and `KeyboardState`, and applies the resulting effects through `textDocumentProxy`. Keyboard extensions have a strict memory limit, and the Japanese dictionary loads as tens of MB, so it would need a slimmer on-disk index there.

## Roadmap

- **More chording**: GKOS, contracted (grade 2) braille, **8VIM**-style circle gestures, and **Plover steno** dictionaries. Chords are in place; these need their tables.
- **Better conversion**: editing segment boundaries for kana→kanji, and SKK okuri-ari entries.
- **Faster swipe on huge lists**: corrections walk the word trie and skip what can't be close, and swipe only scores words that start near the path. Swipe now skips, while walking the word trie, every word with a key the path never comes near, which halves the time on a 200k-word import; a full beam search would go further.
- **Out of scope**, each for one reason:
  - **Dasher** is a whole different interface.
  - **Handwriting** needs an on-device ML model.
  - **Voice** isn't on-device on most phones.

## License

MIT © graphicmismatch. Bundled data keeps its own license; see `THIRD_PARTY_NOTICES.md`.

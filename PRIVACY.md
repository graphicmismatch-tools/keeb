# keeb privacy policy

keeb is an on-screen keyboard for Android. It is built so that what you type stays on your phone.

**What keeb collects:** nothing. There are no accounts, ads, analytics or crash reporting. keeb has the internet permission for one optional feature, GIF search (below), which is off unless you turn it on; nothing else in keeb goes online.

**GIF search (optional, off by default):** if you turn on **Emoji & GIFs → Search GIPHY** and paste in your own GIPHY API key (keeb doesn't come with one), the GIF tab asks GIPHY (api.giphy.com) for trending GIFs, and for what you type in its search box. Those search words and your key go to GIPHY, which also sees your phone's IP address, under GIPHY's own privacy policy. GIFs you pick are downloaded from GIPHY and handed to the app you're typing in. keeb never searches in password fields or incognito, and sends nothing else: not what you type elsewhere, not your learned words. Turn it off and keeb goes back to being fully offline. Your GIPHY key is kept in keeb's settings (so it's in your backups).

**Your GIFs:** GIFs you add in **Emoji & GIFs**, or keep from GIPHY, are copied into keeb's private storage and left out of cloud backup. When you insert one, the app you're typing in gets read access to that one file.

**Your GIF folder (optional):** if you choose a folder in **Emoji & GIFs → GIF folder**, Android gives keeb read access to that folder (and its subfolders) only. keeb reads it to show its GIFs in the keyboard's GIF tab and their count in settings, and never changes, moves or uploads anything there. When you insert one, keeb copies that GIF into its own cache (cleared after a day) and the app you're typing in gets read access to the copy, not to your folder. **Stop using this folder** hands the access back. The folder's address is kept in keeb's settings (so it's in your backups), but a restore onto another phone doesn't carry the access: you choose the folder again there.

**What keeb stores on your phone**, in the app's private storage, which other apps can't read:
- Your settings, themes and layouts.
- Word lists and dictionaries you import.
- Your recent emoji, for the emoji page's recent tab (never from password fields, incognito, or with learning off).
- The package names of the last 15 apps keeb opened in (like `com.termux`), so **Per-app settings** can offer them. Never what you typed there. Left out of all backups.
- Typing statistics: counts of words, characters, suggestions, corrections and typing time, and how long key presses took to handle each day (the last 14 days), never the words themselves. Nothing is counted in password fields or incognito. **Statistics → Reset** clears them. Left out of all backups.
- Learned words and word pairs: words you type and which words you type after which, so suggestions and next-word predictions get better. A word keeb doesn't know is only learned the second time you type it; until then it's noted (up to 2,000 such words, oldest dropped first) and never suggested. How much is kept is limited: at most 4,000 words that aren't in keeb's word lists and 30,000 word pairs (100 after any one word). Past that, the ones used least, and longest ago, are dropped. keeb doesn't learn anything typed in password fields, or in fields that ask keyboards not to learn or suggest. You can turn learning off, remove single words under **Dictionaries → Learned words** (or by long-pressing a suggestion), or delete everything learned under **Dictionaries → Forget learned words**.

**Clipboard history:** while keeb is your keyboard, it remembers the text you copy, so the clipboard panel can paste it again. Only the last 20 copies are kept, for at most an hour, in memory only: nothing is written to storage, and they are gone when the keyboard restarts. Copies that an app marks as sensitive (Android 13 and later, e.g. from password managers) are never kept. On older Android versions apps can't mark copies as sensitive, so a password you copy stays in the history for up to an hour. The history is never shown in password fields. You can turn it off under **Typing → Clipboard history**. **Pinned clips:** long-pressing a copy in the clipboard row pins it. Pinned copies are saved in keeb's private storage until you unpin them, are never shown in password fields, are left out of cloud backup, and are included in your own backup file. Don't pin passwords. The incognito key stops both learning and clipboard history until you tap it again or the keyboard restarts.

**Spoken echo:** if you turn it on, keeb hands each character or word you type to the text-to-speech engine you picked in Android settings, to be said aloud. keeb doesn't store it. What the engine does with it is up to the engine; the one that comes with most phones works offline. Nothing is said in password fields.

**QR codes:** **From QR pictures…** reads only the pictures you pick, to find keeb codes in them. keeb doesn't keep the pictures and has no camera permission.

**Spell checker:** if you choose keeb as Android's spell checker, apps send it the words in their text fields so it can underline typos, whatever keyboard you use. keeb checks each word against its word lists and your learned words, then forgets it. It doesn't learn or store anything from spell checking.

**Backup:** if Android backup is on, your settings and layouts can be included in your Google backup. Settings include your text shortcuts, your never-correct words, your recent emoji and your recorded macro, so don't put anything there you wouldn't want in that backup. A macro recorded in a password field or while incognito is never saved. Learned words are left out of cloud backup. They only move when you transfer directly from an old phone to a new one.

**Your own backups:** **Settings → Backup → Back up** makes one file with your settings, layouts, imported lists and learned words, and hands it to Android's share menu. Where it goes is up to you. Anyone who gets the file can read your learned words, so keep it somewhere private.

**Sharing:** keeb shares no data with anyone. A backup file goes only where you send it.

**Deleting your data:** uninstalling keeb removes everything it stored. You can also clear it in Android's app settings.

**Contact:** open an issue at the project's repository.

Last updated 2026-11-28.

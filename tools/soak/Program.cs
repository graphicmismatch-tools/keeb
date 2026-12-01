using System.Diagnostics;
using Keeb.Core;

// Long-use soak test: types months' worth of English through KeyboardState (the keyboard's real logic, learning,
// autocorrect and predictions on) and reports, every checkpoint, whether keystrokes get slower, memory grows, and how
// big and slow the learned words are to save and load (the IME saves them each time the keyboard closes, and loads
// them on every rebuild).
//   dotnet run -c Release --project tools/soak -- [words=400000] [checkpoint=50000] [newWordRate=0.01] [seed=1]
int total = args.Length > 0 ? int.Parse(args[0]) : 400_000;
int every = args.Length > 1 ? int.Parse(args[1]) : 50_000;
double newRate = args.Length > 2 ? double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 0.01;
var rng = new Random(args.Length > 3 ? int.Parse(args[3]) : 1);

var layout = Emoji.Expand(Json.BuiltinLayout("qwerty"));
Dictionary? dict = null;
var kb = new KeyboardState([layout], new Settings(), lang => dict ??= Json.BuiltinDictionary(lang), _ => null);
var geo = new Geometry(layout, "base", 411, 280);
kb.Geometry = geo;
var keyFor = geo.Keys.Where(b => b.Key.Tap is TextAction { Text: [_] }).GroupBy(b => ((TextAction)b.Key.Tap).Text[0]).ToDictionary(g => g.Key, g => g.First().Key);
var space = geo.Keys.First(b => b.Key.Tap is SpaceAction).Key;
kb.StartInput(false);
var d = kb.Suggest!.Dictionary;

// Words by frequency, Zipf-sampled from the top 30,000 plain lower-case ones.
var vocab = d.All.Where(w => w.Word.All(c => c is >= 'a' and <= 'z')).OrderByDescending(w => w.Freq).Take(30_000).Select(w => w.Word).ToArray();
var cdf = new double[vocab.Length];
double acc = 0;
for (int i = 0; i < vocab.Length; i++) cdf[i] = acc += 1.0 / (i + 1);
string Sample() { int i = Array.BinarySearch(cdf, rng.NextDouble() * acc); return vocab[i < 0 ? ~i : i]; }
// New words a person really uses (names, slang, places): a few thousand, reused, plus the odd one-off typo.
var coined = Enumerable.Range(0, 5000).Select(_ => new string(Enumerable.Range(0, rng.Next(4, 9)).Select(_ => (char)('a' + rng.Next(26))).ToArray())).ToArray();
string Typo(string w)
{
    if (w.Length < 3) return w;
    int i = rng.Next(w.Length - 1);
    return w[..i] + w[i + 1] + w[i] + w[(i + 2)..];
}

long ms = 0, keys = 0;
var times = new List<double>(every * 7);
var sw = new Stopwatch();
void Press(Key k)
{
    ms += 120;
    sw.Restart();
    kb.Handle(new Gesture(GestureKind.Press, 1, k, ms));
    kb.Handle(new Gesture(GestureKind.Tap, 1, k, ms + 60) { Final = true });
    sw.Stop();
    times.Add(sw.Elapsed.TotalMicroseconds);
    keys++;
}

Console.WriteLine($"en list: {d.Count} words");
var listed = Json.BuiltinDictionary("en")!;
// Fixed probes, the same work at every checkpoint, to tell which part got slower.
var probeWords = vocab.Take(2000).Where((_, i) => i % 10 == 0).ToArray();
var probe = new Suggest(d) { Adjacent = geo.Adjacent, AdjacentFolded = geo.AdjacentFolded };
string Probes()
{
    var t = Stopwatch.StartNew(); int n = 0;
    foreach (var w in probeWords) for (int i = 1; i <= w.Length; i++) { probe.MaxDistance = 2; probe.For(w[..i]); n++; }
    var forUs = t.Elapsed.TotalMicroseconds / n;
    t.Restart();
    foreach (var w in probeWords) d.Next(w);
    var nextUs = t.Elapsed.TotalMicroseconds / probeWords.Length;
    t.Restart();
    foreach (var w in probeWords) d.Complete(w[..1], 50);
    var completeUs = t.Elapsed.TotalMicroseconds / probeWords.Length;
    return $"{forUs:F0}\t{nextUs:F0}\t{completeUs:F0}";
}
Console.WriteLine("words\tkeys\tus/key avg\tp99\tmax\theap MB\tuser words\tnew words\tuser pairs\tsave ms\tsave KB\tload ms\tFor us\tNext us\tComplete(1) us");
Console.WriteLine($"0\t\t\t\t\t\t\t\t\t\t\t\t{Probes()}");
for (int n = 1; n <= total; n++)
{
    var r = rng.NextDouble();
    var w = r < newRate * 0.3 ? new string(Enumerable.Range(0, rng.Next(5, 10)).Select(_ => (char)('a' + rng.Next(26))).ToArray()) // a one-off
        : r < newRate ? coined[(int)Math.Min(coined.Length - 1, -Math.Log(rng.NextDouble()) * 400)]
        : r < newRate + 0.03 ? Typo(Sample()) : Sample();
    foreach (var c in w) if (keyFor.TryGetValue(c, out var k)) Press(k);
    Press(space);
    if (n % 25 == 0) kb.StartInput(false); // a new text field now and then
    if (n % 250 == 0) d.TrimLearned(); // the keyboard closes: the IME saves learned words, trimmed to the limits
    if (n % every != 0) continue;

    times.Sort();
    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
    var heap = GC.GetTotalMemory(true) / 1e6;
    var save = Stopwatch.StartNew();
    var words = d.ExportUserWords();
    var pairs = d.ExportUserPairs();
    save.Stop();
    var load = Stopwatch.StartNew();
    var fresh = Json.BuiltinDictionary("en")!;
    var baseLoad = load.Elapsed.TotalMilliseconds;
    load.Restart();
    fresh.ImportUserWords(words);
    fresh.ImportPairs(pairs, learned: true);
    load.Stop();
    Console.WriteLine($"{n}\t{keys}\t{times.Average():F1}\t{times[(int)(times.Count * 0.99)]:F0}\t{times[^1]:F0}\t{heap:F0}\t{d.UserWords.Count}\t{d.UserWords.Keys.Count(w => !listed.Contains(w))}\t{pairs.Count(c => c == '\n') + (pairs.Length > 0 ? 1 : 0)}\t{save.Elapsed.TotalMilliseconds:F0}\t{(words.Length + pairs.Length) / 1024}\t{load.Elapsed.TotalMilliseconds:F0} (+{baseLoad:F0} list)\t{Probes()}");
    times.Clear();
}

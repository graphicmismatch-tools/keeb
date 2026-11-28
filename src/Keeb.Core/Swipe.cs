namespace Keeb.Core;

/// <summary>
/// Shape-matching swipe decoder. Resamples the finger path, keeps only words whose first and last letters sit near
/// the path's ends, and scores each word's ideal key-center path (from the live Geometry) against it.
/// </summary>
public static class Swipe
{
    public const int Samples = 32;
    /// <summary>How much frequency matters against shape, in key units per e-fold of frequency.</summary>
    public static float FrequencyWeight { get; set; } = 0.05f;
    /// <summary>How far from the path, in key units, a word's letter's key may be before the word isn't scored at all.</summary>
    public const float PruneUnits = 1.2f;

    public static List<string> Decode(IReadOnlyList<Point> path, Geometry geometry, Dictionary dictionary, int max = 3)
    {
        if (path.Count < 2 || geometry.Centers.Count == 0) return [];
        var input = Resample(path);
        var starts = Near(geometry, path[0]);
        var ends = Near(geometry, path[^1]);

        // Only words whose every key the path passes near, in order: the trie walk skips the rest, so huge imported lists
        // cost little more than the bundled ones.
        var dense = Resample(path, Samples * 2);
        float reach = geometry.Unit * PruneUnits;
        int Step(char c, int from)
        {
            if (!geometry.Centers.TryGetValue(c, out var center)) return -1;
            for (int j = from; j < dense.Length; j++) if ((dense[j] - center).Length <= reach) return j;
            return -1;
        }
        var scored = new List<(string Word, double Score)>();
        var ideal = new List<Point>();
        foreach (var (word, _, folded, freq) in dictionary.StartingWith(starts, Step))
        {
            if (folded.Length < 2 || !ends.Contains(folded[^1])) continue;
            ideal.Clear();
            char prev = '\0';
            bool ok = true;
            foreach (char c in folded)
            {
                if (c == prev) continue; // "hello" is swiped h-e-l-o
                prev = c;
                if (!geometry.Centers.TryGetValue(c, out var center)) { ok = false; break; }
                ideal.Add(center);
            }
            if (!ok) continue;
            var target = Resample(ideal);
            double dist = 0;
            for (int i = 0; i < Samples; i++) dist += (input[i] - target[i]).Length;
            dist /= Samples * geometry.Unit;
            scored.Add((word, dist - FrequencyWeight * Math.Log(Math.Max(freq, 1))));
        }
        return [.. scored.OrderBy(s => s.Score).Take(max).Select(s => s.Word)];
    }

    /// <summary>Letters whose key centers are within one key unit of the point, plus the nearest letter.</summary>
    static HashSet<char> Near(Geometry g, Point p)
    {
        var set = new HashSet<char>();
        char nearest = default;
        float best = float.MaxValue;
        foreach (var (c, center) in g.Centers)
        {
            float d = (center - p).Length;
            if (d <= g.Unit) set.Add(c);
            if (d < best) (best, nearest) = (d, c);
        }
        set.Add(nearest);
        return set;
    }

    /// <summary>Samples points evenly spaced along the polyline.</summary>
    public static Point[] Resample(IReadOnlyList<Point> path, int n = Samples)
    {
        var result = new Point[n];
        float total = 0;
        for (int i = 1; i < path.Count; i++) total += (path[i] - path[i - 1]).Length;
        if (total == 0) { Array.Fill(result, path[0]); return result; }
        float step = total / (n - 1), walked = 0;
        int seg = 1;
        for (int k = 0; k < n; k++)
        {
            float want = k * step;
            while (seg < path.Count - 1 && walked + (path[seg] - path[seg - 1]).Length < want)
            { walked += (path[seg] - path[seg - 1]).Length; seg++; }
            var a = path[seg - 1]; var b = path[seg];
            float len = (b - a).Length;
            float t = len == 0 ? 0 : Math.Clamp((want - walked) / len, 0, 1);
            result[k] = new Point(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }
        return result;
    }
}

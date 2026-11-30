using Keeb.Core;
using Keeb.Core.Composers;

/// <summary>Every built-in layout: loads, types, can be laid out, and every page can be reached and left.</summary>
public class LayoutSanityTests
{
    public static TheoryData<string> Names => [.. Json.BuiltinLayoutNames];

    static IEnumerable<KeyAction> Actions(Key k) => new[] { k.Tap }.Concat(k.LongPress).Concat(k.Flick.Values).Concat(k.FlickBack.Values)
        .Concat(k.LongFlick.Values).Concat(k.Behavior is ModTap m ? [m.Hold] : []);

    [Theory, MemberData(nameof(Names))]
    public void Loads(string name)
    {
        var l = Json.BuiltinLayout(name);
        Assert.Equal(name, l.Name);
        Assert.Empty(l.Validate());
        Assert.Equal(Json.Save(l), Json.Save(Json.LoadLayout(Json.Save(l))));
        var culture = System.Globalization.CultureInfo.GetCultureInfo(l.Language);
        Assert.NotEqual("", culture.ThreeLetterISOLanguageName);
        if (l.Composer is not null) Assert.NotNull(IComposer.Create(l.Composer, l.Language));
    }

    [Theory, MemberData(nameof(Names))]
    public void BaseTypesAndEdits(string name)
    {
        var l = Json.BuiltinLayout(name);
        var keys = l.Layers[0].Rows.SelectMany(r => r.Keys).ToList();
        bool Has<T>() => keys.SelectMany(Actions).Any(a => a is T) || l.Chords.Any(c => c.Action is T);
        Assert.True(Has<BackspaceAction>(), "backspace");
        Assert.True(Has<SpaceAction>(), "space");
        Assert.True(Has<EnterAction>(), "enter");
        if (name != "numpad") Assert.True(Has<NextLayoutAction>(), "🌐"); // numpad is only for number fields
    }

    [Theory, MemberData(nameof(Names))]
    public void EveryPageCanBeReachedAndLeft(string name)
    {
        var l = Json.BuiltinLayout(name);
        var reach = new HashSet<string> { l.Layers[0].Id };
        var queue = new Queue<string>(reach);
        while (queue.TryDequeue(out var id))
            foreach (var a in l.Find(id)!.Rows.SelectMany(r => r.Keys).SelectMany(Actions).OfType<LayerAction>())
                if (reach.Add(a.Target)) queue.Enqueue(a.Target);
        // The flick layouts carry their symbols on flicks; the symbol pages they inherit from qwerty go unused.
        string[] unused = name is "thumbkey-en" or "messagease-en" or "flickboard-en" ? ["symbols", "symbols2"] : [];
        Assert.DoesNotContain(l.Layers, x => !reach.Contains(x.Id) && !unused.Contains(x.Id));
        foreach (var layer in l.Layers.Skip(1).Where(x => reach.Contains(x.Id)))
            Assert.True(layer.Rows.SelectMany(r => r.Keys).SelectMany(Actions).Any(a => a is LayerAction), $"'{layer.Id}' has no way back");
    }

    [Theory, MemberData(nameof(Names))]
    public void EveryPageLaysOut(string name)
    {
        var l = Json.BuiltinLayout(name);
        foreach (var layer in l.AllLayers)
        {
            foreach (bool landscape in new[] { false, true })
                Assert.NotEmpty(new Geometry(l, layer.Id, 1000, 400, landscape).Keys);
            var widths = layer.Rows.Select(r => r.Keys.Sum(k => k.Width)).ToList();
            if (name != "braille") // braille's dot keys sit in a short row on purpose
                Assert.True(widths.Max() - widths.Min() <= 3, $"'{layer.Id}' rows are {string.Join("/", widths)} keys wide");
            Assert.All(layer.Rows.SelectMany(r => r.Keys), k => Assert.True(k.Width > 0));
        }
    }
}

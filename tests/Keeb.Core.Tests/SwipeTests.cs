using Keeb.Core;

public class SwipeTests
{
    static readonly Geometry Qwerty = new(Json.BuiltinLayout("qwerty"), "base", 1080, 600);
    static readonly Dictionary En = Json.BuiltinDictionary("en")!;

    /// <summary>A finger path through the key centers of the letters, with points every few pixels and a little wobble.</summary>
    static List<Point> PathThrough(string letters)
    {
        var path = new List<Point>();
        var rnd = new Random(7);
        for (int i = 0; i + 1 < letters.Length; i++)
        {
            Point a = Qwerty.Centers[letters[i]], b = Qwerty.Centers[letters[i + 1]];
            for (int s = 0; s < 12; s++)
            {
                float t = s / 12f;
                path.Add(new(a.X + (b.X - a.X) * t + rnd.Next(-6, 7), a.Y + (b.Y - a.Y) * t + rnd.Next(-6, 7)));
            }
        }
        path.Add(Qwerty.Centers[letters[^1]]);
        return path;
    }

    [Fact]
    public void HeloPathRanksHelloFirst()
    {
        var words = Swipe.Decode(PathThrough("helo"), Qwerty, En);
        Assert.Equal("hello", words[0]);
    }

    [Theory]
    [InlineData("the", "the")]
    [InlineData("good", "good")]
    [InlineData("wprld", "world")]
    public void OtherWords(string keys, string expected) => Assert.Equal(expected, Swipe.Decode(PathThrough(keys), Qwerty, En)[0]);

    [Fact]
    public void SwipeThroughKeyboardStateComposesTheWord()
    {
        var kb = new KeyboardState([Json.BuiltinLayout("qwerty")], new Settings()) { Geometry = Qwerty };
        var h = Qwerty.HitTest(Qwerty.Centers['h'])!.Key;
        var fx = kb.Handle(new(GestureKind.Swipe, 1, h, 0) { Path = PathThrough("helo"), Final = true });
        Assert.Contains(new SetComposing("hello"), fx);
        fx = kb.Handle(new(GestureKind.Swipe, 1, h, 500) { Path = PathThrough("helo"), Final = true });
        Assert.Equal("hello ", Assert.Single(fx.OfType<Commit>()).Text); // the next swipe adds the space
    }

    [Fact]
    public void ShiftedSwipeCapitalizesInsteadOfShouting()
    {
        var kb = new KeyboardState([Json.BuiltinLayout("qwerty")], new Settings()) { Geometry = Qwerty };
        kb.CapsHint(true); // sentence start
        var h = Qwerty.HitTest(Qwerty.Centers['h'])!.Key;
        var fx = kb.Handle(new(GestureKind.Swipe, 1, h, 0) { Path = PathThrough("helo"), Final = true });
        Assert.Contains(new SetComposing("Hello"), fx);
        Assert.Equal("Hello", kb.CurrentSuggestions[0]);
        Assert.False(kb.Shift);
    }

    [Fact]
    public void ResampleIsEvenlySpaced()
    {
        var r = Swipe.Resample([new(0, 0), new(10, 0), new(10, 10)], 5);
        Assert.Equal([new(0, 0), new(5, 0), new(10, 0), new(10, 5), new(10, 10)], r);
    }
}

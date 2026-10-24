using Dadabe.Core.Chord;
using FluentAssertions;

namespace Dadabe.Core.Tests.Chord;

public class ChordSpecTests
{
    private static readonly ChordGrammar Grammar = ChordGrammarLoader.Load(null);
    private static readonly ChordParser Parser = new(Grammar);
    private static readonly ChordExpander Expander = new(Grammar);

    private static ChordSpec Expand(string symbol) => Expander.Expand(Parser.Parse(symbol));

    private static string[] Functions(ChordSpec s) => s.NaturalToneOrder.Select(t => t.Function).ToArray();

    [Fact]
    public void Triad_natural_tone_order_is_root_third_fifth()
    {
        Functions(Expand("C")).Should().Equal("1", "3", "5");
    }

    [Fact]
    public void Seventh_chord_natural_tone_order_is_root_third_fifth_seventh()
    {
        Functions(Expand("Cmaj7")).Should().Equal("1", "3", "5", "7");
    }

    [Fact]
    public void Extended_chord_natural_tone_order_includes_the_ninth_last()
    {
        Functions(Expand("C9")).Should().Equal("1", "3", "5", "b7", "9");
    }

    [Fact]
    public void Foreign_slash_bass_is_excluded_from_natural_tone_order()
    {
        // C/D appends D as a BassFunction tone (D17) - it isn't part of the
        // stack an inversion is relative to (D58).
        var spec = Expand("C/D");
        spec.Tones.Select(t => t.Function).Should().Contain(ChordSpec.BassFunction);
        Functions(spec).Should().Equal("1", "3", "5");
    }

    [Fact]
    public void Inverted_slash_bass_that_is_already_a_chord_tone_keeps_its_own_function_in_the_order()
    {
        // C/G's bass (G) is already the 5th, so it's not a BassFunction tone at
        // all - the natural order is unaffected by which tone the search asked for.
        Functions(Expand("C/G")).Should().Equal("1", "3", "5");
    }
}

using Dadabe.Core.Chord;
using FluentAssertions;

namespace Dadabe.Core.Tests.Chord;

/// <summary>Key-hypothesis prediction model (D61).</summary>
public class NextChordPredictorTests
{
    private static readonly ChordGrammar Grammar = ChordGrammarLoader.Load(null);
    private static readonly ChordParser Parser = new(Grammar);
    private static readonly ChordExpander Expander = new(Grammar);

    private static ChordSpec Spec(string symbol) => Expander.Expand(Parser.Parse(symbol));

    public static TheoryData<string> Inputs() => new()
    {
        "C", "D", "C#", "Gb", "Dm7", "G7", "Cmaj7", "Bdim", "Bm7b5", "Cdim7", "Caug", "Dsus4", "A5", "Dadd9", "C/E", "F#m",
    };

    [Theory]
    [MemberData(nameof(Inputs))]
    public void Fills_a_50_candidate_request(string input)
    {
        NextChordPredictor.Predict(Spec(input), 50, 0.5).Should().HaveCount(50);
    }

    [Theory]
    [MemberData(nameof(Inputs))]
    public void Every_candidate_parses_and_none_repeats_the_input(string input)
    {
        var spec = Spec(input);
        var inputPcs = spec.PitchClasses.Select(p => p.Value).ToHashSet();
        foreach (var c in NextChordPredictor.Predict(spec, 50, 0.5))
        {
            Parser.TryParse(c.Symbol, out var sym, out var error).Should().BeTrue($"'{c.Symbol}' should parse ({error})");
            var cand = Expander.Expand(sym!);
            var same = cand.Root.PitchClass == spec.Root.PitchClass
                && cand.PitchClasses.Select(p => p.Value).ToHashSet().SetEquals(inputPcs);
            same.Should().BeFalse($"'{c.Symbol}' is the input chord '{input}' again");
            c.Reason.Should().NotBeNullOrEmpty();
        }
    }

    [Theory]
    [MemberData(nameof(Inputs))]
    public void Symbols_are_unique_and_probabilities_descend(string input)
    {
        var results = NextChordPredictor.Predict(Spec(input), 50, 0.5);
        results.Select(c => c.Symbol).Should().OnlyHaveUniqueItems();
        results.Select(c => c.Probability).Should().BeInDescendingOrder();
    }

    [Fact]
    public void Without_context_D_is_read_in_every_key_it_belongs_to()
    {
        // D is I of D, V of G and IV of A: the top two are G (V → I in G /
        // I → IV in D) and A (I → V in D / IV → I in A).
        var top = NextChordPredictor.Predict(Spec("D"), 2, 0.5);
        top.Select(c => c.Symbol).Should().Equal("G", "A");
    }

    [Fact]
    public void Spells_degrees_in_key()
    {
        var fromD = NextChordPredictor.Predict(Spec("D"), 50, 0.5).Select(c => c.Symbol).ToList();
        fromD.Should().Contain("F#m").And.NotContain("Gbm");

        var fromE = NextChordPredictor.Predict(Spec("E"), 50, 0.5).Select(c => c.Symbol).ToList();
        fromE.Should().Contain("C#m").And.NotContain("Dbm");
    }

    [Fact]
    public void Follows_the_inputs_accidental_direction()
    {
        NextChordPredictor.Predict(Spec("C#"), 50, 0.5).Select(c => c.Symbol)
            .Should().NotContain(s => s.Length > 1 && s[1] == 'b');
        NextChordPredictor.Predict(Spec("Db"), 50, 0.5).Select(c => c.Symbol)
            .Should().NotContain(s => s.Contains('#'));
    }

    [Fact]
    public void Dominant_seventh_resolves_to_its_tonic()
    {
        NextChordPredictor.Predict(Spec("G7"), 1, 0.5)[0].Symbol.Should().StartWith("C");
    }

    [Fact]
    public void Seventh_chords_lean_toward_seventh_chords()
    {
        var results = NextChordPredictor.Predict(Spec("Dm7"), 2, 0.5).Select(c => c.Symbol);
        results.Should().Contain("G7", "ii7 → V7 is the canonical move from a m7");
    }

    [Fact]
    public void Power_chords_lean_toward_power_chords()
    {
        var results = NextChordPredictor.Predict(Spec("A5"), 5, 0.5).Select(c => c.Symbol);
        results.Should().Contain(s => s.EndsWith('5'));
    }

    [Fact]
    public void Output_is_deterministic()
    {
        var a = NextChordPredictor.Predict(Spec("Dm7"), 50, 0.5, [Spec("C"), Spec("Am")]);
        var b = NextChordPredictor.Predict(Spec("Dm7"), 50, 0.5, [Spec("C"), Spec("Am")]);
        a.Should().Equal(b);
    }
}

using Dadabe.Core.Chord;
using FluentAssertions;

namespace Dadabe.Core.Tests.Chord;

public class ContextWeightedPredictionTests
{
    private static readonly ChordGrammar Grammar = ChordGrammarLoader.Load(null);
    private static readonly ChordParser Parser = new(Grammar);
    private static readonly ChordExpander Expander = new(Grammar);

    private static ChordSpec Spec(string symbol) => Expander.Expand(Parser.Parse(symbol));

    [Fact]
    public void Without_context_predict_returns_candidates()
    {
        var spec = Spec("Dm7");
        var results = NextChordPredictor.Predict(spec, topN: 5, entropy: 0.5);
        results.Should().HaveCount(5);
        results.All(c => c.Probability > 0).Should().BeTrue();
    }

    [Fact]
    public void With_context_scores_sum_to_approximately_one()
    {
        var spec = Spec("Dm7");
        var context = new[] { Spec("Cmaj7"), Spec("Am7") }.ToList();
        // Probabilities are over the full candidate set; topN only truncates it.
        var results = NextChordPredictor.Predict(spec, int.MaxValue, 0.5, context);
        results.Sum(c => c.Probability).Should().BeApproximately(1.0, precision: 0.01);
    }

    [Fact]
    public void C_major_context_boosts_diatonic_candidates_over_non_diatonic()
    {
        // From Cmaj7, G7 (V7 in C major) and Bbmaj7 (bVIImaj7, borrowed) are both
        // reachable. With a C major context, the diatonic V7 should outscore it.
        var spec = Spec("Cmaj7");
        var context = new[] { Spec("Fmaj7"), Spec("Dm7"), Spec("Cmaj7") }.ToList();
        var results = NextChordPredictor.Predict(spec, 50, entropy: 0.2, context);

        var g7 = results.FirstOrDefault(c => c.Symbol == "G7");
        var bbmaj7 = results.FirstOrDefault(c => c.Symbol == "Bbmaj7");

        g7.Should().NotBeNull("G7 is V7 in C major and should appear in predictions for Cmaj7");
        bbmaj7.Should().NotBeNull("Bbmaj7 is bVIImaj7 and should appear in predictions for Cmaj7");
        g7!.Probability.Should().BeGreaterThan(bbmaj7!.Probability);
    }

    [Fact]
    public void Key_context_decides_whether_D_resolves_as_V_or_moves_on_as_I()
    {
        // G major context: D is V, so the V → I resolution to G dominates.
        var inG = NextChordPredictor.Predict(Spec("D"), 5, 0.5, [Spec("G"), Spec("C"), Spec("Em")]);
        inG[0].Symbol.Should().Be("G");
        inG[0].Reason.Should().Be("V → I in G major");

        // D major context including A: D is I, so A (V) and G (IV) are both live.
        var inD = NextChordPredictor.Predict(Spec("D"), 3, 0.5, [Spec("D"), Spec("Em"), Spec("A")]);
        inD.Select(c => c.Symbol).Should().Contain(["A", "G"]);
    }

    [Fact]
    public void Context_is_weighted_toward_later_chords()
    {
        // Same chords, different order: the context that ends in G major
        // material should rank G higher than the one that ends in D major material.
        var endsInG = NextChordPredictor.Predict(Spec("D"), 50, 0.5, [Spec("A"), Spec("E"), Spec("G"), Spec("C")]);
        var endsInA = NextChordPredictor.Predict(Spec("D"), 50, 0.5, [Spec("G"), Spec("C"), Spec("A"), Spec("E")]);

        double P(IReadOnlyList<NextChordCandidate> r, string s) => r.First(c => c.Symbol == s).Probability;
        P(endsInG, "G").Should().BeGreaterThan(P(endsInA, "G"));
    }

    [Fact]
    public void High_entropy_context_produces_flatter_distribution_than_low_entropy()
    {
        var spec = Spec("G7");
        var context = new[] { Spec("Cmaj7") }.ToList();

        var lowEntropy = NextChordPredictor.Predict(spec, 5, entropy: 0.1, context);
        var highEntropy = NextChordPredictor.Predict(spec, 5, entropy: 5.0, context);

        double lowSpread = lowEntropy.Max(c => c.Probability) - lowEntropy.Min(c => c.Probability);
        double highSpread = highEntropy.Max(c => c.Probability) - highEntropy.Min(c => c.Probability);

        lowSpread.Should().BeGreaterThan(highSpread);
    }
}

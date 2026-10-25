using Dadabe.Core.Chord;
using Dadabe.Core.Transform;
using FluentAssertions;

namespace Dadabe.Core.Tests.Transform;

public class TriadInferenceTests
{
    private static readonly ChordGrammar Grammar = ChordGrammarLoader.Load(workingDirectory: null);
    private static readonly ChordParser Parser = new(Grammar);
    private static readonly TriadInference Inference = new(Grammar);
    private static readonly int[] FSharp = [6];

    private static TriadInferenceResult Infer((int, bool)? key, params string[] chords) =>
        Inference.Infer([.. chords.Select(c => (ChordSymbol?)Parser.Parse(c))], key);

    private static TriadReading First((int, bool)? key, params string[] chords) => Infer(key, chords).Readings[0]!;

    [Fact]
    public void A_power_chord_takes_the_third_its_neighbors_carry()
    {
        var reading = First(null, "D5/A", "Bm", "G", "A");

        reading.Kind.Should().Be(TriadReadingKind.Inferred);
        reading.Triad!.ToSymbol().Should().Be("D");
        reading.Candidates[0].Evidence.Select(e => e.Description)
            .Should().Contain("F# sounds in Bm (the next chord)");
    }

    [Fact]
    public void Step_one_records_the_chord_as_written()
    {
        var a = First(null, "D5/A", "Bm").Analysis;

        a.Root.ToString().Should().Be("D");
        a.QualityName.Should().Be("power chord (5)");
        a.PitchContent.Select(n => n.ToString()).Should().BeEquivalentTo("D", "A");
        a.Bass!.Value.ToString().Should().Be("A");
        a.Third.Should().BeNull();
    }

    [Fact]
    public void The_power_chord_shape_and_bass_are_kept_as_metadata()
    {
        var retained = First(null, "D5/A", "Bm").Retained;

        retained.Shape.Should().Be("5");
        retained.Bass!.Value.ToString().Should().Be("A");
        retained.Describe().Should().Be("power-chord voicing (5), bass A");
    }

    [Theory]
    [InlineData(0, false, "Dm")] // C major: F natural
    [InlineData(2, false, "D")]  // D major: F#
    [InlineData(9, true, "Dm")]  // A minor: F natural
    [InlineData(7, false, "D")]  // G major: F#
    public void A_given_key_decides_a_lone_power_chord(int keyPc, bool minor, string expected)
    {
        First((keyPc, minor), "D5").Triad!.ToSymbol().Should().Be(expected);
    }

    [Fact]
    public void A_given_key_outweighs_one_neighbor()
    {
        // Bm next door says F#, but the song is in C.
        First((0, false), "D5", "Bm").Triad!.ToSymbol().Should().Be("Dm");
    }

    [Fact]
    public void Without_context_a_power_chord_stays_ambiguous()
    {
        var reading = First(null, "D5");

        reading.Kind.Should().Be(TriadReadingKind.Ambiguous);
        reading.Triad.Should().BeNull();
        reading.Candidates.Select(c => c.Triad.ToSymbol()).Should().BeEquivalentTo("D", "Dm");
    }

    [Fact]
    public void Tied_best_fit_keys_give_no_key_evidence()
    {
        // D5 G5 A5 fits C major as well as G major, so the key can't pick F or F#.
        var result = Infer(null, "D5", "G5", "A5");

        result.Key.IsGiven.Should().BeFalse();
        result.Key.Keys.Count.Should().BeGreaterThan(1);
        result.Readings[0]!.Kind.Should().Be(TriadReadingKind.Ambiguous);
    }

    [Fact]
    public void A_bass_on_the_third_decides_it()
    {
        var reading = First(null, "D5/F#");

        reading.Triad!.ToSymbol().Should().Be("D");
        reading.Candidates[0].Evidence.Should().Contain(e => e.Weight == TriadInference.OwnPitchWeight);
    }

    [Fact]
    public void Melody_over_the_chord_counts()
    {
        var reading = Inference.Infer([Parser.Parse("D5")], key: null, melody: [FSharp]).Readings[0]!;

        reading.Triad!.ToSymbol().Should().Be("D");
    }

    [Theory]
    [InlineData("Dsus4", "sus4")]
    [InlineData("D7sus4", "7")]
    public void Suspended_chords_are_inferred_too(string chord, string shape)
    {
        var reading = First(null, chord, "Bm", "G");

        reading.Kind.Should().Be(TriadReadingKind.Inferred);
        reading.Triad!.ToSymbol().Should().Be("D");
        reading.Retained.Shape.Should().Be(shape);
    }

    [Theory]
    [InlineData("C", TriadReadingKind.Written, "C")]
    [InlineData("C/E", TriadReadingKind.Written, "C")]
    [InlineData("Cmaj7", TriadReadingKind.Core, "C")]
    [InlineData("Am7", TriadReadingKind.Core, "Am")]
    public void A_stated_third_needs_no_inference(string chord, TriadReadingKind kind, string triad)
    {
        var reading = First(null, chord);

        reading.Kind.Should().Be(kind);
        reading.Triad!.ToSymbol().Should().Be(triad);
        reading.Candidates.Should().ContainSingle();
    }

    [Theory]
    [InlineData("Bdim")]
    [InlineData("Caug")]
    public void Diminished_and_augmented_chords_have_no_reading(string chord)
    {
        var reading = First(null, chord);

        reading.Kind.Should().Be(TriadReadingKind.None);
        reading.Triad.Should().BeNull();
    }

    [Fact]
    public void Unparsed_chords_read_as_null_and_add_no_evidence()
    {
        var result = Inference.Infer([Parser.Parse("D5"), null]);

        result.Readings[1].Should().BeNull();
        result.Readings[0]!.Kind.Should().Be(TriadReadingKind.Ambiguous);
    }

    [Fact]
    public void Inference_is_deterministic()
    {
        var a = Infer(null, "D5/A", "Bm", "G5", "A5", "D5");
        var b = Infer(null, "D5/A", "Bm", "G5", "A5", "D5");

        a.Readings.Select(r => (r!.Triad?.ToSymbol(), r.Candidates.Select(c => c.Score).ToList()))
            .Should().BeEquivalentTo(b.Readings.Select(r => (r!.Triad?.ToSymbol(), r.Candidates.Select(c => c.Score).ToList())), o => o.WithStrictOrdering());
    }

    [Theory]
    [InlineData("F minor", 5, true)]
    [InlineData("Bb major", 10, false)]
    [InlineData("D min", 2, true)]
    [InlineData("F#m", 6, true)]
    [InlineData("G", 7, false)]
    public void Song_key_names_parse(string text, int pc, bool minor)
    {
        ModalInterchange.TryParseKeyName(text, out var key).Should().BeTrue();
        key.Should().Be((pc, minor));
    }
}

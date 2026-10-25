using Dadabe.Core.Chord;
using Dadabe.Core.Transform;
using FluentAssertions;

namespace Dadabe.Core.Tests.Transform;

public class PlrTests
{
    private static readonly ChordGrammar Grammar = ChordGrammarLoader.Load(workingDirectory: null);
    private static readonly ChordParser Parser = new(Grammar);
    private static readonly PlrTransform Transform = new(Grammar);

    private static ChordSymbol[] ParseAll(params string[] chords) => [.. chords.Select(Parser.Parse)];

    private static string Apply(string chord, string op)
    {
        var result = Transform.Apply([Parser.Parse(chord)], new Dictionary<string, object> { ["op"] = op });
        return result.Chords[0];
    }

    [Theory]
    [InlineData("C", "P", "Cm")]
    [InlineData("C", "L", "Em")]
    [InlineData("C", "R", "Am")]
    public void Major_triad_operations_match_the_table(string input, string op, string expected)
    {
        Apply(input, op).Should().Be(expected);
    }

    [Theory]
    [InlineData("Cm", "P", "C")]
    [InlineData("Em", "L", "C")]
    [InlineData("Am", "R", "C")]
    public void Minor_triad_operations_are_the_inverse(string input, string op, string expected)
    {
        Apply(input, op).Should().Be(expected);
    }

    [Theory]
    [InlineData("P")]
    [InlineData("L")]
    [InlineData("R")]
    public void Each_operation_is_its_own_inverse(string op)
    {
        var chord = Parser.Parse("C");
        var once = Transform.Apply([chord], new Dictionary<string, object> { ["op"] = op });
        var onceChord = Parser.Parse(once.Chords[0]);
        var twice = Transform.Apply([onceChord], new Dictionary<string, object> { ["op"] = op });

        twice.Chords[0].Should().Be("C");
    }

    [Fact]
    public void NonTriads_are_skipped_and_reported_with_inference_off()
    {
        var chord = Parser.Parse("Cmaj7");
        var result = Transform.Apply([chord], new Dictionary<string, object> { ["op"] = "P", ["infer"] = "false" });

        result.Chords[0].Should().Be("Cmaj7");
        result.Notes.Should().ContainSingle(n => n.Kind == "skipped" && n.Index == 0);
    }

    [Fact]
    public void An_extended_chord_acts_through_its_triad_and_reports_what_it_kept()
    {
        var result = Transform.Apply([Parser.Parse("Cmaj7/E")], new Dictionary<string, object> { ["op"] = "L" });

        result.Chords[0].Should().Be("Em");
        result.Notes.Should().ContainSingle(n => n.Kind == "approximated" && n.Index == 0)
            .Which.Message.Should().Contain("maj7").And.Contain("bass E");
    }

    [Fact]
    public void A_power_chord_is_moved_as_the_triad_its_context_implies()
    {
        // F# in Bm and G (and the key of D) make D5/A a D major chord; L(D) = F#m.
        var chords = ParseAll("D5/A", "Bm", "G", "A");
        var result = Transform.Apply(chords, new Dictionary<string, object> { ["op"] = "L" });

        result.Chords.Should().Equal("F#m", "G", "Bm", "C#m");
        result.Notes.Should().ContainSingle(n => n.Kind == "inferred" && n.Index == 0)
            .Which.Message.Should().Contain("read as D ").And.Contain("power-chord voicing (5), bass A");
    }

    [Fact]
    public void A_given_key_decides_a_power_chord_on_its_own()
    {
        var result = Transform.Apply([Parser.Parse("D5")], new Dictionary<string, object> { ["op"] = "P", ["key"] = "C" });

        result.Chords[0].Should().Be("D", "the key of C makes D5 a Dm (F natural), and P(Dm) = D");
    }

    [Theory]
    [InlineData("infer", "false")]
    [InlineData("strictness", "strict")]
    public void Inference_can_be_turned_off(string param, string value)
    {
        var chords = ParseAll("D5/A", "Bm", "G");
        var result = Transform.Apply(chords, new Dictionary<string, object> { ["op"] = "L", [param] = value });

        result.Chords[0].Should().Be("D5/A");
        result.Notes.Should().ContainSingle(n => n.Kind == "skipped" && n.Index == 0);
    }

    [Fact]
    public void A_power_chord_without_context_is_skipped_as_ambiguous()
    {
        var result = Transform.Apply([Parser.Parse("D5")], new Dictionary<string, object> { ["op"] = "L" });

        result.Chords[0].Should().Be("D5");
        result.Notes.Should().ContainSingle(n => n.Kind == "skipped")
            .Which.Message.Should().Contain("D or Dm");
    }
}

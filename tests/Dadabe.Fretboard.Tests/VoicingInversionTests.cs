using System.Collections.Immutable;
using Dadabe.Core;
using Dadabe.Core.Chord;
using FluentAssertions;

namespace Dadabe.Fretboard.Tests;

/// <summary>D58: <see cref="Voicing.Inversion"/> / <see cref="Voicing.InversionLabel"/>.</summary>
public class VoicingInversionTests
{
    private static readonly Environment Env = Environment.Default();
    private static readonly ChordParser Parser = new(Env.Catalogs.ChordGrammar);
    private static readonly ChordExpander Expander = new(Env.Catalogs.ChordGrammar);
    private static readonly Tuning Standard = Env.Catalogs.Tunings.Get("STANDARD");

    private static VoicingSet SearchIn(string symbol, SearchParams? p = null)
    {
        var spec = Expander.Expand(Parser.Parse(symbol));
        return VoicingSearch.Search(spec, Standard, Env.HandModel, p ?? SearchParams.Default, Env.Catalogs.VoicingCategories);
    }

    [Theory]
    [InlineData(0, "root position")]
    [InlineData(1, "1st inversion")]
    [InlineData(2, "2nd inversion")]
    [InlineData(3, "3rd inversion")]
    public void Each_inversion_of_a_seventh_chord_is_tracked_and_labeled(int ordinal, string expectedLabel)
    {
        var set = SearchIn("Cmaj7", SearchParams.Default with { RequireInversion = ordinal });

        set.Voicings.Should().NotBeEmpty();
        set.Voicings.Should().OnlyContain(v => v.Inversion == ordinal);
        set.Voicings.Should().OnlyContain(v => v.InversionLabel == expectedLabel);
    }

    [Fact]
    public void An_all_muted_voicing_has_no_inversion()
    {
        var spec = Expander.Expand(Parser.Parse("Cmaj7"));
        var positions = Enumerable.Range(0, Standard.Strings.Length)
            .Select(FretPosition.Mute)
            .ToImmutableArray();
        var voicing = new Voicing(
            spec, Standard, Env.HandModel, positions,
            new Fingering(ImmutableArray<FingerAssignment>.Empty, ImmutableArray<BarreGroup>.Empty, ImmutableArray<MuteAssignment>.Empty),
            structure: "test", comfort: 0.0);

        voicing.Inversion.Should().BeNull();
        voicing.InversionLabel.Should().Be("—");
    }

    [Fact]
    public void A_foreign_slash_bass_voicing_reports_a_slash_label_instead_of_an_inversion_ordinal()
    {
        var set = SearchIn("C/D");

        set.Voicings.Should().NotBeEmpty();
        foreach (var v in set.Voicings)
        {
            v.Inversion.Should().BeNull("a foreign slash bass is not part of the chord's own tone stack");
            v.InversionLabel.Should().Be($"slash ({v.BassNote})");
        }
    }
}

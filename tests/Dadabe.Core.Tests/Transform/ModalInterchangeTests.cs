using Dadabe.Core.Chord;
using Dadabe.Core.Transform;
using FluentAssertions;

namespace Dadabe.Core.Tests.Transform;

public class ModalInterchangeTests
{
    private static readonly ChordGrammar Grammar = ChordGrammarLoader.Load(workingDirectory: null);
    private static readonly ChordParser Parser = new(Grammar);
    private static readonly (int, bool) CMajor = (0, false);

    private static ModalGrid Build(params string[] chords) =>
        ModalInterchange.Build([.. chords.Select(Parser.Parse)], Grammar, CMajor)!;

    private static ModalRow Row(ModalGrid grid, string mode) => grid.Rows.Single(r => r.Mode == mode);

    [Fact]
    public void Rows_are_the_seven_modes_with_the_keys_own_mode_marked_home()
    {
        var grid = Build("C", "F", "G");

        grid.Rows.Select(r => r.Mode).Should().Equal(ModalInterchange.Modes);
        grid.Rows.Where(r => r.IsHome).Select(r => r.Mode).Should().Equal("ionian");
        Row(grid, "ionian").Cells.Should().OnlyContain(c => !c.Changed);
    }

    [Fact]
    public void Each_cell_is_the_parallel_mode_transform_of_that_chord()
    {
        var grid = Build("C", "F", "G");

        Row(grid, "mixolydian").Cells.Select(c => (c.Symbol, c.Changed))
            .Should().Equal(("C", false), ("F", false), ("Gm", true));
        Row(grid, "aeolian").Cells.Select(c => c.Symbol).Should().Equal("Cm", "Fm", "Gm");
        Row(grid, "lydian").Cells.Select(c => c.Symbol).Should().Equal("C", "F#dim", "G");
    }

    [Fact]
    public void Out_of_key_chords_are_left_alone_with_a_reason_but_show_which_modes_contain_them()
    {
        var grid = Build("C", "F", "G", "Bb");

        grid.Degrees.Should().Equal(0, 3, 4, null);
        grid.Rows.Select(r => r.Cells[3]).Should().OnlyContain(c => c.Symbol == "Bb" && !c.Changed && c.Unchanged != null);
        grid.Rows.Where(r => r.Cells[3].Contains).Select(r => r.Mode)
            .Should().Equal("dorian", "mixolydian", "aeolian");
    }

    [Fact]
    public void ContainsCount_counts_the_chords_a_mode_holds_as_written()
    {
        var grid = Build("C", "F", "G", "Bb");

        Row(grid, "ionian").ContainsCount.Should().Be(3);
        Row(grid, "mixolydian").ContainsCount.Should().Be(3);
        Row(grid, "locrian").ContainsCount.Should().Be(0);
    }

    [Fact]
    public void Extended_chords_must_fit_whole_to_count_as_contained()
    {
        var grid = Build("Cmaj7");

        grid.Rows.Where(r => r.Cells[0].Contains).Select(r => r.Mode).Should().Equal("ionian", "lydian");
    }

    [Fact]
    public void A_minor_key_is_at_home_in_aeolian()
    {
        var grid = ModalInterchange.Build([Parser.Parse("Am"), Parser.Parse("Dm"), Parser.Parse("E")], Grammar, (9, true))!;

        grid.KeyName.Should().Be("Am");
        grid.Rows.Single(r => r.IsHome).Mode.Should().Be("aeolian");
    }

    [Fact]
    public void Without_an_override_the_key_is_inferred()
    {
        ChordSymbol[] chords = [Parser.Parse("Em"), Parser.Parse("Am"), Parser.Parse("B7")];
        var expander = new ChordExpander(Grammar);

        ModalInterchange.Build(chords, Grammar)!.Key
            .Should().Be(KeyInference.InferKey([.. chords.Select(c => expander.Expand(c))])!.Value);
    }

    [Theory]
    [InlineData("C", 0, false)]
    [InlineData("F#m", 6, true)]
    [InlineData(" Bbm ", 10, true)]
    public void TryParseKey_reads_transform_key_text(string text, int pc, bool minor)
    {
        ModalInterchange.TryParseKey(text, out var key).Should().BeTrue();
        key.Should().Be((pc, minor));
    }

    [Theory]
    [InlineData("")]
    [InlineData("H")]
    [InlineData(null)]
    public void TryParseKey_rejects_non_keys(string? text)
    {
        ModalInterchange.TryParseKey(text, out _).Should().BeFalse();
    }
}

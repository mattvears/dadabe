using Dadabe.Core.Chord;
using Dadabe.Editor.Services;
using FluentAssertions;

namespace Dadabe.Editor.Tests;

public class PlrGraphBuilderTests
{
    private static readonly ChordGrammar Grammar = ChordGrammarLoader.Load(workingDirectory: null);
    private static readonly ChordParser Parser = new(Grammar);

    private static Slices.PlrGraphModel Build(params string[] chords) =>
        PlrGraphBuilder.Build(new ProgressionModel("test", "Test", [.. chords], Tempo: null), Parser, Grammar);

    [Fact]
    public void Each_major_or_minor_chord_gets_its_L_R_and_P_neighbors()
    {
        var graph = Build("C", "F", "G");

        graph.Neighbors.Should().HaveCount(9);
        graph.Neighbors.Where(n => n.ChordIndex == 0).Select(n => (n.Op, n.Symbol))
            .Should().Equal(("L", "Em"), ("R", "Am"), ("P", "Cm"));
    }

    [Fact]
    public void A_step_that_is_a_single_operation_is_labeled_and_its_neighbor_marked()
    {
        var graph = Build("C", "Am7", "G");

        graph.Steps.Select(s => s.Op).Should().Equal("R", null);
        graph.Neighbors.Where(n => n.IsNextChord).Select(n => (n.ChordIndex, n.Op))
            .Should().Equal((0, "R"));
    }

    [Theory]
    [InlineData("Bdim", "not major/minor")]
    [InlineData("Xyz", "can't parse")]
    public void Chords_without_neighbors_are_drawn_with_a_reason(string chord, string note)
    {
        var graph = Build("C", chord);

        graph.Chords[1].Note.Should().Be(note);
        graph.Neighbors.Should().OnlyContain(n => n.ChordIndex == 0);
        graph.Steps.Single().Op.Should().BeNull();
    }

    [Fact]
    public void The_progression_runs_top_to_bottom_with_neighbors_to_the_right()
    {
        var graph = Build("C", "Am", "F", "G", "Em", "Dm");

        graph.Chords.Select(c => c.X).Distinct().Should().ContainSingle();
        graph.Chords.Zip(graph.Chords.Skip(1), (a, b) => b.Y - a.Y)
            .Should().AllSatisfy(d => d.Should().Be(PlrGraphBuilder.RowHeight));
        graph.Steps.Should().AllSatisfy(s => s.Y2.Should().BeGreaterThan(s.Y1));
        graph.Neighbors.Should().OnlyContain(n => n.X > graph.Chords[n.ChordIndex].X);
        graph.Neighbors.Where(n => n.ChordIndex == 0).Select(n => n.Op).Should().Equal("L", "R", "P");
        graph.Neighbors.Where(n => n.ChordIndex == 0).Select(n => n.Y).Should().BeInAscendingOrder();
    }

    [Fact]
    public void The_canvas_fits_every_node_and_the_legend()
    {
        var graph = Build("C", "Am", "F", "G", "Em", "Dm");

        graph.Neighbors.Should().OnlyContain(n =>
            n.X + (PlrGraphBuilder.NeighborWidth / 2) < graph.Width
            && n.Y - (PlrGraphBuilder.NodeHeight / 2) > 0
            && n.Y + (PlrGraphBuilder.NodeHeight / 2) < graph.LegendY);
        (graph.LegendY + (2 * PlrGraphBuilder.LegendLineHeight)).Should().BeLessThan(graph.Height);
    }

    [Fact]
    public void A_short_progression_is_still_wide_enough_for_the_legend()
    {
        Build("C").Width.Should().BeGreaterThanOrEqualTo(PlrGraphBuilder.MinWidth);
    }

    [Fact]
    public void Every_step_between_triads_carries_its_shortest_path()
    {
        var graph = Build("C", "G", "Gmaj7", "Em", "Bdim");

        graph.Steps.Select(s => s.Path?.Word).Should().Equal("LR", "", "R", null);
        graph.Steps.Select(s => s.Op).Should().Equal(null, null, "R", null);
    }

    [Fact]
    public void Multi_step_paths_say_which_triads_they_pass_through()
    {
        // vi–IV–I–V: Am → F is L, F → C and C → G are both two steps.
        var graph = Build("Am", "F", "C", "G");

        graph.Steps.Select(s => PlrGraphBuilder.ViaText(s.Path!)).Should().Equal(null, "via Am", "via Em");
    }

    [Fact]
    public void A_compound_step_is_named()
    {
        var step = Build("C", "C#m").Steps.Single();

        step.Path!.Word.Should().HaveLength(3);
        step.Path.Compound.Should().Be("S");
        step.Op.Should().BeNull();
    }

    private static Slices.PlrGraphModel BuildWith(string? keyText, string? songKey, bool infer, params string[] chords) =>
        PlrGraphBuilder.Build(new ProgressionModel("test", "Test", [.. chords], Tempo: null), Parser, Grammar, keyText: keyText, songKey: songKey, infer: infer);

    [Fact]
    public void A_power_chord_gets_neighbors_through_its_inferred_triad()
    {
        var graph = Build("D5/A", "Bm", "G", "A");

        graph.Chords[0].InferredTriad.Should().Be("D");
        graph.Chords[0].Note.Should().BeNull();
        graph.Chords[0].Detail.Should().Contain("F# sounds in Bm");
        graph.Neighbors.Where(n => n.ChordIndex == 0).Select(n => (n.Op, n.Symbol))
            .Should().Equal(("L", "F#m"), ("R", "Bm"), ("P", "Dm"));
        graph.Steps[0].Op.Should().Be("R");
    }

    [Fact]
    public void The_inference_panel_shows_analysis_candidates_and_kept_metadata()
    {
        var inference = Build("D5/A", "Bm", "G", "A").Inference;

        inference.Enabled.Should().BeTrue();
        inference.KeyContext.Should().Contain("inferred from the chords");
        var row = inference.Rows.Should().ContainSingle().Subject;
        row.Symbol.Should().Be("D5/A");
        row.Triad.Should().Be("D");
        row.Analysis.Should().Contain("power chord (5)").And.Contain("bass A");
        row.Candidates.Select(c => (c.Triad, c.Chosen)).Should().Equal(("D", true), ("Dm", false));
        row.Retained.Should().Be("power-chord voicing (5), bass A");
    }

    [Fact]
    public void The_song_key_is_the_default_context_and_a_picked_key_overrides_it()
    {
        BuildWith(null, "C major", true, "D5").Chords[0].InferredTriad.Should().Be("Dm");
        BuildWith(null, "C major", true, "D5").Inference.KeyContext.Should().Be("C (song key)");

        var picked = BuildWith("G", "C major", true, "D5");
        picked.Chords[0].InferredTriad.Should().Be("D");
        picked.Inference.KeyOverride.Should().Be("G");
        picked.Inference.KeyContext.Should().Be("G (picked)");
    }

    [Fact]
    public void An_unrecognized_key_is_flagged_and_ignored()
    {
        var graph = BuildWith("H#", "C", true, "D5");

        graph.Inference.KeyInvalid.Should().BeTrue();
        graph.Chords[0].InferredTriad.Should().Be("Dm");
    }

    [Fact]
    public void A_power_chord_without_context_is_undecided()
    {
        var graph = Build("D5");

        graph.Chords[0].InferredTriad.Should().BeNull();
        graph.Chords[0].Note.Should().Be("major or minor? not enough context");
        graph.Neighbors.Should().BeEmpty();
        graph.Inference.Rows.Single().Triad.Should().BeNull();
    }

    [Fact]
    public void With_inference_off_power_chords_have_no_neighbors_as_before()
    {
        var graph = BuildWith(null, null, false, "D5/A", "Bm", "G");

        graph.Chords[0].Note.Should().Be("not major/minor");
        graph.Chords[0].InferredTriad.Should().BeNull();
        graph.Neighbors.Should().NotContain(n => n.ChordIndex == 0);
        graph.Inference.Enabled.Should().BeFalse();
        graph.Inference.Rows.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("on", true)]
    [InlineData("off", false)]
    [InlineData("false", false)]
    [InlineData("0", false)]
    public void The_infer_query_value_turns_inference_off_only_when_asked(string? value, bool expected)
    {
        PlrGraphBuilder.InferEnabled(value).Should().Be(expected);
    }

    [Fact]
    public void An_inferred_label_widens_the_chord_node()
    {
        var graph = Build("D5/A", "Bm", "G");

        graph.Chords[0].Width.Should().Be(PlrGraphBuilder.NodeWidth("D5/A → D"));
    }

    [Fact]
    public void Long_path_labels_widen_the_gutter_left_of_the_chords()
    {
        var single = Build("C", "Am");
        var compound = Build("C", "C#m");

        compound.Chords[0].X.Should().BeGreaterThan(single.Chords[0].X);
        compound.Steps[0].X.Should().Be(compound.Chords[0].X);
    }
}

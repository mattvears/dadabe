using Dadabe.Core.Chord;
using Dadabe.Editor.Services;
using FluentAssertions;

namespace Dadabe.Editor.Tests;

public class PlrGraphBuilderTests
{
    private static readonly ChordParser Parser = new(ChordGrammarLoader.Load(workingDirectory: null));

    private static Slices.PlrGraphModel Build(params string[] chords) =>
        PlrGraphBuilder.Build(new ProgressionModel("test", "Test", [.. chords], Tempo: null), Parser);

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

    [Fact]
    public void Long_path_labels_widen_the_gutter_left_of_the_chords()
    {
        var single = Build("C", "Am");
        var compound = Build("C", "C#m");

        compound.Chords[0].X.Should().BeGreaterThan(single.Chords[0].X);
        compound.Steps[0].X.Should().Be(compound.Chords[0].X);
    }
}

using Dadabe.Core.Chord;
using Dadabe.Editor.Services;
using FluentAssertions;

namespace Dadabe.Editor.Tests;

public class TonnetzBuilderTests
{
    private static readonly ChordParser Parser = new(ChordGrammarLoader.Load(workingDirectory: null));

    private static Slices.TonnetzModel Build(params string[] chords) =>
        TonnetzBuilder.Build(new ProgressionModel("test", "Test", [.. chords], Tempo: null), Parser);

    private static readonly string[] CMajor = ["C", "E", "G"];
    private static readonly string[] AMinor = ["A", "C", "E"];

    private static double Length(Slices.TonnetzSegment s) => Math.Sqrt(Math.Pow(s.X2 - s.X1, 2) + Math.Pow(s.Y2 - s.Y1, 2));

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 7)]
    [InlineData(0, 1, 4)]
    [InlineData(1, -1, 3)]
    [InlineData(-1, 0, 5)]
    public void Lattice_points_step_by_fifths_and_major_thirds(int a, int b, int pc)
    {
        TonnetzBuilder.PitchClassAt((a, b)).Should().Be(pc);
    }

    [Theory]
    [InlineData(false, new[] { 0, 7, 4 })]
    [InlineData(true, new[] { 0, 7, 3 })]
    public void Triangle_corners_spell_the_triad(bool isMinor, int[] pcs)
    {
        TonnetzBuilder.Corners((0, 0), isMinor).Select(TonnetzBuilder.PitchClassAt).Should().Equal(pcs);
    }

    [Fact]
    public void Single_P_L_R_steps_land_on_the_neighboring_triangle()
    {
        // C -R-> Am -L-> F -P-> Fm: each is an edge flip, so centroids sit one inradius pair apart.
        var graph = Build("C", "Am", "F", "Fm");

        graph.Segments.Should().HaveCount(3);
        graph.Segments.Should().AllSatisfy(s => Length(s).Should().BeApproximately(TonnetzBuilder.Edge / Math.Sqrt(3), 0.01));
        graph.Segments.Select(s => s.Word).Should().Equal("R", "L", "P");
    }

    [Fact]
    public void Major_triads_point_up_and_minor_triads_point_down()
    {
        var graph = Build("C", "Am");

        graph.Triangles.Select(t => (t.Triad, t.IsMinor)).Should().Equal(("C", false), ("Am", true));
        foreach (var t in graph.Triangles)
        {
            // SvgPoints are rounded to 0.1px, so match each corner to the lattice point within a pixel.
            var corners = t.SvgPoints.Split(' ')
                .Select(c => c.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray())
                .Select(c => graph.Points.Single(p => Math.Abs(p.X - c[0]) < 1 && Math.Abs(p.Y - c[1]) < 1).Name)
                .ToHashSet();
            corners.Should().BeEquivalentTo(t.IsMinor ? AMinor : CMajor);
        }
    }

    [Fact]
    public void A_revisited_triad_is_one_triangle_listing_each_visit()
    {
        var graph = Build("C", "Am", "Cmaj7");

        graph.Triangles.Should().HaveCount(2);
        graph.Triangles.Single(t => t.Triad == "C").Steps.Should().Equal(0, 2);
    }

    [Fact]
    public void Chords_off_the_lattice_are_noted_and_the_path_bridges_them_as_a_gap()
    {
        var graph = Build("C", "Bdim", "Am");

        graph.Chords.Select(c => c.Note).Should().Equal(null, "not major/minor", null);
        graph.Segments.Single().Should().Match<Slices.TonnetzSegment>(s => s.From == 0 && s.To == 2 && s.SkipsChords);
    }

    [Fact]
    public void Same_triad_steps_draw_no_segment()
    {
        Build("C", "Cmaj7").Segments.Should().BeEmpty();
    }

    [Fact]
    public void Nothing_to_place_yields_an_empty_canvas()
    {
        var graph = Build("Bdim", "Xyz");

        graph.Triangles.Should().BeEmpty();
        graph.Width.Should().Be(0);
        graph.Chords.Select(c => c.Note).Should().Equal("not major/minor", "can't parse");
    }

    [Fact]
    public void Everything_drawn_fits_the_canvas()
    {
        var graph = Build("C", "Abm", "E", "C#m", "F", "Bbm", "D");

        graph.Points.Should().OnlyContain(p => p.X > 0 && p.Y > 0 && p.X < graph.Width && p.Y < graph.Height);
        graph.Triangles.Should().OnlyContain(t => t.Cx > 0 && t.Cy > 0 && t.Cx < graph.Width && t.Cy < graph.Height);
    }
}

using Dadabe.Core.Chord;
using Dadabe.Core.Transform;
using FluentAssertions;

namespace Dadabe.Core.Tests.Transform;

public class NeoRiemannianTests
{
    private static readonly ChordGrammar Grammar = ChordGrammarLoader.Load(workingDirectory: null);
    private static readonly ChordParser Parser = new(Grammar);

    [Theory]
    [InlineData("C", "P", "Cm")]
    [InlineData("C", "L", "Em")]
    [InlineData("C", "R", "Am")]
    [InlineData("Am", "R", "C")]
    [InlineData("F#", "R", "D#m")]
    public void Triads_follow_PlrTransform(string chord, string op, string expected)
    {
        NeoRiemannian.Apply(Parser.Parse(chord), op).Should().Be(expected);
    }

    [Theory]
    [InlineData("Cmaj7", "L", "Em")]
    [InlineData("G7", "R", "Em")]
    [InlineData("Am7", "P", "A")]
    public void Extended_chords_act_through_their_triad_core(string chord, string op, string expected)
    {
        NeoRiemannian.Apply(Parser.Parse(chord), op).Should().Be(expected);
    }

    [Theory]
    [InlineData("Bdim")]
    [InlineData("Caug")]
    [InlineData("Dsus4")]
    [InlineData("E5")]
    [InlineData("Bm7b5")]
    public void Chords_without_a_major_or_minor_core_have_no_neighbors(string chord)
    {
        NeoRiemannian.Apply(Parser.Parse(chord), "P").Should().BeNull();
    }

    [Theory]
    [InlineData("C", "Am", "R")]
    [InlineData("C", "Em7", "L")]
    [InlineData("Ab", "G#m", "P")]
    [InlineData("C", "G", null)]
    [InlineData("C", "Bdim", null)]
    public void OpBetween_names_a_single_step(string from, string to, string? expected)
    {
        NeoRiemannian.OpBetween(Parser.Parse(from), Parser.Parse(to), Parser).Should().Be(expected);
    }

    [Theory]
    [InlineData("C", "Am", "R")]
    [InlineData("C", "G", "LR")]
    [InlineData("Cmaj7", "Em7", "L")]
    [InlineData("C", "Cmaj7", "")]
    [InlineData("Ab", "G#", "")]
    public void PathBetween_finds_the_shortest_word(string from, string to, string expected)
    {
        NeoRiemannian.PathBetween(Parser.Parse(from), Parser.Parse(to))!.Word.Should().Be(expected);
    }

    [Theory]
    [InlineData("C", "C#m", "S", "slide")]
    [InlineData("C", "Fm", "N", "nebenverwandt")]
    [InlineData("C", "Abm", "H", "hexatonic pole")]
    [InlineData("Am", "Ab", "S", "slide")]
    public void PathBetween_names_compound_moves(string from, string to, string compound, string description)
    {
        var path = NeoRiemannian.PathBetween(Parser.Parse(from), Parser.Parse(to))!;

        path.Word.Should().HaveLength(3);
        path.Compound.Should().Be(compound);
        path.CompoundDescription.Should().Be(description);
    }

    [Theory]
    [InlineData("C", "G", "Em")]
    [InlineData("C", "F", "Am")]
    [InlineData("C", "Ab", "Cm")]
    [InlineData("Ab", "Eb", "Cm")]
    [InlineData("Cmaj7", "G7", "Em")]
    [InlineData("Db", "Bbm", "")]
    [InlineData("C", "Cmaj7", "")]
    public void PathBetween_lists_the_triads_it_passes_through(string from, string to, string via)
    {
        NeoRiemannian.PathBetween(Parser.Parse(from), Parser.Parse(to))!.Via
            .Should().Equal(via.Length == 0 ? [] : via.Split(','));
    }

    [Fact]
    public void Intermediate_triads_avoid_awkward_spellings()
    {
        // From C#m, the route to Ab passes through the triad on F; spelled
        // letter-by-letter from C# that would be E#m.
        var path = NeoRiemannian.PathBetween(Parser.Parse("C#m"), Parser.Parse("Ab"))!;

        path.Via.Should().NotContain(v => v.StartsWith("E#") || v.StartsWith("B#") || v.StartsWith("Fb") || v.StartsWith("Cb"));
        path.Via.Should().Contain("Fm");
    }

    [Fact]
    public void A_three_step_route_names_both_triads_in_order()
    {
        var path = NeoRiemannian.PathBetween(Parser.Parse("C"), Parser.Parse("C#m"))!;

        path.Via.Should().HaveCount(2);
        var first = NeoRiemannian.Step(NeoRiemannian.TriadKey(Parser.Parse("C"))!.Value, path.Word[..1]);
        var second = NeoRiemannian.Step(first, path.Word[1..2]);
        NeoRiemannian.TriadKey(Parser.Parse(path.Via[0])).Should().Be(first);
        NeoRiemannian.TriadKey(Parser.Parse(path.Via[1])).Should().Be(second);
    }

    [Fact]
    public void PathBetween_leaves_ordinary_steps_unnamed()
    {
        NeoRiemannian.PathBetween(Parser.Parse("C"), Parser.Parse("G"))!.Compound.Should().BeNull();
    }

    [Theory]
    [InlineData("C", "Bdim")]
    [InlineData("E5", "C")]
    public void PathBetween_is_null_without_a_major_or_minor_core(string from, string to)
    {
        NeoRiemannian.PathBetween(Parser.Parse(from), Parser.Parse(to)).Should().BeNull();
    }

    [Fact]
    public void Every_pair_of_triads_is_joined_by_a_word_that_reaches_it_and_agrees_with_OpBetween()
    {
        var triads = Enumerable.Range(0, 12)
            .SelectMany(pc => new[] { Note.Spell(pc, Letter.C).ToString(), Note.Spell(pc, Letter.C) + "m" })
            .Select(Parser.Parse)
            .ToList();

        foreach (var from in triads)
        {
            foreach (var to in triads)
            {
                var path = NeoRiemannian.PathBetween(from, to)!;
                var reached = path.Word.Aggregate(NeoRiemannian.TriadKey(from)!.Value, (t, op) => NeoRiemannian.Step(t, op.ToString()));

                reached.Should().Be(NeoRiemannian.TriadKey(to)!.Value, $"{path.Word} should take {from.ToSymbol()} to {to.ToSymbol()}");
                path.Word.Length.Should().BeLessThanOrEqualTo(5);
                (path.IsSingleOp ? path.Word : null).Should().Be(NeoRiemannian.OpBetween(from, to, Parser));
            }
        }
    }
}

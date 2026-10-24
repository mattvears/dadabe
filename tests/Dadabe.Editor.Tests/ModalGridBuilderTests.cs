using Dadabe.Core.Chord;
using Dadabe.Editor.Services;
using FluentAssertions;

namespace Dadabe.Editor.Tests;

public class ModalGridBuilderTests
{
    private static readonly ChordGrammar Grammar = ChordGrammarLoader.Load(workingDirectory: null);
    private static readonly ChordParser Parser = new(Grammar);

    private static Slices.ModalGridPageModel Build(string? key, params string[] chords) =>
        ModalGridBuilder.Build(new ProgressionModel("test", "Test", [.. chords], Tempo: null), Parser, Grammar, key);

    [Fact]
    public void Columns_carry_roman_numerals_lowercase_for_minor_and_a_dash_out_of_key()
    {
        var page = Build("C", "C", "Am", "G7", "Bb");

        page.Columns.Select(c => c.Numeral).Should().Equal("I", "vi", "V", "—");
        page.Columns[3].Note.Should().Be("out of key");
        page.KeyOverride.Should().Be("C");
    }

    [Fact]
    public void An_unparseable_chord_keeps_its_column_but_stays_out_of_the_grid()
    {
        var page = Build("C", "C", "Xyz", "G");

        page.Columns.Select(c => c.GridIndex).Should().Equal(0, null, 1);
        page.Columns[1].Note.Should().Be("can't parse");
        page.Grid!.Rows.Should().OnlyContain(r => r.Cells.Count == 2);
    }

    [Fact]
    public void Unrecognized_key_text_falls_back_to_the_inferred_key()
    {
        var page = Build("H", "C", "F", "G");

        page.KeyInvalid.Should().BeTrue();
        page.KeyOverride.Should().BeNull();
        page.Grid.Should().NotBeNull();
    }

    [Fact]
    public void Key_choices_are_twelve_majors_then_twelve_minors()
    {
        ModalGridBuilder.KeyChoices.Should().HaveCount(24);
        ModalGridBuilder.KeyChoices.Take(12).Should().OnlyContain(k => !k.EndsWith('m'));
        ModalGridBuilder.KeyChoices.Skip(12).Should().OnlyContain(k => k.EndsWith('m'));
    }
}

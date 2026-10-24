using Dadabe.Core.Chord;
using Dadabe.Core.Transform;
using Dadabe.Editor.Slices;

namespace Dadabe.Editor.Services;

/// <summary>
/// Shapes a progression's modal-interchange grid (D47 <c>parallel-mode</c>
/// across all seven modes) for <c>ModalGridPage.cshtml</c>. Chords that don't
/// parse keep their column but stay out of the grid, so one bad symbol
/// doesn't hide the rest; the music itself is <see cref="ModalInterchange"/>'s.
/// </summary>
public static class ModalGridBuilder
{
    private static readonly string[] Numerals = ["I", "II", "III", "IV", "V", "VI", "VII"];

    public static ModalGridPageModel Build(ProgressionModel progression, ChordParser parser, ChordGrammar grammar, string? keyText, ProgressionViewTarget? target = null)
    {
        ArgumentNullException.ThrowIfNull(progression);
        ArgumentNullException.ThrowIfNull(parser);

        (int RootPc, bool IsMinor)? keyOverride = null;
        var keyInvalid = false;
        if (!string.IsNullOrWhiteSpace(keyText))
        {
            if (ModalInterchange.TryParseKey(keyText, out var parsedKey)) { keyOverride = parsedKey; }
            else { keyInvalid = true; }
        }

        var parsed = progression.Chords
            .Select(c => parser.TryParse(c, out var chord, out _) ? chord : null)
            .ToList();
        var inGrid = parsed.OfType<ChordSymbol>().ToList();
        var grid = inGrid.Count == 0 ? null : ModalInterchange.Build(inGrid, grammar, keyOverride);

        var columns = new List<ModalColumnModel>(parsed.Count);
        var gridIndex = 0;
        foreach (var (symbol, chord) in progression.Chords.Zip(parsed))
        {
            if (chord is null)
            {
                columns.Add(new ModalColumnModel(symbol, GridIndex: null, Numeral: "?", Note: "can't parse"));
                continue;
            }
            var degree = grid?.Degrees[gridIndex];
            var numeral = degree is { } d
                ? (NeoRiemannian.TriadKey(chord) is { IsMinor: true } ? Numerals[d].ToLowerInvariant() : Numerals[d])
                : "—";
            columns.Add(new ModalColumnModel(symbol, gridIndex++, numeral, degree is null && grid is not null ? "out of key" : null));
        }

        return new ModalGridPageModel(
            progression.Name, target ?? ProgressionViewTarget.ForProgression(progression.Slug), columns, grid,
            KeyOverride: keyOverride is null ? null : grid?.KeyName,
            KeyInvalid: keyInvalid);
    }

    /// <summary>The 24 keys offered in the page's key picker, majors then minors, in the transforms' key-text form.</summary>
    public static IReadOnlyList<string> KeyChoices { get; } =
    [
        .. Enumerable.Range(0, 12).Select(pc => KeyName(pc, isMinor: false)),
        .. Enumerable.Range(0, 12).Select(pc => KeyName(pc, isMinor: true)),
    ];

    private static string KeyName(int pc, bool isMinor) =>
        new ModalGrid((pc, isMinor), [], []).KeyName;
}

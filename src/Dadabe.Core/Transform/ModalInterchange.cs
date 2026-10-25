using System.Collections.Immutable;
using Dadabe.Core.Chord;

namespace Dadabe.Core.Transform;

/// <summary>
/// A progression's modal-interchange grid (D47 <c>parallel-mode</c>, all seven
/// modes at once): what each chord becomes when rebuilt on its scale degree in
/// each mode of the key's tonic, and, the other way round, which of those
/// modes already contain each chord as written. The cells are exactly
/// <see cref="ParallelModeTransform"/>'s output, in loose mode, under one key
/// for the whole progression, so the grid agrees with the transform panel.
/// </summary>
public static class ModalInterchange
{
    /// <summary>The seven modes in scale-degree order, as <see cref="DiatonicModes"/> names them.</summary>
    public static readonly ImmutableArray<string> Modes =
        ["ionian", "dorian", "phrygian", "lydian", "mixolydian", "aeolian", "locrian"];

    /// <summary>
    /// Builds the grid under <paramref name="keyOverride"/>, else the key
    /// <see cref="KeyInference"/> infers from the chords; null when neither
    /// gives a key.
    /// </summary>
    public static ModalGrid? Build(
        IReadOnlyList<ChordSymbol> chords,
        ChordGrammar grammar,
        (int RootPc, bool IsMinor)? keyOverride = null)
    {
        ArgumentNullException.ThrowIfNull(chords);
        ArgumentNullException.ThrowIfNull(grammar);

        var expander = new ChordExpander(grammar);
        var pitchClasses = chords
            .Select(c => expander.Expand(c).PitchClasses.Select(pc => pc.Value).ToHashSet())
            .ToList();
        var key = keyOverride ?? KeyInference.InferKey(chords.Select(c => expander.Expand(c)).ToArray());
        if (key is not { } k) { return null; }

        var transform = new ParallelModeTransform(grammar);
        var keyText = KeyAwareTransform.FormatKey(k.RootPc, k.IsMinor);
        var homeMode = k.IsMinor ? "aeolian" : "ionian";
        var rows = new List<ModalRow>(Modes.Length);

        foreach (var mode in Modes)
        {
            var result = transform.Apply(chords, new Dictionary<string, object>
            {
                ["mode"] = mode,
                ["key"] = keyText,
                ["strictness"] = "loose",
            });

            var modePcs = DiatonicModes.ByName[mode].Select(i => (k.RootPc + i) % 12).ToHashSet();
            var cells = new List<ModalCell>(chords.Count);
            for (var i = 0; i < chords.Count; i++)
            {
                // A skipped or out-of-key chord comes back unchanged; its note says why.
                var reason = result.Notes.FirstOrDefault(n => n.Index == i && n.Kind is "skipped" or "out-of-key");
                cells.Add(new ModalCell(
                    result.Chords[i],
                    Changed: result.Chords[i] != chords[i].ToSymbol(),
                    Contains: pitchClasses[i].IsSubsetOf(modePcs),
                    Unchanged: reason?.Message));
            }

            rows.Add(new ModalRow(mode, mode == homeMode, cells));
        }

        var scale = k.IsMinor ? KeyInference.MinorIntervals : KeyInference.MajorIntervals;
        var degrees = chords.Select(c => ScaleTriads.DegreeOf(c.Root.PitchClass.Value, k.RootPc, scale)).ToList();
        return new ModalGrid(k, degrees, rows);
    }

    /// <summary>Parses key text as the transforms' <c>key</c> param reads it: a note, plus <c>m</c> for minor (<c>C</c>, <c>F#m</c>).</summary>
    public static bool TryParseKey(string? text, out (int RootPc, bool IsMinor) key)
    {
        key = default;
        var trimmed = text?.Trim() ?? string.Empty;
        var isMinor = trimmed.Length > 1 && trimmed.EndsWith('m');
        if (!Note.TryParse(isMinor ? trimmed[..^1] : trimmed, out var note)) { return false; }
        key = (note.PitchClass.Value, isMinor);
        return true;
    }

    /// <summary>
    /// <see cref="TryParseKey"/>, also reading key names as people write them
    /// in a song's <c>key</c> field: <c>F minor</c>, <c>Bb major</c>, <c>D min</c>.
    /// </summary>
    public static bool TryParseKeyName(string? text, out (int RootPc, bool IsMinor) key)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        foreach (var (word, suffix) in new[] { ("minor", "m"), ("min", "m"), ("major", ""), ("maj", "") })
        {
            if (trimmed.Length > word.Length && trimmed.EndsWith(word, StringComparison.OrdinalIgnoreCase))
            {
                return TryParseKey(trimmed[..^word.Length].TrimEnd() + suffix, out key);
            }
        }
        return TryParseKey(trimmed, out key);
    }
}

/// <summary>One mode's row of the grid. <see cref="IsHome"/> marks the key's own mode (ionian for major, aeolian for minor).</summary>
public sealed record ModalRow(string Mode, bool IsHome, IReadOnlyList<ModalCell> Cells)
{
    /// <summary>How many of the progression's chords this mode contains as written.</summary>
    public int ContainsCount => Cells.Count(c => c.Contains);
}

/// <summary>
/// One chord in one mode. <see cref="Symbol"/> is what <c>parallel-mode</c>
/// turns it into; <see cref="Changed"/> is whether that differs from the
/// original. <see cref="Contains"/> is whether the mode (on the key's tonic)
/// has every note of the original chord — i.e. the chord could have been
/// borrowed from it. <see cref="Unchanged"/> explains a chord the transform
/// left alone (out of key, or no plain triad on that degree).
/// </summary>
public sealed record ModalCell(string Symbol, bool Changed, bool Contains, string? Unchanged);

/// <summary>
/// A progression's modal-interchange grid under one <see cref="Key"/>; rows
/// follow <see cref="ModalInterchange.Modes"/>. <see cref="Degrees"/> is each
/// chord's 0-based scale degree in the key, or null when its root is out of key.
/// </summary>
public sealed record ModalGrid((int RootPc, bool IsMinor) Key, IReadOnlyList<int?> Degrees, IReadOnlyList<ModalRow> Rows)
{
    public string KeyName => KeyAwareTransform.FormatKey(Key.RootPc, Key.IsMinor);
}

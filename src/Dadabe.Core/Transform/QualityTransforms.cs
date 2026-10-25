using System.Collections.Immutable;
using Dadabe.Core.Chord;

namespace Dadabe.Core.Transform;

/// <summary>Chord-shape guards shared by the quality-family transforms (D53).</summary>
internal static class ChordShapeGuards
{
    /// <summary>True if the form has no third (power chord, sus2, sus4).</summary>
    public static bool IsThirdless(GrammarForm form) =>
        !form.Required.Contains("3", StringComparer.Ordinal) && !form.Required.Contains("b3", StringComparer.Ordinal);

    /// <summary>True if the form is a plain major or minor triad with no extensions/alterations.</summary>
    public static bool IsBareTriad(ChordSymbol chord) =>
        chord.Extensions.IsEmpty && chord.Alterations.IsEmpty
        && chord.Quality is "maj" or "" or "m";

    /// <summary>True if the form requires both 3 and b7 (dominant quality).</summary>
    public static bool IsDominant(GrammarForm form) =>
        form.Required.Contains("3", StringComparer.Ordinal) && form.Required.Contains("b7", StringComparer.Ordinal);
}

/// <summary>
/// <c>quality-map</c> (D47): blanket quality replacement, roots unchanged.
/// Skips thirdless chords (D53). Not invertible — the original quality is lost.
/// </summary>
public sealed class QualityMapTransform : ITransformation
{
    private readonly ChordGrammar _grammar;
    private readonly Dictionary<string, GrammarForm> _formsByDisplayName;

    public QualityMapTransform(ChordGrammar grammar)
    {
        _grammar = grammar;
        _formsByDisplayName = grammar.Forms.ToDictionary(f => f.DisplayName, StringComparer.Ordinal);
    }

    public string Id => "quality-map";
    public string DisplayName => "Map Quality";
    public bool IsInvertible => false;

    public TransformResult Apply(IReadOnlyList<ChordSymbol> chords, IReadOnlyDictionary<string, object> parameters)
    {
        var to = TransformParams.GetString(parameters, "to")
            ?? throw new ArgumentException("quality-map requires a 'to' quality.");
        if (!_formsByDisplayName.ContainsKey(to))
        {
            throw new ArgumentException($"'{to}' is not a quality in the grammar.");
        }

        var notes = new List<TransformNote>();
        var results = new List<ChordSymbol>(chords.Count);

        for (var i = 0; i < chords.Count; i++)
        {
            var chord = chords[i];
            var form = _formsByDisplayName[chord.Quality];
            if (ChordShapeGuards.IsThirdless(form))
            {
                notes.Add(new TransformNote(i, "skipped", $"'{chord.ToSymbol()}' has no third — quality-map is a no-op on thirdless chords."));
                results.Add(chord);
                continue;
            }
            results.Add(chord with { Quality = to, Extensions = ImmutableArray<string>.Empty, Alterations = ImmutableArray<string>.Empty });
        }

        return new TransformResult(results.Select(c => c.ToSymbol()).ToArray(), notes, Invertible: false);
    }
}

/// <summary>
/// <c>reduce</c> (D52): mechanical simplification toward the triad or
/// seventh core. Not invertible — extensions are discarded.
/// </summary>
public sealed class ReduceTransform : ITransformation
{
    public string Id => "reduce";
    public string DisplayName => "Reduce";
    public bool IsInvertible => false;

    public TransformResult Apply(IReadOnlyList<ChordSymbol> chords, IReadOnlyDictionary<string, object> parameters)
    {
        var level = TransformParams.GetString(parameters, "level") ?? "triad";
        if (level is not ("triad" or "seventh"))
        {
            throw new ArgumentException("reduce requires level 'triad' or 'seventh'.");
        }

        var notes = new List<TransformNote>();
        var results = new List<ChordSymbol>(chords.Count);
        for (var i = 0; i < chords.Count; i++)
        {
            var chord = chords[i];
            if (!ChordApproximation.CoreByQuality.TryGetValue(chord.Quality, out var core))
            {
                notes.Add(new TransformNote(i, "skipped", $"'{chord.ToSymbol()}' has no known reduction core."));
                results.Add(chord);
                continue;
            }
            var target = level == "triad" ? core.Triad : core.Seventh;
            results.Add(chord with { Quality = target, Extensions = ImmutableArray<string>.Empty, Alterations = ImmutableArray<string>.Empty });
        }

        return new TransformResult(results.Select(c => c.ToSymbol()).ToArray(), notes, Invertible: false);
    }
}

/// <summary>
/// <c>tritone-sub</c> (D48): dominant chords only — root moves +A4, quality
/// kept. Slash-chord bass is dropped and reported, since it was chosen for
/// the chord being replaced. Invertible (apply again to return, since +A4
/// twice is a full tritone = octave).
/// </summary>
public sealed class TritoneSubTransform : ITransformation
{
    private readonly Dictionary<string, GrammarForm> _formsByDisplayName;

    public TritoneSubTransform(ChordGrammar grammar)
    {
        _formsByDisplayName = grammar.Forms.ToDictionary(f => f.DisplayName, StringComparer.Ordinal);
    }

    public string Id => "tritone-sub";
    public string DisplayName => "Tritone Substitution";
    public bool IsInvertible => true;

    private static readonly Interval AugmentedFourth = new(6, "A4");

    public TransformResult Apply(IReadOnlyList<ChordSymbol> chords, IReadOnlyDictionary<string, object> parameters)
    {
        var positions = TransformParams.GetPositions(parameters, chords.Count);
        var notes = new List<TransformNote>();
        var results = new List<ChordSymbol>(chords.Count);

        for (var i = 0; i < chords.Count; i++)
        {
            var chord = chords[i];
            if (!positions.Contains(i))
            {
                results.Add(chord);
                continue;
            }

            var form = _formsByDisplayName[chord.Quality];
            if (!ChordShapeGuards.IsDominant(form))
            {
                notes.Add(new TransformNote(i, "skipped", $"'{chord.ToSymbol()}' is not a dominant chord — tritone-sub requires 3 and b7."));
                results.Add(chord);
                continue;
            }

            var newRoot = chord.Root.Transpose(AugmentedFourth, out var spellingNote);
            if (spellingNote is not null) { notes.Add(new TransformNote(i, "respelled", spellingNote)); }
            if (chord.Bass is not null)
            {
                notes.Add(new TransformNote(i, "bass-dropped", $"Bass on '{chord.ToSymbol()}' was chosen for the original chord and is dropped under tritone-sub."));
            }
            results.Add(chord with { Root = newRoot, Bass = null });
        }

        return new TransformResult(results.Select(c => c.ToSymbol()).ToArray(), notes, Invertible: true);
    }
}

/// <summary>
/// <c>plr</c> (D48): Neo-Riemannian P/L/R on major/minor triads. Each
/// operation is its own inverse. Any other chord is skipped and reported
/// (D53), unless triad inference (D62, on by default, <c>infer=false</c>
/// turns it off) can read a triad out of it: <c>Cmaj7</c> acts as <c>C</c>,
/// and <c>D5/A</c> acts as <c>D</c> or <c>Dm</c> when the key or neighboring
/// chords say which third it implies. The result is the moved triad; the
/// original's shape, extensions and bass are reported in the note, not carried
/// over. Strict mode (D54) never infers.
/// </summary>
public sealed class PlrTransform(ChordGrammar grammar) : ITransformation
{
    private readonly TriadInference _inference = new(grammar);

    public string Id => "plr";
    public string DisplayName => "Neo-Riemannian PLR";
    public bool IsInvertible => true;

    // Root motion applied when moving major -> minor; the reverse (minor -> major)
    // uses the complementary motion so each op is its own inverse (D48).
    private static readonly Dictionary<string, (Interval MajorToMinor, Interval MinorToMajor)> Motions = new(StringComparer.Ordinal)
    {
        ["L"] = (new Interval(4, "M3"), new Interval(8, "m6")),
        ["R"] = (new Interval(9, "M6"), new Interval(3, "m3")),
    };

    public TransformResult Apply(IReadOnlyList<ChordSymbol> chords, IReadOnlyDictionary<string, object> parameters)
    {
        var op = TransformParams.GetString(parameters, "op")
            ?? throw new ArgumentException("plr requires an 'op' of P, L, or R.");
        if (op is not ("P" or "L" or "R"))
        {
            throw new ArgumentException("plr 'op' must be P, L, or R.");
        }

        var notes = new List<TransformNote>();
        var results = new List<ChordSymbol>(chords.Count);
        var readings = ReadTriads(chords, parameters);

        for (var i = 0; i < chords.Count; i++)
        {
            var chord = chords[i];
            var source = chord;
            if (!ChordShapeGuards.IsBareTriad(chord))
            {
                if (readings?.Readings[i] is not { Triad: { } triad } reading)
                {
                    notes.Add(new TransformNote(i, "skipped", SkipReason(chord, readings?.Readings[i])));
                    results.Add(chord);
                    continue;
                }

                var kept = reading.Retained.IsEmpty ? string.Empty : $" Kept as metadata, not applied: {reading.Retained.Describe()}.";
                notes.Add(reading.Kind == TriadReadingKind.Inferred
                    ? new TransformNote(i, "inferred", $"'{chord.ToSymbol()}' has no third; read as {triad.ToSymbol()} because {reading.Rationale()}. {op} applied to {triad.ToSymbol()}.{kept}")
                    : new TransformNote(i, "approximated", $"'{chord.ToSymbol()}' read as its triad {triad.ToSymbol()}; {op} applied to {triad.ToSymbol()}.{kept}"));
                source = triad;
            }

            results.Add(Step(source, op, out var spellingNote));
            if (spellingNote is not null) { notes.Add(new TransformNote(i, "respelled", spellingNote)); }
        }

        return new TransformResult(results.Select(c => c.ToSymbol()).ToArray(), notes, Invertible: true);
    }

    /// <summary>
    /// Triad readings for the whole progression (it's the context), or null
    /// when inference is off, strict mode is on, or every chord is already a
    /// bare triad. A <c>key</c> param counts as a given key.
    /// </summary>
    private TriadInferenceResult? ReadTriads(IReadOnlyList<ChordSymbol> chords, IReadOnlyDictionary<string, object> parameters)
    {
        if (TransformParams.GetBool(parameters, "infer") is false) { return null; }
        if (TransformParams.GetString(parameters, "strictness") == "strict") { return null; }
        if (chords.All(ChordShapeGuards.IsBareTriad)) { return null; }

        (int RootPc, bool IsMinor)? key = ModalInterchange.TryParseKeyName(TransformParams.GetString(parameters, "key"), out var k) ? k : null;
        return _inference.Infer(chords, key);
    }

    private static string SkipReason(ChordSymbol chord, TriadReading? reading) => reading?.Kind switch
    {
        TriadReadingKind.Ambiguous =>
            $"'{chord.ToSymbol()}' has no third, and the key and neighboring chords don't say whether it implies {reading.Candidates[0].Triad.ToSymbol()} or {reading.Candidates[1].Triad.ToSymbol()} — plr needs a major or minor triad.",
        TriadReadingKind.None =>
            $"'{chord.ToSymbol()}' has no major or minor triad reading — plr requires a plain major or minor triad.",
        _ => $"'{chord.ToSymbol()}' is not a bare triad — plr requires a plain major or minor triad.",
    };

    /// <summary>
    /// One P, L or R on a bare major/minor triad, spelling the new root from
    /// the old one's letter. Shared with <see cref="NeoRiemannian"/> so the
    /// triads it names along a path are spelled the way this transform would.
    /// </summary>
    internal static ChordSymbol Step(ChordSymbol chord, string op, out string? spellingNote)
    {
        spellingNote = null;
        var isMajor = chord.Quality is "maj" or "";
        if (op == "P") { return chord with { Quality = isMajor ? "m" : "" }; }

        var (majorToMinor, minorToMajor) = Motions[op];
        var newRoot = chord.Root.Transpose(isMajor ? majorToMinor : minorToMajor, out spellingNote);
        return chord with { Root = newRoot, Quality = isMajor ? "m" : "" };
    }
}

using System.Collections.Immutable;
using Dadabe.Core.Chord;

namespace Dadabe.Core.Transform;

/// <summary>
/// Reads a major or minor triad out of a chord that doesn't state one (D62),
/// so PLR can act on it. A chord with a third already has its triad
/// (<c>Cmaj7</c> → <c>C</c>). One without a third (<c>D5/A</c>, <c>Dsus4</c>,
/// <c>D7sus4</c>) is read in four steps:
/// <list type="number">
/// <item>analyze it: root, quality, pitch content, bass;</item>
/// <item>propose the major and minor triad on its root;</item>
/// <item>score each by context: is its third in the key, in the neighboring
/// chords, in the melody, or in the chord's own bass;</item>
/// <item>take the best one if it beats the other by <see cref="MinMargin"/>.
/// Otherwise the reading stays <see cref="TriadReadingKind.Ambiguous"/>.</item>
/// </list>
/// The chord's power-chord shape, suspension, extensions and bass aren't
/// applied to the triad. They're kept on <see cref="TriadReading.Retained"/>.
/// </summary>
public sealed class TriadInference(ChordGrammar grammar)
{
    /// <summary>A key the caller names (a song key, a picked key) is stronger evidence than one inferred from the chords.</summary>
    public const double GivenKeyWeight = 2.0;
    public const double InferredKeyWeight = 1.0;
    public const double AdjacentChordWeight = 1.0;
    public const double NearChordWeight = 0.5;
    public const double MelodyWeight = 1.5;

    /// <summary>The third already sounds in the chord, e.g. the F♯ bass of <c>D5/F#</c>.</summary>
    public const double OwnPitchWeight = 3.0;

    /// <summary>How far the best candidate must out-score the other before it's taken.</summary>
    public const double MinMargin = 0.5;

    /// <summary>How many chords either side count as neighbors.</summary>
    private const int Window = 2;

    /// <summary>Candidate order; on a tied score the major reading sorts first.</summary>
    private static readonly bool[] MajorThenMinor = [false, true];

    private readonly ChordExpander _expander = new(grammar);

    /// <summary>
    /// Reads every chord in <paramref name="chords"/> (null entries are chords
    /// that didn't parse; they get a null reading and add no evidence).
    /// <paramref name="key"/> is a key the caller knows; without one the chords'
    /// best-fitting keys are used. <paramref name="melody"/> optionally gives the
    /// pitch classes sounding over each chord.
    /// </summary>
    public TriadInferenceResult Infer(
        IReadOnlyList<ChordSymbol?> chords,
        (int RootPc, bool IsMinor)? key = null,
        IReadOnlyList<IReadOnlyCollection<int>?>? melody = null)
    {
        ArgumentNullException.ThrowIfNull(chords);
        var specs = chords.Select(c => c is null ? null : _expander.Expand(c)).ToList();
        var keys = key is { } given
            ? new TriadKeyContext([given], IsGiven: true)
            : new TriadKeyContext(BestFitKeys(specs), IsGiven: false);

        var readings = new List<TriadReading?>(chords.Count);
        for (var i = 0; i < chords.Count; i++)
        {
            readings.Add(chords[i] is { } chord ? Read(chords, specs, i, chord, keys, melody) : null);
        }
        return new TriadInferenceResult(readings, keys);
    }

    private TriadReading Read(
        IReadOnlyList<ChordSymbol?> chords, List<ChordSpec?> specs, int index, ChordSymbol chord,
        TriadKeyContext keys, IReadOnlyList<IReadOnlyCollection<int>?>? melody)
    {
        // Step 1: what the chord is.
        var spec = specs[index]!;
        var stack = spec.NaturalToneOrder;
        var third = stack.FirstOrDefault(t => t.Function is "3" or "b3");
        var analysis = new ChordAnalysis(chord.Root, chord.Quality, [.. spec.Tones.Select(t => t.Note).Distinct()], chord.Bass, third?.Note);
        var retained = RetainedColor.Of(chord);
        var family = ChordApproximation.CoreByQuality.TryGetValue(chord.Quality, out var core) ? core.Triad : null;

        if (third is not null)
        {
            // A stated third: the triad is the chord's own core, if that core is major or minor.
            if (family is not ("" or "m")) { return new TriadReading(chord, TriadReadingKind.None, null, analysis, [], retained); }
            var triad = Triad(chord.Root, family == "m");
            var kind = ChordShapeGuards.IsBareTriad(chord) ? TriadReadingKind.Written : TriadReadingKind.Core;
            var stated = new TriadCandidate(triad, third.Note, [new TriadEvidence($"{third.Note} is written in the chord", 0)]);
            return new TriadReading(chord, kind, triad, analysis, [stated], retained);
        }

        // Thirdless: power chords, sus chords, and dominants/minors with a sus4 on top.
        if (family is not ("" or "m" or "5" or "sus2" or "sus4"))
        {
            return new TriadReading(chord, TriadReadingKind.None, null, analysis, [], retained);
        }

        // Step 2: the two triads the missing third could make. Step 3: score each.
        var ownPcs = spec.PitchClasses.Select(p => p.Value).ToHashSet();
        var candidates = MajorThenMinor
            .Select(isMinor =>
            {
                var triad = Triad(chord.Root, isMinor);
                var thirdNote = _expander.Expand(triad).Tones.First(t => t.Function is "3" or "b3").Note;
                return new TriadCandidate(triad, thirdNote, Evidence(chords, specs, index, thirdNote, ownPcs, keys, melody));
            })
            .OrderByDescending(c => c.Score)
            .ToList();

        // Step 4: take the winner only when the context clearly prefers it.
        var best = candidates[0];
        var decided = best.Score > 0 && best.Score - candidates[1].Score >= MinMargin;
        return new TriadReading(
            chord, decided ? TriadReadingKind.Inferred : TriadReadingKind.Ambiguous,
            decided ? best.Triad : null, analysis, candidates, retained);
    }

    private static List<TriadEvidence> Evidence(
        IReadOnlyList<ChordSymbol?> chords, List<ChordSpec?> specs, int index, Note third,
        HashSet<int> ownPcs, TriadKeyContext keys, IReadOnlyList<IReadOnlyCollection<int>?>? melody)
    {
        var pc = third.PitchClass.Value;
        var evidence = new List<TriadEvidence>();

        if (ownPcs.Contains(pc))
        {
            evidence.Add(new TriadEvidence($"{third} sounds in the chord itself", OwnPitchWeight));
        }

        if (keys.Keys.Count > 0)
        {
            var containing = keys.Keys.Where(k => KeyInference.DiatonicSet(k.RootPc, k.IsMinor).Contains(pc)).ToList();
            if (containing.Count > 0)
            {
                if (keys.IsGiven)
                {
                    evidence.Add(new TriadEvidence($"{third} is in the key of {keys.Names[0]}", GivenKeyWeight));
                }
                else
                {
                    var share = (double)containing.Count / keys.Keys.Count;
                    var which = containing.Count == keys.Keys.Count ? (keys.Keys.Count == 1 ? $"the best-fit key, {keys.Names[0]}" : "every best-fit key") : $"{containing.Count} of {keys.Keys.Count} best-fit keys";
                    evidence.Add(new TriadEvidence($"{third} is in {which}", InferredKeyWeight * share));
                }
            }
        }

        for (var offset = -Window; offset <= Window; offset++)
        {
            var j = index + offset;
            if (offset == 0 || j < 0 || j >= chords.Count || specs[j] is not { } neighbor) { continue; }
            if (!neighbor.PitchClasses.Any(p => p.Value == pc)) { continue; }
            var where = offset switch
            {
                -1 => "the previous chord",
                1 => "the next chord",
                < 0 => $"{-offset} chords earlier",
                _ => $"{offset} chords later",
            };
            evidence.Add(new TriadEvidence(
                $"{third} sounds in {chords[j]!.ToSymbol()} ({where})",
                Math.Abs(offset) == 1 ? AdjacentChordWeight : NearChordWeight));
        }

        if (melody is not null && index < melody.Count && melody[index] is { } notes && notes.Contains(pc))
        {
            evidence.Add(new TriadEvidence($"{third} is in the melody over the chord", MelodyWeight));
        }

        return evidence;
    }

    /// <summary>
    /// The major/minor keys whose scales leave out the fewest of the chords'
    /// tones, all of them when several tie. A tie stays a tie, unlike
    /// <see cref="KeyInference.InferKey"/>: when <c>D5 G5 A5</c> fits C major
    /// as well as G major, the key says nothing about F versus F♯.
    /// </summary>
    private static List<(int RootPc, bool IsMinor)> BestFitKeys(List<ChordSpec?> specs)
    {
        var chordPcs = specs.OfType<ChordSpec>().Select(s => s.PitchClasses.Select(p => p.Value).Distinct().ToList()).ToList();
        if (chordPcs.Count == 0) { return []; }

        var scored = Enumerable.Range(0, 12)
            .SelectMany(root => new[] { (root, false), (root, true) })
            .Select(k =>
            {
                var scale = KeyInference.DiatonicSet(k.Item1, k.Item2);
                return (Key: k, Outside: chordPcs.Sum(pcs => pcs.Count(p => !scale.Contains(p))));
            })
            .ToList();
        var fewest = scored.Min(s => s.Outside);
        return scored.Where(s => s.Outside == fewest).Select(s => s.Key).ToList();
    }

    private static ChordSymbol Triad(Note root, bool isMinor) =>
        new(root, isMinor ? "m" : "", ImmutableArray<string>.Empty, ImmutableArray<string>.Empty, Bass: null);
}

/// <summary>How a chord's triad was found (D62).</summary>
public enum TriadReadingKind
{
    /// <summary>The chord is a plain major or minor triad (a slash bass allowed).</summary>
    Written,

    /// <summary>The chord states its third; the triad is its core (<c>Cmaj7</c> → <c>C</c>).</summary>
    Core,

    /// <summary>The chord has no third; context picked one.</summary>
    Inferred,

    /// <summary>The chord has no third and context doesn't favor either one.</summary>
    Ambiguous,

    /// <summary>The chord has no major or minor reading (dim, aug).</summary>
    None,
}

/// <summary>Step 1 of a reading: the chord as written. <see cref="Third"/> is null when it has none.</summary>
public sealed record ChordAnalysis(Note Root, string Quality, ImmutableArray<Note> PitchContent, Note? Bass, Note? Third)
{
    /// <summary>The quality in words: "power chord (5)", "sus4", "major", "minor", or the symbol suffix.</summary>
    public string QualityName => Quality switch
    {
        "5" => "power chord (5)",
        "" or "maj" => "major",
        "m" => "minor",
        _ => Quality,
    };
}

/// <summary>
/// The parts of a chord a triad reading sets aside (D62): its non-triad
/// quality (<c>5</c>, <c>sus4</c>, <c>maj7</c>), extensions, alterations and
/// bass. PLR moves the triad; these stay with the original voicing.
/// </summary>
public sealed record RetainedColor(string? Shape, ImmutableArray<string> Extensions, ImmutableArray<string> Alterations, Note? Bass)
{
    public bool IsEmpty => Shape is null && Extensions.IsEmpty && Alterations.IsEmpty && Bass is null;

    public static RetainedColor Of(ChordSymbol chord)
    {
        ArgumentNullException.ThrowIfNull(chord);
        var shape = chord.Quality is "" or "maj" or "m" ? null : chord.Quality;
        return new RetainedColor(shape, chord.Extensions, chord.Alterations, chord.Bass);
    }

    /// <summary>E.g. "power-chord voicing (5), bass A" or "maj7, add9".</summary>
    public string Describe()
    {
        var parts = new List<string>();
        if (Shape is { } shape)
        {
            parts.Add(shape switch
            {
                "5" => "power-chord voicing (5)",
                "sus2" or "sus4" => $"suspension ({shape})",
                _ => shape,
            });
        }
        parts.AddRange(Alterations.Select(a => a == "sus4" ? "suspension (sus4)" : a));
        parts.AddRange(Extensions);
        if (Bass is { } bass) { parts.Add($"bass {bass}"); }
        return string.Join(", ", parts);
    }
}

/// <summary>One fact for or against a candidate. <see cref="Weight"/> adds to its score.</summary>
public sealed record TriadEvidence(string Description, double Weight);

/// <summary>Step 2–3 of a reading: one triad the chord could be, and the evidence behind it.</summary>
public sealed record TriadCandidate(ChordSymbol Triad, Note Third, IReadOnlyList<TriadEvidence> Evidence)
{
    public double Score => Evidence.Sum(e => e.Weight);
}

/// <summary>
/// One chord's triad reading (D62). <see cref="Triad"/> is the bare major or
/// minor triad PLR should act on, or null when the chord is
/// <see cref="TriadReadingKind.Ambiguous"/> or has no major/minor reading.
/// <see cref="Candidates"/> are sorted best first.
/// </summary>
public sealed record TriadReading(
    ChordSymbol Chord,
    TriadReadingKind Kind,
    ChordSymbol? Triad,
    ChordAnalysis Analysis,
    IReadOnlyList<TriadCandidate> Candidates,
    RetainedColor Retained)
{
    /// <summary>One line on why the triad was chosen: the winner's evidence and its score against the runner-up.</summary>
    public string Rationale()
    {
        if (Candidates.Count == 0) { return string.Empty; }
        var best = Candidates[0];
        var because = best.Evidence.Count == 0 ? "no evidence" : string.Join("; ", best.Evidence.Select(e => e.Description));
        return Candidates.Count < 2
            ? because
            : $"{because} (score {best.Score:0.##} vs {Candidates[1].Score:0.##} for {Candidates[1].Triad.ToSymbol()})";
    }
}

/// <summary>
/// The key context inference used: one key the caller gave, or every key
/// that fits the chords equally well (none when there were no chords).
/// </summary>
public sealed record TriadKeyContext(IReadOnlyList<(int RootPc, bool IsMinor)> Keys, bool IsGiven)
{
    public IReadOnlyList<string> Names => [.. Keys.Select(k => KeyAwareTransform.FormatKey(k.RootPc, k.IsMinor))];
}

/// <summary>Every chord's reading (null for a chord that didn't parse) and the key context behind them.</summary>
public sealed record TriadInferenceResult(IReadOnlyList<TriadReading?> Readings, TriadKeyContext Key);

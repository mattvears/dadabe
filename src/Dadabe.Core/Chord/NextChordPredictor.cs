namespace Dadabe.Core.Chord;

/// <summary>Next-chord candidate with its predicted probability.</summary>
/// <param name="Reason">
/// The single strongest reading behind the candidate, e.g. <c>V → I in G major</c>.
/// Null only for a candidate with no recorded derivation.
/// </param>
public sealed record NextChordCandidate(string Symbol, double Probability, string? Reason = null);

/// <summary>
/// Rules-based next-chord prediction (D24 / D33, key-hypothesis model D61).
/// <para>
/// The current chord is not assumed to be the tonic. Every major and minor
/// key in which it plays a recognised role (diatonic degree, borrowed chord,
/// or secondary dominant) is a hypothesis — <c>D</c> is I of D, V of G, IV of
/// A, III of B minor, and so on. Each hypothesis contributes the degree-to-degree
/// transitions of its key, each target is expanded into the quality variants a
/// player would realistically pick (triad, 7th, sus, add9, power chord, …),
/// and the contributions of all hypotheses are summed per chord symbol.
/// Context chords weight each key hypothesis by how well they fit it.
/// </para>
/// <para>
/// Entropy is a softmax temperature over the log of the summed mass:
/// 1.0 returns the model's own distribution, lower sharpens, higher flattens.
/// </para>
/// </summary>
public static class NextChordPredictor
{
    /// <summary>
    /// Predict the most likely next chords.
    /// </summary>
    /// <param name="spec">The current chord.</param>
    /// <param name="topN">Number of candidates to return. 0 returns an empty list.</param>
    /// <param name="entropy">
    /// Controls prediction diversity. Lower → sharper / more confident.
    /// Higher → flatter / more exploratory.
    /// </param>
    /// <param name="context">
    /// Optional preceding chord specs, oldest first. When non-empty, each key
    /// hypothesis is weighted by how well the context fits that key (D33).
    /// </param>
    public static IReadOnlyList<NextChordCandidate> Predict(
        ChordSpec spec,
        int topN,
        double entropy,
        IReadOnlyList<ChordSpec>? context = null)
    {
        if (topN <= 0) { return Array.Empty<NextChordCandidate>(); }

        var input = Shape.Of(spec);
        var inputRootPc = spec.Root.PitchClass.Value;
        var contextShapes = context is { Count: > 0 }
            ? context.Select(c => (RootPc: c.Root.PitchClass.Value, Shape: Shape.Of(c))).ToList()
            : null;
        var accidentalBias = Math.Sign(
            spec.Root.Accidental + (context?.Sum(c => c.Root.Accidental) ?? 0));

        // Keyed by (root pc, suffix) so enharmonic spellings from different
        // key hypotheses merge into one candidate.
        var acc = new Dictionary<(int Pc, string Suffix), Accumulator>();

        foreach (var mode in Modes)
        {
            for (var tonicPc = 0; tonicPc < 12; tonicPc++)
            {
                var keyWeight = mode.Prior * ContextFit(contextShapes, tonicPc, mode);
                if (keyWeight < 1e-6) { continue; }

                foreach (var from in mode.Degrees)
                {
                    if ((tonicPc + from.Offset) % 12 != inputRootPc) { continue; }
                    var roleFit = RoleFit(input, from);
                    if (roleFit <= 0) { continue; }

                    var tonic = SpellTonic(spec.Root, from, tonicPc, mode.IsMinor);
                    var hypothesis = keyWeight * from.Prior * roleFit;

                    foreach (var (toName, transitionWeight) in mode.Transitions[from.Name])
                    {
                        var to = mode.Degree(toName);
                        var targetPc = (tonicPc + to.Offset) % 12;
                        var root = SpellDegree(tonic, to, targetPc);

                        foreach (var variant in VariantsFor(to))
                        {
                            if (targetPc == inputRootPc && variant.Matches(input)) { continue; }

                            var w = hypothesis * transitionWeight * variant.Weight * ColourBias(input, variant);
                            if (w <= 0) { continue; }

                            var key = (targetPc, variant.Suffix);
                            if (!acc.TryGetValue(key, out var a)) { a = new Accumulator(); acc[key] = a; }
                            var reason = $"{from.Name} → {to.Name} in {tonic}{(mode.IsMinor ? " minor" : " major")}";
                            a.Add(w, root, variant.Suffix, reason);
                        }
                    }
                }
            }
        }

        if (acc.Count == 0) { return Array.Empty<NextChordCandidate>(); }

        var temperature = EntropyToTemperature(entropy);
        var entries = acc.Values.ToList();
        var logits = entries.Select(e => Math.Log(e.Mass) / temperature).ToArray();
        var max = logits.Max();
        var exps = logits.Select(l => Math.Exp(l - max)).ToArray();
        var sum = exps.Sum();

        return entries
            .Select((e, i) => (Entry: e, P: exps[i] / sum))
            .OrderByDescending(x => x.P)
            .ThenBy(x => x.Entry.Root + x.Entry.Suffix, StringComparer.Ordinal)
            .Take(topN)
            .Select(x => new NextChordCandidate(
                MatchAccidentals(x.Entry.Root, accidentalBias) + x.Entry.Suffix,
                Math.Round(x.P, 4),
                x.Entry.Reason))
            .ToList();
    }

    private static double EntropyToTemperature(double entropy)
        => Math.Clamp(entropy, 0.01, 10.0);

    // ---- key fit -------------------------------------------------------------

    /// <summary>
    /// Multiplier for a key hypothesis from the context chords: 1 with no
    /// context; otherwise exp(8·(fit − 1)), where fit is the recency-weighted
    /// fraction of context chords that sit in the key (diatonic = 1, borrowed
    /// or secondary = 0.5), plus a small bonus when the context opens or closes
    /// on the tonic.
    /// </summary>
    private static double ContextFit(List<(int RootPc, Shape Shape)>? context, int tonicPc, Mode mode)
    {
        if (context is null) { return 1.0; }

        double total = 0, fit = 0;
        for (var i = 0; i < context.Count; i++)
        {
            var weight = 1.0 + 0.2 * i; // later chords count more
            total += weight;
            var best = 0.0;
            foreach (var d in mode.Degrees)
            {
                if ((tonicPc + d.Offset) % 12 != context[i].RootPc) { continue; }
                if (RoleFit(context[i].Shape, d) < 0.5) { continue; }
                best = Math.Max(best, d.Diatonic ? 1.0 : 0.5);
            }
            fit += weight * best;
        }

        var coverage = fit / total;
        var tonic = mode.Degrees[0];
        bool IsTonic((int RootPc, Shape Shape) c) => c.RootPc == tonicPc && RoleFit(c.Shape, tonic) >= 1.0;
        if (IsTonic(context[0]) || IsTonic(context[^1])) { coverage += 0.1; }

        return Math.Exp(8.0 * (coverage - 1.0));
    }

    // ---- input shape ---------------------------------------------------------

    private enum Triad { Major, Minor, Diminished, Augmented, Sus, Power }

    /// <summary>The input chord reduced to what the role model needs.</summary>
    private sealed record Shape(Triad Triad, bool HasMajor7, bool HasMinor7, bool HasDim7, bool HasColour, IReadOnlySet<int> Intervals)
    {
        public bool HasSeventh => HasMajor7 || HasMinor7 || HasDim7;

        public static Shape Of(ChordSpec spec)
        {
            var tones = spec.Tones.Where(t => t.Function != ChordSpec.BassFunction).ToList();
            var fns = tones.Select(t => t.Function).ToHashSet(StringComparer.Ordinal);
            var intervals = tones.Select(t => ((t.Semitones % 12) + 12) % 12).ToHashSet();

            var triad =
                fns.Contains("b3") && fns.Contains("b5") ? Triad.Diminished
                : fns.Contains("b3") ? Triad.Minor
                : fns.Contains("3") && fns.Contains("#5") ? Triad.Augmented
                : fns.Contains("3") ? Triad.Major
                : fns.Contains("4") || fns.Contains("2") ? Triad.Sus
                : fns.Contains("5") ? Triad.Power
                : Triad.Major;

            var colour = fns.Overlaps(["9", "2", "4", "11", "13", "6"]) || triad == Triad.Sus;
            return new Shape(triad, fns.Contains("7"), fns.Contains("b7"), fns.Contains("bb7"), colour, intervals);
        }
    }

    /// <summary>
    /// How plausible it is that a chord of this shape plays degree <paramref name="d"/>.
    /// 0 means "cannot". 1 is a plain fit.
    /// </summary>
    private static double RoleFit(Shape s, Degree d) => (s.Triad, d.Kind) switch
    {
        (Triad.Major, Kind.Major) when s.HasMajor7 => d.Major7Diatonic ? 1.0 : 0.1,
        (Triad.Major, Kind.Major) when s.HasMinor7 => d.DominantFunction ? 1.2 : 0.25,
        (Triad.Major, Kind.Major) => 1.0,
        (Triad.Major, Kind.Dominant) => s.HasMajor7 ? 0 : s.HasMinor7 ? 1.0 : 0.3,
        (Triad.Minor, Kind.Minor) when s.HasMajor7 => 0.3,
        // m7 is the archetypal ii chord (ii–V).
        (Triad.Minor, Kind.Minor) when s.HasMinor7 => d.Name == "ii" ? 1.4 : 1.0,
        (Triad.Minor, Kind.Minor) => 1.0,
        (Triad.Diminished, Kind.Diminished) => 1.0,
        (Triad.Diminished, Kind.Dominant) => s.HasDim7 ? 0.3 : 0, // vii°7 as rootless V7b9
        (Triad.Augmented, Kind.Major) => d.DominantFunction ? 1.0 : d.Name is "I" or "III" ? 0.6 : 0.2,
        (Triad.Sus, Kind.Major) => 1.0,
        (Triad.Sus, Kind.Dominant) => 0.5,
        (Triad.Sus, Kind.Minor) => 0.4,
        (Triad.Power, Kind.Major) => 1.0,
        (Triad.Power, Kind.Minor) => 0.7,
        _ => 0,
    };

    // ---- variants ------------------------------------------------------------

    private sealed record Variant(string Suffix, double Weight, int[] Intervals, bool Seventh, bool Colour, bool Power = false)
    {
        public bool Matches(Shape s) => s.Intervals.SetEquals(Intervals);
    }

    private static readonly Variant[] MajorVariants =
    [
        new("",     0.50, [0, 4, 7],         Seventh: false, Colour: false),
        new("maj7", 0.14, [0, 4, 7, 11],     Seventh: true,  Colour: false),
        new("add9", 0.08, [0, 2, 4, 7],      Seventh: false, Colour: true),
        new("5",    0.06, [0, 7],            Seventh: false, Colour: false, Power: true),
        new("sus2", 0.06, [0, 2, 7],         Seventh: false, Colour: true),
        new("sus4", 0.05, [0, 5, 7],         Seventh: false, Colour: true),
        new("6",    0.04, [0, 4, 7, 9],      Seventh: false, Colour: true),
        new("7",    0.04, [0, 4, 7, 10],     Seventh: true,  Colour: false),
        new("maj9", 0.03, [0, 2, 4, 7, 11],  Seventh: true,  Colour: true),
    ];

    // A major triad in dominant function (V of a major or minor key).
    private static readonly Variant[] DominantFunctionVariants =
    [
        new("",      0.42, [0, 4, 7],           Seventh: false, Colour: false),
        new("7",     0.30, [0, 4, 7, 10],       Seventh: true,  Colour: false),
        new("sus4",  0.06, [0, 5, 7],           Seventh: false, Colour: true),
        new("5",     0.05, [0, 7],              Seventh: false, Colour: false, Power: true),
        new("7sus4", 0.05, [0, 5, 7, 10],       Seventh: true,  Colour: true),
        new("9",     0.05, [0, 2, 4, 7, 10],    Seventh: true,  Colour: true),
        new("add9",  0.04, [0, 2, 4, 7],        Seventh: false, Colour: true),
        new("13",    0.03, [0, 2, 4, 5, 7, 9, 10], Seventh: true, Colour: true),
    ];

    private static readonly Variant[] MinorVariants =
    [
        new("m",     0.50, [0, 3, 7],          Seventh: false, Colour: false),
        new("m7",    0.25, [0, 3, 7, 10],      Seventh: true,  Colour: false),
        new("madd9", 0.06, [0, 2, 3, 7],       Seventh: false, Colour: true),
        new("m9",    0.05, [0, 2, 3, 7, 10],   Seventh: true,  Colour: true),
        new("5",     0.04, [0, 7],             Seventh: false, Colour: false, Power: true),
        new("sus2",  0.04, [0, 2, 7],          Seventh: false, Colour: true),
        new("m6",    0.03, [0, 3, 7, 9],       Seventh: false, Colour: true),
        new("m11",   0.03, [0, 2, 3, 5, 7, 10], Seventh: true, Colour: true),
    ];

    private static readonly Variant[] DiminishedVariants =
    [
        new("dim",  0.45, [0, 3, 6],     Seventh: false, Colour: false),
        new("m7b5", 0.40, [0, 3, 6, 10], Seventh: true,  Colour: false),
        new("dim7", 0.15, [0, 3, 6, 9],  Seventh: true,  Colour: false),
    ];

    // Secondary dominants (V/x) — the 7th is the point of them.
    private static readonly Variant[] SecondaryDominantVariants =
    [
        new("7",   0.65, [0, 4, 7, 10],     Seventh: true,  Colour: false),
        new("",    0.20, [0, 4, 7],         Seventh: false, Colour: false),
        new("9",   0.08, [0, 2, 4, 7, 10],  Seventh: true,  Colour: true),
        new("7b9", 0.07, [0, 1, 4, 7, 10],  Seventh: true,  Colour: true),
    ];

    private static Variant[] VariantsFor(Degree d) => d.Kind switch
    {
        Kind.Major => d.DominantFunction ? DominantFunctionVariants : MajorVariants,
        Kind.Minor => MinorVariants,
        Kind.Diminished => DiminishedVariants,
        Kind.Dominant => SecondaryDominantVariants,
        _ => MajorVariants,
    };

    /// <summary>
    /// Players tend to stay in the colour they're in: a 7th chord is more
    /// likely followed by 7ths, a power chord by power chords, a sus/add
    /// chord by more sus/add colour.
    /// </summary>
    private static double ColourBias(Shape input, Variant v)
    {
        var bias = 1.0;
        if (input.HasSeventh) { bias *= v.Seventh ? 2.2 : 0.7; }
        if (input.Triad == Triad.Power) { bias *= v.Power ? 5.0 : 1.0; }
        if (input.HasColour && v.Colour) { bias *= 1.6; }
        return bias;
    }

    // ---- spelling ------------------------------------------------------------

    /// <summary>
    /// Spells the hypothesised key's tonic by walking back from the input
    /// chord's own letter, so the user's spelling is preserved (C# as V gives
    /// F# major, not Gb). Falls back to the conventional key spelling when that
    /// walk would need a double accidental or more than seven sharps/flats.
    /// </summary>
    private static Note SpellTonic(Note inputRoot, Degree inputDegree, int tonicPc, bool isMinor)
    {
        var letter = Note.LetterPlus(inputRoot.Letter, -inputDegree.Steps);
        var accidental = Normalize(tonicPc - Note.NaturalPitchClass(letter));
        if (Math.Abs(accidental) <= 1)
        {
            var candidate = new Note(letter, accidental);
            if (Math.Abs(Fifths(candidate) - (isMinor ? 3 : 0)) <= 7) { return candidate; }
        }
        return Note.Parse(isMinor ? MinorTonics[tonicPc] : MajorTonics[tonicPc]);
    }

    private static readonly string[] MajorTonics = ["C", "Db", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B"];
    private static readonly string[] MinorTonics = ["C", "C#", "D", "Eb", "E", "F", "F#", "G", "G#", "A", "Bb", "B"];

    /// <summary>Position on the circle of fifths: C = 0, G = 1, F = −1, F# = 6, …</summary>
    private static int Fifths(Note n)
    {
        int natural = n.Letter switch
        {
            Letter.F => -1,
            Letter.C => 0,
            Letter.G => 1,
            Letter.D => 2,
            Letter.A => 3,
            Letter.E => 4,
            Letter.B => 5,
            _ => 0,
        };
        return natural + 7 * n.Accidental;
    }

    /// <summary>
    /// Spells a degree's root by letter-walking from the tonic (iii of D is
    /// F#, not Gb). Respells to the plainest name when the walk lands on a
    /// double accidental or an E#/B#/Cb/Fb a guitarist wouldn't write.
    /// </summary>
    private static Note SpellDegree(Note tonic, Degree d, int pc)
    {
        var letter = Note.LetterPlus(tonic.Letter, d.Steps);
        var accidental = Normalize(pc - Note.NaturalPitchClass(letter));
        var awkward = Math.Abs(accidental) > 1
            || (accidental == 1 && letter is Letter.E or Letter.B)
            || (accidental == -1 && letter is Letter.C or Letter.F);
        return awkward ? Note.Spell(pc, letter) : new Note(letter, accidental);
    }

    /// <summary>
    /// A candidate merged from several key readings takes the spelling of its
    /// strongest one, which can be a flat key for a sharp input (C# → Eb).
    /// When the input and context lean one way, single accidentals the other
    /// way are flipped to match (Eb → D#); naturals are left alone.
    /// </summary>
    private static string MatchAccidentals(Note root, int bias)
    {
        if (bias > 0 && root.Accidental == -1) { return Note.Spell(root.PitchClass.Value, Note.LetterPlus(root.Letter, -1)).ToString(); }
        if (bias < 0 && root.Accidental == 1) { return Note.Spell(root.PitchClass.Value, Note.LetterPlus(root.Letter, 1)).ToString(); }
        return root.ToString();
    }

    private static int Normalize(int accidental)
    {
        var a = ((accidental % 12) + 12) % 12;
        return a > 6 ? a - 12 : a;
    }

    private sealed class Accumulator
    {
        private double _best;
        public double Mass { get; private set; }
        public Note Root { get; private set; }
        public string Suffix { get; private set; } = "";
        public string? Reason { get; private set; }

        public void Add(double w, Note root, string suffix, string reason)
        {
            Mass += w;
            // Strict > keeps the first-seen reading on ties, so output is
            // deterministic for the fixed key/degree iteration order.
            if (w > _best) { _best = w; Root = root; Suffix = suffix; Reason = reason; }
        }
    }

    // ---- harmonic model ------------------------------------------------------

    private enum Kind { Major, Minor, Diminished, Dominant }

    /// <param name="Offset">Semitones above the tonic.</param>
    /// <param name="Steps">Letter steps above the tonic (for spelling).</param>
    /// <param name="Prior">How likely an isolated chord of this kind is playing this role.</param>
    /// <param name="Diatonic">In the key proper (vs borrowed / secondary).</param>
    /// <param name="DominantFunction">A V chord: takes 7th / sus variants, resolves to i/I.</param>
    /// <param name="Major7Diatonic">The diatonic 7th on this degree is a major 7th (I, IV; III, VI in minor).</param>
    private sealed record Degree(
        string Name, int Offset, int Steps, Kind Kind, double Prior,
        bool Diatonic = true, bool DominantFunction = false, bool Major7Diatonic = false);

    private sealed record Mode(
        bool IsMinor,
        double Prior,
        Degree[] Degrees,
        Dictionary<string, (string To, double Weight)[]> Transitions)
    {
        public Degree Degree(string name) => Degrees.First(d => d.Name == name);
    }

    // Transition weights are rough corpus-informed frequencies (rock/pop and
    // common-practice): per source degree, roughly "how often does this go
    // to that". They need not sum to 1 — rows are relative, and the final
    // softmax normalises. A same-name target (I → I) is a colour change on
    // the same root (D → Dsus4, D → Dmaj7); the exact input chord is skipped.
    private static readonly Mode MajorMode = new(
        IsMinor: false,
        Prior: 1.0,
        Degrees:
        [
            new("I",    0,  0, Kind.Major,      1.00, Major7Diatonic: true),
            new("ii",   2,  1, Kind.Minor,      0.50),
            new("iii",  4,  2, Kind.Minor,      0.30),
            new("IV",   5,  3, Kind.Major,      0.60, Major7Diatonic: true),
            new("V",    7,  4, Kind.Major,      0.60, DominantFunction: true),
            new("vi",   9,  5, Kind.Minor,      0.60),
            new("vii°", 11, 6, Kind.Diminished, 0.50),
            new("bVII", 10, 6, Kind.Major,      0.12, Diatonic: false),
            new("bVI",  8,  5, Kind.Major,      0.08, Diatonic: false, Major7Diatonic: true),
            new("bIII", 3,  2, Kind.Major,      0.06, Diatonic: false, Major7Diatonic: true),
            new("iv",   5,  3, Kind.Minor,      0.08, Diatonic: false),
            new("V/V",  2,  1, Kind.Dominant,   0.08, Diatonic: false),
            new("V/vi", 4,  2, Kind.Dominant,   0.06, Diatonic: false),
            new("V/ii", 9,  5, Kind.Dominant,   0.05, Diatonic: false),
            new("V/IV", 0,  0, Kind.Dominant,   0.06, Diatonic: false),
        ],
        Transitions: new()
        {
            ["I"] = [("V", 0.26), ("IV", 0.22), ("vi", 0.16), ("ii", 0.09), ("bVII", 0.07), ("I", 0.07),
                     ("iii", 0.04), ("V/V", 0.03), ("iv", 0.03), ("bVI", 0.03), ("V/vi", 0.02), ("V/IV", 0.02)],
            ["ii"] = [("V", 0.45), ("IV", 0.12), ("I", 0.08), ("vi", 0.08), ("iii", 0.05), ("ii", 0.05),
                      ("vii°", 0.04), ("V/V", 0.03), ("bVII", 0.03)],
            ["iii"] = [("vi", 0.35), ("IV", 0.25), ("ii", 0.12), ("I", 0.08), ("V", 0.06), ("V/vi", 0.05), ("iii", 0.04)],
            ["IV"] = [("I", 0.28), ("V", 0.26), ("vi", 0.10), ("ii", 0.08), ("iv", 0.08), ("IV", 0.06),
                      ("bVII", 0.06), ("iii", 0.03)],
            ["V"] = [("I", 0.50), ("vi", 0.18), ("IV", 0.12), ("V", 0.06), ("bVI", 0.04), ("ii", 0.03),
                     ("iii", 0.03), ("V/vi", 0.02)],
            ["vi"] = [("IV", 0.32), ("ii", 0.18), ("V", 0.18), ("I", 0.10), ("iii", 0.08), ("vi", 0.05),
                      ("bVII", 0.03), ("V/ii", 0.02)],
            ["vii°"] = [("I", 0.60), ("iii", 0.15), ("vi", 0.10), ("V", 0.05)],
            ["bVII"] = [("I", 0.40), ("IV", 0.25), ("bVI", 0.10), ("V", 0.08), ("vi", 0.05), ("bIII", 0.05)],
            ["bVI"] = [("bVII", 0.35), ("I", 0.20), ("V", 0.15), ("iv", 0.10), ("bIII", 0.08), ("IV", 0.05)],
            ["bIII"] = [("bVI", 0.20), ("IV", 0.20), ("bVII", 0.20), ("I", 0.20), ("iv", 0.10)],
            ["iv"] = [("I", 0.45), ("V", 0.20), ("bVII", 0.12), ("bVI", 0.10), ("IV", 0.05)],
            ["V/V"] = [("V", 0.60), ("ii", 0.10), ("IV", 0.10), ("I", 0.10)],
            ["V/vi"] = [("vi", 0.60), ("IV", 0.20), ("ii", 0.10)],
            ["V/ii"] = [("ii", 0.60), ("V", 0.15), ("IV", 0.10)],
            ["V/IV"] = [("IV", 0.70), ("ii", 0.10)],
        });

    private static readonly Mode MinorMode = new(
        IsMinor: true,
        Prior: 0.8,
        Degrees:
        [
            new("i",    0,  0, Kind.Minor,      1.00),
            new("ii°",  2,  1, Kind.Diminished, 0.40),
            new("III",  3,  2, Kind.Major,      0.35, Major7Diatonic: true),
            new("iv",   5,  3, Kind.Minor,      0.50),
            new("v",    7,  4, Kind.Minor,      0.30),
            // Harmonic-minor V: not in the natural-minor scale, but common
            // enough that a context chord on it counts as fully in-key.
            new("V",    7,  4, Kind.Major,      0.30, DominantFunction: true),
            new("VI",   8,  5, Kind.Major,      0.40, Major7Diatonic: true),
            new("VII",  10, 6, Kind.Major,      0.40),
            new("vii°", 11, 6, Kind.Diminished, 0.20, Diatonic: false),
            new("IV",   5,  3, Kind.Major,      0.08, Diatonic: false),
            new("bII",  1,  1, Kind.Major,      0.04, Diatonic: false, Major7Diatonic: true),
        ],
        Transitions: new()
        {
            ["i"] = [("iv", 0.18), ("VI", 0.18), ("VII", 0.16), ("V", 0.12), ("III", 0.10), ("i", 0.07),
                     ("v", 0.06), ("ii°", 0.05), ("IV", 0.04), ("bII", 0.02)],
            ["ii°"] = [("V", 0.50), ("i", 0.20), ("III", 0.10), ("VII", 0.10), ("iv", 0.05)],
            ["III"] = [("VI", 0.22), ("VII", 0.20), ("iv", 0.18), ("i", 0.18), ("III", 0.05), ("v", 0.05), ("ii°", 0.05)],
            ["iv"] = [("i", 0.25), ("V", 0.20), ("VII", 0.18), ("VI", 0.12), ("III", 0.06), ("ii°", 0.05),
                      ("v", 0.05), ("iv", 0.05)],
            ["v"] = [("i", 0.30), ("VI", 0.25), ("iv", 0.15), ("VII", 0.15), ("III", 0.08)],
            ["V"] = [("i", 0.55), ("VI", 0.20), ("iv", 0.07), ("V", 0.05), ("VII", 0.05)],
            ["VI"] = [("VII", 0.30), ("III", 0.15), ("iv", 0.15), ("i", 0.15), ("V", 0.10), ("VI", 0.05), ("ii°", 0.05)],
            ["VII"] = [("III", 0.30), ("i", 0.30), ("VI", 0.12), ("iv", 0.10), ("v", 0.05), ("V", 0.05)],
            ["vii°"] = [("i", 0.70), ("III", 0.10), ("VI", 0.10)],
            ["IV"] = [("i", 0.40), ("VII", 0.20), ("v", 0.10), ("III", 0.10)],
            ["bII"] = [("V", 0.50), ("i", 0.30), ("VII", 0.10)],
        });

    private static readonly Mode[] Modes = [MajorMode, MinorMode];
}

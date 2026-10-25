using System.Collections.Immutable;
using Dadabe.Core.Chord;

namespace Dadabe.Core.Transform;

/// <summary>
/// Per-chord PLR neighbors for graphing a progression (D48). The operations
/// themselves are <see cref="PlrTransform"/>'s; this adds the two things a
/// neighborhood view needs on top: extended chords are mapped through their
/// triad core (<c>Cmaj7</c> and <c>C7</c> act as <c>C</c>, <c>Am7</c> as
/// <c>Am</c>) rather than skipped, and <see cref="OpBetween"/> recognizes
/// when a progression step <em>is</em> a single P, L or R. Chords whose core
/// isn't major or minor (dim, aug, sus, power chords) have no neighbors.
/// <see cref="PathBetween"/> generalizes <see cref="OpBetween"/> to the
/// shortest P/L/R word between any two major/minor triads.
/// </summary>
public static class NeoRiemannian
{
    public static readonly ImmutableArray<string> Ops = ["P", "L", "R"];

    /// <summary>
    /// The named compound moves, each defined by one P/L/R word that spells
    /// it: Slide (C ↔ C♯m, shared third), Nebenverwandt (C ↔ Fm) and the
    /// hexatonic pole (C ↔ A♭m). Matched by result, so any equally short
    /// word reaching the same triad still gets the name.
    /// </summary>
    public static readonly ImmutableArray<(string Name, string Description, string Word)> Compounds =
    [
        ("S", "slide", "LPR"),
        ("N", "nebenverwandt", "RLP"),
        ("H", "hexatonic pole", "LPL"),
    ];

    /// <summary>The chord's triad core as a plain major ("") or minor ("m") triad, or null when it is neither.</summary>
    public static ChordSymbol? TriadCore(ChordSymbol chord)
    {
        ArgumentNullException.ThrowIfNull(chord);
        if (!ChordApproximation.CoreByQuality.TryGetValue(chord.Quality, out var core)) { return null; }
        if (core.Triad is not ("" or "m")) { return null; }
        return new ChordSymbol(chord.Root, core.Triad, ImmutableArray<string>.Empty, ImmutableArray<string>.Empty, Bass: null);
    }

    /// <summary>
    /// Applies <paramref name="op"/> (<c>P</c>, <c>L</c> or <c>R</c>) to the
    /// chord's triad core, returning the resulting triad's symbol, or null
    /// when the chord has no major/minor core.
    /// </summary>
    public static string? Apply(ChordSymbol chord, string op)
    {
        if (TriadCore(chord) is not { } triad) { return null; }
        if (!Ops.Contains(op)) { throw new ArgumentException("plr 'op' must be P, L, or R.", nameof(op)); }
        return PlrTransform.Step(triad, op, out _).ToSymbol();
    }

    /// <summary>
    /// The single PLR operation taking <paramref name="from"/>'s triad core to
    /// <paramref name="to"/>'s, compared by pitch class so enharmonic
    /// spellings match, or null when no single operation does.
    /// </summary>
    public static string? OpBetween(ChordSymbol from, ChordSymbol to, ChordParser parser)
    {
        ArgumentNullException.ThrowIfNull(parser);
        if (TriadCore(from) is null || TriadCore(to) is not { } target) { return null; }
        foreach (var op in Ops)
        {
            var result = parser.Parse(Apply(from, op)!);
            if (result.Quality == target.Quality && result.Root.PitchClass == target.Root.PitchClass)
            {
                return op;
            }
        }
        return null;
    }

    /// <summary>
    /// The chord's triad core as a pitch-class root and a minor flag, or null
    /// when it has no major/minor core. Enharmonic spellings compare equal.
    /// </summary>
    public static (int RootPc, bool IsMinor)? TriadKey(ChordSymbol chord) =>
        TriadCore(chord) is { } triad ? (triad.Root.PitchClass.Value, triad.Quality == "m") : null;

    /// <summary>
    /// The shortest P/L/R word taking <paramref name="from"/>'s triad core to
    /// <paramref name="to"/>'s (applied left to right), or null when either
    /// chord has no major/minor core. The word is empty when both share a
    /// core (C → Cmaj7). Ties go to the first word in P, L, R order, so the
    /// result is deterministic. <see cref="PlrPath.Compound"/> names the step
    /// when it is one of <see cref="Compounds"/>.
    /// </summary>
    public static PlrPath? PathBetween(ChordSymbol from, ChordSymbol to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (TriadKey(from) is not { } start || TriadKey(to) is not { } target) { return null; }

        // Breadth-first over the 24 major/minor triads; every one is reachable.
        var wordTo = new Dictionary<(int, bool), string> { [start] = string.Empty };
        var queue = new Queue<(int RootPc, bool IsMinor)>([start]);
        while (!wordTo.ContainsKey(target))
        {
            var triad = queue.Dequeue();
            foreach (var op in Ops)
            {
                var next = Step(triad, op);
                if (wordTo.TryAdd(next, wordTo[triad] + op)) { queue.Enqueue(next); }
            }
        }

        var word = wordTo[target];
        var compound = Compounds.FirstOrDefault(c => c.Word.Aggregate(start, (t, op) => Step(t, op.ToString())) == target);

        // The triads the word passes through between the two chords. Each step is
        // spelled from the last one's letter, as PlrTransform would, then eased to
        // the fewest accidentals so a chain can't drift into names like E#m.
        var via = new List<string>(Math.Max(0, word.Length - 1));
        var current = TriadCore(from)!;
        foreach (var op in word[..^Math.Min(1, word.Length)])
        {
            current = PlrTransform.Step(current, op.ToString(), out _);
            current = current with { Root = Note.Spell(current.Root.PitchClass.Value, current.Root.Letter) };
            via.Add(current.ToSymbol());
        }

        return new PlrPath(word, compound.Name, compound.Description, via);
    }

    /// <summary>
    /// One P, L or R on a (root, minor) triad: the same motions as
    /// <see cref="PlrTransform"/>, in pitch-class arithmetic so a search
    /// needn't re-parse or respell between steps.
    /// </summary>
    public static (int RootPc, bool IsMinor) Step((int RootPc, bool IsMinor) triad, string op)
    {
        var shift = (op, triad.IsMinor) switch
        {
            ("P", _) => 0,
            ("L", false) => 4,
            ("L", true) => 8,
            ("R", false) => 9,
            ("R", true) => 3,
            _ => throw new ArgumentException($"'{op}' is not P, L or R.", nameof(op)),
        };
        return ((triad.RootPc + shift) % 12, !triad.IsMinor);
    }
}

/// <summary>
/// A shortest P/L/R word between two triads (see <see cref="NeoRiemannian.PathBetween"/>).
/// <see cref="Compound"/> is the single-letter name (S, N, H) when the step
/// is one of <see cref="NeoRiemannian.Compounds"/>, with its
/// <see cref="CompoundDescription"/>. <see cref="Via"/> lists the triads the
/// word passes through on the way (empty for a single op or the same triad):
/// <c>C → G</c> is <c>LR</c> via <c>Em</c>. A two-letter word's route is the
/// only one; longer words can tie (<c>LPR</c> and <c>RPL</c> are both slide),
/// so theirs is one shortest route among equals.
/// </summary>
public sealed record PlrPath(string Word, string? Compound, string? CompoundDescription, IReadOnlyList<string> Via)
{
    public bool IsSingleOp => Word.Length == 1;
}

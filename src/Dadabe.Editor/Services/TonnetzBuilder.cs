using System.Globalization;
using Dadabe.Core.Chord;
using Dadabe.Core.Transform;
using Dadabe.Editor.Slices;

namespace Dadabe.Editor.Services;

/// <summary>
/// Lays out a progression as a path on the Tonnetz (D48) for <c>Tonnetz.cshtml</c>.
/// Lattice point (a, b) holds pitch class 7a + 4b: fifths run left to right
/// and major thirds up and to the right, so every major triad is an
/// upward triangle, every minor triad a downward one, and P, L and R each
/// flip a triangle across one of its edges. The lattice repeats, so each
/// chord is placed on the copy of its triangle nearest the previous chord's
/// — a progression of small moves stays a compact path. Extended chords act
/// through their triad core, as on the PLR page.
/// </summary>
public static class TonnetzBuilder
{
    /// <summary>Length of one lattice edge, in pixels.</summary>
    public const double Edge = 110;

    public static readonly double RowHeight = Edge * Math.Sqrt(3) / 2;

    private const double Margin = 50;

    private static readonly string[] PcNames = ["C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B"];

    public static TonnetzModel Build(ProgressionModel progression, ChordParser parser, ProgressionViewTarget? target = null)
    {
        ArgumentNullException.ThrowIfNull(progression);
        ArgumentNullException.ThrowIfNull(parser);
        target ??= ProgressionViewTarget.ForProgression(progression.Slug);

        var chords = new List<TonnetzChord>();
        var placed = new List<(int Step, ChordSymbol Chord, (int A, int B) Anchor, bool IsMinor)>();
        (double X, double Y) previous = (0, 0);

        for (var i = 0; i < progression.Chords.Count; i++)
        {
            var symbol = progression.Chords[i];
            if (!parser.TryParse(symbol, out var chord, out _))
            {
                chords.Add(new TonnetzChord(symbol, "can't parse"));
                continue;
            }
            if (NeoRiemannian.TriadKey(chord) is not { } triad)
            {
                chords.Add(new TonnetzChord(symbol, "not major/minor"));
                continue;
            }

            var anchor = NearestAnchor(triad.RootPc, triad.IsMinor, previous);
            previous = Centroid(anchor, triad.IsMinor);
            placed.Add((i, chord, anchor, triad.IsMinor));
            chords.Add(new TonnetzChord(symbol, null));
        }

        if (placed.Count == 0)
        {
            return new TonnetzModel(progression.Name, target, 0, 0, [], [], [], [], chords);
        }

        // The window: every visited triangle's corners, padded by one edge.
        var corners = placed.SelectMany(p => Corners(p.Anchor, p.IsMinor)).Select(Position).ToList();
        var minX = corners.Min(c => c.X) - Edge;
        var maxX = corners.Max(c => c.X) + Edge;
        var minY = corners.Min(c => c.Y) - RowHeight;
        var maxY = corners.Max(c => c.Y) + RowHeight;
        (double X, double Y) ToCanvas((double X, double Y) p) => (p.X - minX + Margin, p.Y - minY + Margin);
        bool InWindow((double X, double Y) p) => p.X >= minX - 0.5 && p.X <= maxX + 0.5 && p.Y >= minY - 0.5 && p.Y <= maxY + 0.5;

        var bMin = (int)Math.Floor(-maxY / RowHeight);
        var bMax = (int)Math.Ceiling(-minY / RowHeight);
        var lattice = new List<(int A, int B)>();
        for (var b = bMin; b <= bMax; b++)
        {
            // x = a·Edge + b·Edge/2, so solve for the a range covering [minX, maxX].
            var aMin = (int)Math.Floor((minX / Edge) - (b / 2.0));
            var aMax = (int)Math.Ceiling((maxX / Edge) - (b / 2.0));
            for (var a = aMin; a <= aMax; a++)
            {
                if (InWindow(Position((a, b)))) { lattice.Add((a, b)); }
            }
        }
        var inLattice = lattice.ToHashSet();

        var points = lattice
            .Select(p => { var (x, y) = ToCanvas(Position(p)); return new TonnetzPoint(x, y, PcNames[PitchClassAt(p)]); })
            .ToList();

        // Each point links to its fifth (→), major third (↗) and minor third (↘) neighbors.
        var edges = new List<TonnetzEdge>();
        foreach (var p in lattice)
        {
            foreach (var q in new[] { (p.A + 1, p.B), (p.A, p.B + 1), (p.A + 1, p.B - 1) })
            {
                if (!inLattice.Contains(q)) { continue; }
                var (x1, y1) = ToCanvas(Position(p));
                var (x2, y2) = ToCanvas(Position(q));
                edges.Add(new TonnetzEdge(x1, y1, x2, y2));
            }
        }

        var triangles = placed
            .GroupBy(p => (p.Anchor, p.IsMinor))
            .Select(g =>
            {
                var first = g.First();
                var (cx, cy) = ToCanvas(Centroid(first.Anchor, first.IsMinor));
                var svgPoints = string.Join(' ', Corners(first.Anchor, first.IsMinor)
                    .Select(c => ToCanvas(Position(c)))
                    .Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.X:0.#},{c.Y:0.#}")));
                var steps = g.Select(p => p.Step).ToList();
                var title = string.Join(", ", g.Select(p => $"{p.Step + 1}. {progression.Chords[p.Step]}"));
                return new TonnetzTriangle(NeoRiemannian.TriadCore(first.Chord)!.ToSymbol(), first.IsMinor, svgPoints, cx, cy, steps, title);
            })
            .ToList();

        var segments = new List<TonnetzSegment>();
        for (var k = 0; k + 1 < placed.Count; k++)
        {
            var (from, to) = (placed[k], placed[k + 1]);
            if (from.Anchor == to.Anchor && from.IsMinor == to.IsMinor) { continue; }
            var (x1, y1) = ToCanvas(Centroid(from.Anchor, from.IsMinor));
            var (x2, y2) = ToCanvas(Centroid(to.Anchor, to.IsMinor));
            segments.Add(new TonnetzSegment(
                from.Step, to.Step, x1, y1, x2, y2,
                NeoRiemannian.PathBetween(from.Chord, to.Chord)?.Word,
                SkipsChords: to.Step - from.Step > 1));
        }

        var width = (int)Math.Ceiling(maxX - minX + (2 * Margin));
        var height = (int)Math.Ceiling(maxY - minY + (2 * Margin));
        return new TonnetzModel(progression.Name, target, width, height, points, edges, triangles, segments, chords);
    }

    /// <summary>Pitch class at lattice point (a, b): a fifths right, b major thirds up.</summary>
    public static int PitchClassAt((int A, int B) p) => (((7 * p.A) + (4 * p.B)) % 12 + 12) % 12;

    /// <summary>Unscaled-origin pixel position; y grows downward as in SVG, so "up" is −y.</summary>
    public static (double X, double Y) Position((int A, int B) p) => ((p.A * Edge) + (p.B * Edge / 2), -p.B * RowHeight);

    /// <summary>
    /// Root, fifth, third: major (a, b), (a+1, b), (a, b+1) points up;
    /// minor (a, b), (a+1, b), (a+1, b−1) points down. The two share the
    /// root–fifth edge, which is the P flip.
    /// </summary>
    public static (int A, int B)[] Corners((int A, int B) root, bool isMinor) =>
        isMinor
            ? [root, (root.A + 1, root.B), (root.A + 1, root.B - 1)]
            : [root, (root.A + 1, root.B), (root.A, root.B + 1)];

    public static (double X, double Y) Centroid((int A, int B) root, bool isMinor)
    {
        var c = Corners(root, isMinor).Select(Position).ToArray();
        return ((c[0].X + c[1].X + c[2].X) / 3, (c[0].Y + c[1].Y + c[2].Y) / 3);
    }

    /// <summary>
    /// The copy of the (root, minor) triangle whose centroid is closest to
    /// <paramref name="near"/>; ties go to the lowest (b, a) so placement is
    /// deterministic. ±6 fifths and ±3 thirds always contain a copy.
    /// </summary>
    private static (int A, int B) NearestAnchor(int rootPc, bool isMinor, (double X, double Y) near)
    {
        var a0 = (int)Math.Round((near.X / Edge) + (near.Y / RowHeight / 2));
        var b0 = (int)Math.Round(-near.Y / RowHeight);
        (int A, int B) best = default;
        var bestDistance = double.MaxValue;
        for (var b = b0 - 3; b <= b0 + 3; b++)
        {
            for (var a = a0 - 6; a <= a0 + 6; a++)
            {
                if (PitchClassAt((a, b)) != rootPc) { continue; }
                var (x, y) = Centroid((a, b), isMinor);
                var distance = ((x - near.X) * (x - near.X)) + ((y - near.Y) * (y - near.Y));
                if (distance < bestDistance - 1e-6)
                {
                    best = (a, b);
                    bestDistance = distance;
                }
            }
        }
        return best;
    }
}

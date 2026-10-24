using Dadabe.Core.Chord;
using Dadabe.Core.Transform;
using Dadabe.Editor.Slices;

namespace Dadabe.Editor.Services;

/// <summary>
/// Lays out a progression's PLR neighborhood (D48) for <c>PlrGraph.cshtml</c>:
/// the progression runs top to bottom down the left, and each chord's L, R and
/// P neighbors fan out to its right. Layout lives here rather than in the view
/// so it can be unit-tested and the SVG stays a dumb renderer.
/// </summary>
public static class PlrGraphBuilder
{
    public const double RowHeight = 130;
    public const double NodeHeight = 32;
    public const double NeighborWidth = 46;

    /// <summary>Vertical distance between the stacked L/R/P neighbors of one chord.</summary>
    public const double NeighborSpread = 40;

    /// <summary>Horizontal gap between the widest chord node and the neighbor column.</summary>
    public const double FanGap = 110;

    /// <summary>Minimum room left of the chord column for the step arrows' path labels.</summary>
    private const double MinLabelGutter = 24;

    private const double Margin = 20;

    /// <summary>Vertical distance between legend entries, and the legend's own block.</summary>
    public const double LegendLineHeight = 22;
    private const double LegendTopGap = 20;

    /// <summary>Wide enough for the longest legend entry even when the graph itself is narrower.</summary>
    public const int MinWidth = 300;

    /// <summary>Neighbor fan order, top to bottom beside each chord.</summary>
    private static readonly string[] FanOrder = ["L", "R", "P"];

    /// <summary>Rough text width for sizing a chord node around its symbol.</summary>
    public static double NodeWidth(string symbol) => Math.Max(48, (symbol.Length * 9) + 22);

    /// <summary>Text under a step's P/L/R word naming the triads it passes through, e.g. "via Em", or null for a one-op step.</summary>
    public static string? ViaText(PlrPath path) =>
        path.Via.Count == 0 ? null : "via " + string.Join(", ", path.Via);

    /// <summary>Rough width of a step's label: the widest of the bold P/L/R word and the smaller lines under it.</summary>
    private static double LabelWidth(PlrPath? path) =>
        path is null ? 0 : new[]
        {
            path.Word.Length * 10,
            (ViaText(path)?.Length ?? 0) * 6.5,
            (path.CompoundDescription?.Length ?? 0) * 6.5,
        }.Max();

    public static PlrGraphModel Build(ProgressionModel progression, ChordParser parser, ProgressionViewTarget? target = null)
    {
        ArgumentNullException.ThrowIfNull(progression);
        ArgumentNullException.ThrowIfNull(parser);

        var parsed = progression.Chords
            .Select(c => parser.TryParse(c, out var chord, out _) ? chord : null)
            .ToList();

        // D48: every step is labeled with its shortest P/L/R word, not just single ops.
        var paths = parsed.Zip(parsed.Skip(1), (a, b) => a is not null && b is not null ? NeoRiemannian.PathBetween(a, b) : null).ToList();

        // One shared chord column, centered on the widest symbol, so every
        // step arrow is a straight vertical line.
        var widest = progression.Chords.Select(NodeWidth).DefaultIfEmpty(NodeWidth("")).Max();
        var gutter = Math.Max(MinLabelGutter, paths.Select(LabelWidth).DefaultIfEmpty(0).Max() + 12);
        var chordX = Margin + gutter + (widest / 2);
        var neighborX = chordX + (widest / 2) + FanGap + (NeighborWidth / 2);
        var firstY = Margin + NeighborSpread + (NodeHeight / 2);

        var chords = new List<PlrChordNode>();
        var neighbors = new List<PlrNeighborNode>();
        var steps = new List<PlrStepEdge>();

        for (var i = 0; i < progression.Chords.Count; i++)
        {
            var symbol = progression.Chords[i];
            var y = firstY + (i * RowHeight);
            var width = NodeWidth(symbol);
            var chord = parsed[i];

            string? note = null;
            if (chord is null) { note = "can't parse"; }
            else if (NeoRiemannian.TriadCore(chord) is null) { note = "not major/minor"; }
            chords.Add(new PlrChordNode(symbol, chordX, y, width, note));

            var path = i < paths.Count ? paths[i] : null;
            var stepOp = path is { IsSingleOp: true } ? path.Word : null;

            if (chord is not null && note is null)
            {
                for (var k = 0; k < FanOrder.Length; k++)
                {
                    var op = FanOrder[k];
                    var result = NeoRiemannian.Apply(chord, op)!;
                    var ny = y + ((k - 1) * NeighborSpread);
                    neighbors.Add(new PlrNeighborNode(
                        i, op, result, neighborX, ny,
                        EdgeFromX: chordX + (width / 2), EdgeFromY: y,
                        EdgeToX: neighborX - (NeighborWidth / 2), EdgeToY: ny,
                        IsNextChord: op == stepOp));
                }
            }

            if (i + 1 < progression.Chords.Count)
            {
                steps.Add(new PlrStepEdge(i, chordX, y + (NodeHeight / 2), y + RowHeight - (NodeHeight / 2), stepOp, path));
            }
        }

        var lastY = firstY + (Math.Max(1, progression.Chords.Count) - 1) * RowHeight;
        var legendY = lastY + NeighborSpread + (NodeHeight / 2) + LegendTopGap + LegendLineHeight;
        var graphWidth = (int)Math.Ceiling(neighborX + (NeighborWidth / 2) + Margin);
        var height = (int)Math.Ceiling(legendY + (2 * LegendLineHeight) + Margin);
        return new PlrGraphModel(progression.Name, target ?? ProgressionViewTarget.ForProgression(progression.Slug), Math.Max(MinWidth, graphWidth), height, legendY, chords, steps, neighbors);
    }
}

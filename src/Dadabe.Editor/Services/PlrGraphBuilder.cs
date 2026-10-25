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

    /// <summary>
    /// The text drawn in a chord's node: the symbol, plus the triad inference
    /// read out of it (<c>D5/A → D</c>).
    /// </summary>
    public static string NodeLabel(string symbol, string? inferredTriad) =>
        inferredTriad is null ? symbol : $"{symbol} → {inferredTriad}";

    /// <summary>False for "false", "off", "no" or "0" (any case); inference is on otherwise, including when unset.</summary>
    public static bool InferEnabled(string? value) =>
        value?.Trim().ToLowerInvariant() is not ("false" or "off" or "no" or "0");

    /// <param name="keyText">A key picked on the page; overrides <paramref name="songKey"/>. Ignored, and flagged, when it doesn't parse.</param>
    /// <param name="songKey">The song's own key text ("F minor") when the chords are a song section.</param>
    /// <param name="infer">Triad inference (D62) for chords without a major/minor triad; off reverts to skipping them.</param>
    public static PlrGraphModel Build(
        ProgressionModel progression, ChordParser parser, ChordGrammar grammar, ProgressionViewTarget? target = null,
        string? keyText = null, string? songKey = null, bool infer = true)
    {
        ArgumentNullException.ThrowIfNull(progression);
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentNullException.ThrowIfNull(grammar);

        var parsed = progression.Chords
            .Select(c => parser.TryParse(c, out var chord, out _) ? chord : null)
            .ToList();

        // A picked key wins over the song's; a bad one falls back rather than failing the page.
        (int RootPc, bool IsMinor)? key = null;
        string? keyOverride = null;
        var keyInvalid = false;
        var keySource = "picked";
        if (!string.IsNullOrWhiteSpace(keyText))
        {
            if (ModalInterchange.TryParseKeyName(keyText, out var picked))
            {
                key = picked;
                keyOverride = KeyName(picked);
            }
            else { keyInvalid = true; }
        }
        if (key is null && ModalInterchange.TryParseKeyName(songKey, out var fromSong))
        {
            key = fromSong;
            keySource = "song key";
        }

        // D62: each chord's triad is its own core, or one inferred from the context.
        // With inference off, chords without a major/minor core get none, as before.
        var inference = infer ? new TriadInference(grammar).Infer(parsed, key) : null;
        var triads = parsed
            .Select((c, i) => c is null ? null : inference is null ? NeoRiemannian.TriadCore(c) : inference.Readings[i]!.Triad)
            .ToList();
        var inferred = parsed
            .Select((_, i) => inference?.Readings[i] is { Kind: TriadReadingKind.Inferred, Triad: { } t } ? t.ToSymbol() : null)
            .ToList();
        var labels = progression.Chords.Select((s, i) => NodeLabel(s, inferred[i])).ToList();

        // D48: every step is labeled with its shortest P/L/R word, not just single ops.
        var paths = triads.Zip(triads.Skip(1), (a, b) => a is not null && b is not null ? NeoRiemannian.PathBetween(a, b) : null).ToList();

        // One shared chord column, centered on the widest label, so every
        // step arrow is a straight vertical line.
        var widest = labels.Select(NodeWidth).DefaultIfEmpty(NodeWidth("")).Max();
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
            var width = NodeWidth(labels[i]);
            var triad = triads[i];
            var reading = inference?.Readings[i];

            string? note = null;
            if (parsed[i] is null) { note = "can't parse"; }
            else if (reading is { Kind: TriadReadingKind.Ambiguous }) { note = "major or minor? not enough context"; }
            else if (triad is null) { note = "not major/minor"; }
            chords.Add(new PlrChordNode(symbol, chordX, y, width, note, inferred[i], Detail(reading)));

            var path = i < paths.Count ? paths[i] : null;
            var stepOp = path is { IsSingleOp: true } ? path.Word : null;

            if (triad is not null)
            {
                for (var k = 0; k < FanOrder.Length; k++)
                {
                    var op = FanOrder[k];
                    var result = NeoRiemannian.Apply(triad, op)!;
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
        var inferenceModel = new PlrInferenceModel(
            infer, keyOverride, keyInvalid, string.IsNullOrWhiteSpace(songKey) ? null : songKey.Trim(),
            inference is null ? string.Empty : KeyContext(inference.Key, keySource),
            inference is null ? [] : Rows(inference));
        return new PlrGraphModel(progression.Name, target ?? ProgressionViewTarget.ForProgression(progression.Slug), Math.Max(MinWidth, graphWidth), height, legendY, chords, steps, neighbors, inferenceModel);
    }

    private static string KeyName((int RootPc, bool IsMinor) key) =>
        new ModalGrid(key, [], []).KeyName;

    private static string KeyContext(TriadKeyContext context, string source) => context switch
    {
        { IsGiven: true } => $"{context.Names[0]} ({source})",
        { Keys.Count: 0 } => "none",
        { Keys.Count: 1 } => $"{context.Names[0]} (inferred from the chords)",
        _ => $"inferred from the chords; {context.Keys.Count} keys fit equally well ({string.Join(", ", context.Names)})",
    };

    /// <summary>The chords inference had to decide: the ones with no third, decided or not.</summary>
    private static List<PlrInferenceRow> Rows(TriadInferenceResult inference) =>
        [.. inference.Readings
            .Select((r, i) => (Reading: r, Index: i))
            .Where(x => x.Reading is { Kind: TriadReadingKind.Inferred or TriadReadingKind.Ambiguous })
            .Select(x =>
            {
                var r = x.Reading!;
                var a = r.Analysis;
                var analysis = $"root {a.Root} · {a.QualityName} · pitch content {string.Join(" ", a.PitchContent)}"
                    + (a.Bass is { } bass ? $" · bass {bass}" : string.Empty) + " · no third";
                var candidates = r.Candidates
                    .Select(c => new PlrCandidateRow(
                        c.Triad.ToSymbol(), c.Score,
                        c.Evidence.Count == 0 ? [$"nothing in the context supports {c.Third}"] : [.. c.Evidence.Select(e => $"{e.Description} (+{e.Weight:0.##})")],
                        Chosen: r.Triad is { } t && t == c.Triad))
                    .ToList();
                return new PlrInferenceRow(x.Index, r.Chord.ToSymbol(), r.Triad?.ToSymbol(), analysis, candidates, r.Retained.IsEmpty ? null : r.Retained.Describe());
            })];

    /// <summary>Tooltip for a chord node whose triad inference had to decide.</summary>
    private static string? Detail(TriadReading? reading) => reading switch
    {
        { Kind: TriadReadingKind.Inferred, Triad: { } triad } =>
            $"Read as {triad.ToSymbol()}: {reading.Rationale()}."
            + (reading.Retained.IsEmpty ? string.Empty : $" Kept beside the triad: {reading.Retained.Describe()}."),
        { Kind: TriadReadingKind.Ambiguous } =>
            $"No third, and the context doesn't favor {reading.Candidates[0].Triad.ToSymbol()} or {reading.Candidates[1].Triad.ToSymbol()}: {reading.Rationale()}.",
        _ => null,
    };
}

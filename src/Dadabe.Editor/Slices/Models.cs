using Dadabe.Core.Transform;
using Dadabe.Editor.Services;

namespace Dadabe.Editor.Slices;

public sealed record DashboardModel(
    int ProgressionCount,
    int PredictionCount,
    int TuningCount,
    int ReferenceCount);

public sealed record PredictionsIndexModel(
    IReadOnlyList<PredictionModel> Predictions);

public sealed record PredictionFormModel(
    PredictionModel? Prediction,
    IReadOnlyList<ProgressionModel> Progressions);

public sealed record PredictionResultModel(
    string Chord,
    IReadOnlyList<PredictionCandidate> Results,
    string? Error,
    string? ContextName = null,
    IReadOnlyList<string>? AvailableTunings = null,
    IReadOnlyList<string>? ContextChords = null)
{
    public static PredictionResultModel FromError(string chord, string error) =>
        new(chord, [], error);
}

public sealed record VoicingFragmentModel(
    string Chord,
    string TuningName,
    IReadOnlyList<VoicingFragmentRow> Voicings,
    string? Error);

public sealed record VoicingFragmentRow(
    string AsciiNotation,
    string Structure,
    int ComfortPct,
    string InversionLabel);

public sealed record PredictionCandidate(string Chord, double Score, string? Reason = null);

public sealed record ReferenceIndexModel(
    string Tab,
    IReadOnlyList<CadenceModel> Cadences,
    IReadOnlyList<ModeModel> Modes,
    IReadOnlyList<ScaleModel> Scales,
    string? VoicingCategoriesJson);

public sealed record VoicingsIndexModel(
    IReadOnlyList<string> EmbeddedTunings,
    IReadOnlyList<TuningModel> SavedTunings,
    string? PrefillChord = null);

/// <param name="Notice">
/// Non-fatal message shown above the results — the request was valid but
/// produced nothing, e.g. a slash chord whose bass is unplayable on this
/// tuning. Distinct from <paramref name="Error"/>, which means the request
/// itself was rejected.
/// </param>
/// <param name="TuningValue">
/// The raw tuning the search ran with (catalog name or comma spec), as opposed
/// to the display label in <paramref name="TuningName"/>. Result cards stack,
/// so the "next chords" drill-down embeds this rather than re-reading the form,
/// which may have moved on to a different tuning.
/// </param>
public sealed record VoicingResultModel(
    string Chord,
    string TuningName,
    int TotalCount,
    IReadOnlyList<VoicingRow> Voicings,
    IReadOnlyList<NextChordEntry> NextChords,
    string? Error,
    string? Notice = null,
    string? TuningValue = null)
{
    public static VoicingResultModel FromError(string chord, string tuning, string error) =>
        new(chord, tuning, 0, [], [], error);
}

public sealed record VoicingRow(
    int Index,
    string Structure,
    int ComfortPct,
    string AsciiNotation,
    string Notes,
    string Intervals,
    ChordDiagram Diagram,
    string InversionLabel);

public sealed record ChordDiagram(
    IReadOnlyList<ChordDiagramString> Strings,
    int StartFret,
    int NumFrets);

public sealed record ChordDiagramString(
    string Name,
    bool Muted,
    bool Open,
    int? FrettedAt);

public sealed record NextChordEntry(string Symbol, double Probability);

public sealed record VoiceLeadIndexModel(
    IReadOnlyList<string> EmbeddedTunings,
    IReadOnlyList<TuningModel> SavedTunings);

public sealed record VoiceLeadResultModel(
    string Chords,
    string TuningName,
    IReadOnlyList<VoiceLeadSolutionRow> Solutions,
    string? Error,
    int StringCount = 6,
    string? SongSlug = null,
    string? SectionId = null)
{
    public static VoiceLeadResultModel FromError(string chords, string tuning, string error) =>
        new(chords, tuning, [], error);
}

public sealed record VoiceLeadSolutionRow(
    int SolutionNumber,
    int TotalDistance,
    IReadOnlyList<VoiceLeadStepRow> Steps);

public sealed record VoiceLeadStepRow(
    string Chord,
    string AsciiNotation,
    string Structure,
    int ComfortPct,
    int? TransitionDistance,
    IReadOnlyList<VoiceMoveRow>? Moves = null,
    ChordDiagram? Diagram = null,
    int Beats = SongModel.DefaultBeatsPerBar,
    IReadOnlyList<VoiceLeadPositionRow>? Positions = null);

/// <summary>Raw fret positions behind a step's voicing — carried so the result can be applied back to a song section (D57 bug #6).</summary>
public sealed record VoiceLeadPositionRow(int String, int? Fret, bool Muted, bool Open);

/// <summary>Per-string transition detail (v0.5.2 §10) — "only the B string moves, 2 frets".</summary>
public sealed record VoiceMoveRow(int String, int? FromFret, int? ToFret, int Distance);

public sealed record SongsFormModel(
    SongModel? Song,
    IReadOnlyList<string> EmbeddedTunings,
    IReadOnlyList<TuningModel> SavedTunings);

public sealed record SongDetailModel(
    SongModel Song,
    string? KeyDisplay,
    IReadOnlyList<SectionViewModel> Sections,
    IReadOnlyList<ProgressionModel> SavedProgressions,
    string? Error = null);

public sealed record SectionViewModel(
    SongSection Section,
    IReadOnlyList<SlotViewModel> Slots,
    string? PositionRange,
    string? HardestChordLabel,
    int PinnedCount,
    IReadOnlyList<NextChordEntry> Predictions);

public sealed record SlotViewModel(
    int Index,
    SongSlot Slot,
    ChordDiagram? Diagram,
    bool Stale);

public sealed record SongChartModel(
    SongModel Song,
    string? KeyDisplay,
    IReadOnlyList<SectionViewModel> Sections);

/// <param name="Progression">The chords to transform — a saved progression, or a song section's chords wrapped as one.</param>
public sealed record TransformPanelModel(ProgressionModel Progression, ProgressionViewTarget Target);

public sealed record TransformResultViewModel(
    ProgressionViewTarget Target,
    IReadOnlyList<DiffChordRow> Diff,
    string? KeyBefore,
    string? KeyAfter,
    PlayabilityViewModel? Playability,
    IReadOnlyList<TransformNoteRow> Notes,
    IReadOnlyList<(string Type, string ParamsRaw)> Chain,
    string? Error);

public sealed record DiffChordRow(int Index, string Original, string Result, bool Changed);

public sealed record TransformNoteRow(int? Index, string Kind, string Message);

public sealed record PlayabilityViewModel(int WorstComfortPct, int TotalDistance, int MinFret, int MaxFret, IReadOnlyList<string> Unplayable);

public sealed record TransformExploreModel(
    ProgressionViewTarget Target,
    IReadOnlyList<TransformExploreRow> Results);

public sealed record TransformExploreRow(
    string Type, string DisplayName, IReadOnlyList<string> Chords,
    PlayabilityViewModel? Playability, int NoteCount);

/// <summary>
/// A progression's PLR neighborhood laid out for an inline SVG (D48). All
/// coordinates are absolute pixels within a <see cref="Width"/> × <see cref="Height"/>
/// viewBox; node positions are centers. The progression runs top to bottom.
/// </summary>
public sealed record PlrGraphModel(
    string ProgressionName,
    ProgressionViewTarget Target,
    int Width,
    int Height,
    double LegendY,
    IReadOnlyList<PlrChordNode> Chords,
    IReadOnlyList<PlrStepEdge> Steps,
    IReadOnlyList<PlrNeighborNode> Neighbors,
    PlrInferenceModel Inference);

/// <summary>
/// One chord of the progression. <see cref="Note"/> explains why it has no
/// neighbors, when it has none. <see cref="InferredTriad"/> is the triad
/// inference (D62) read out of a chord with no third, which its neighbors and
/// steps act on; <see cref="Detail"/> is the node's tooltip.
/// </summary>
public sealed record PlrChordNode(string Symbol, double X, double Y, double Width, string? Note, string? InferredTriad = null, string? Detail = null);

/// <summary>
/// Triad inference (D62) settings and results for the PLR page.
/// <see cref="KeyOverride"/> is the key picked on the page (in the key
/// picker's text form), <see cref="SongKey"/> the song's own key text when the
/// view is of a song section, and <see cref="KeyContext"/> says which key the
/// inference used and where it came from. <see cref="Rows"/> lists the chords
/// that needed inference, decided or not.
/// </summary>
public sealed record PlrInferenceModel(
    bool Enabled,
    string? KeyOverride,
    bool KeyInvalid,
    string? SongKey,
    string KeyContext,
    IReadOnlyList<PlrInferenceRow> Rows);

/// <summary>
/// One chord inference looked at. <see cref="Triad"/> is null when the context
/// didn't decide; <see cref="Analysis"/> is the chord as written (root, quality,
/// pitch content, bass) and <see cref="Retained"/> what it keeps beside the triad.
/// </summary>
public sealed record PlrInferenceRow(
    int Index, string Symbol, string? Triad, string Analysis,
    IReadOnlyList<PlrCandidateRow> Candidates, string? Retained);

/// <summary>One candidate triad with its score and the evidence for it.</summary>
public sealed record PlrCandidateRow(string Triad, double Score, IReadOnlyList<string> Evidence, bool Chosen);

/// <summary>
/// Downward arrow from chord <see cref="From"/> to the next. <see cref="Path"/>
/// is the shortest P/L/R word between them (null when either has no
/// major/minor core); <see cref="Op"/> is set when that word is a single P, L or R.
/// </summary>
public sealed record PlrStepEdge(int From, double X, double Y1, double Y2, string? Op, PlrPath? Path);

/// <summary>
/// The result of applying <see cref="Op"/> to chord <see cref="ChordIndex"/>,
/// joined to it by an edge from the chord's right side to the neighbor's left.
/// <see cref="IsNextChord"/> marks the neighbor the progression actually moves to.
/// </summary>
public sealed record PlrNeighborNode(
    int ChordIndex, string Op, string Symbol, double X, double Y,
    double EdgeFromX, double EdgeFromY, double EdgeToX, double EdgeToY, bool IsNextChord);

/// <summary>
/// A progression's modal-interchange grid page (D47). <see cref="Grid"/> is
/// null when no key could be inferred and none was given; <see cref="KeyOverride"/>
/// is the key the user picked, if any, and <see cref="KeyInvalid"/> flags key
/// text that didn't parse (the inferred key is used instead).
/// </summary>
public sealed record ModalGridPageModel(
    string ProgressionName,
    ProgressionViewTarget Target,
    IReadOnlyList<ModalColumnModel> Columns,
    ModalGrid? Grid,
    string? KeyOverride,
    bool KeyInvalid);

/// <summary>
/// One chord's column. <see cref="GridIndex"/> is its index into the grid's
/// cells (null when it didn't parse); <see cref="Numeral"/> is its scale
/// degree in the key as a roman numeral, lowercase for minor, "—" out of key.
/// </summary>
public sealed record ModalColumnModel(string Symbol, int? GridIndex, string Numeral, string? Note);

/// <summary>
/// A progression drawn as a path on the Tonnetz (D48). Coordinates are
/// absolute pixels within a <see cref="Width"/> × <see cref="Height"/> viewBox;
/// both are 0 when no chord has a major/minor triad core. <see cref="Chords"/>
/// lists every chord, with a note on those left off the lattice.
/// </summary>
public sealed record TonnetzModel(
    string ProgressionName,
    ProgressionViewTarget Target,
    int Width,
    int Height,
    IReadOnlyList<TonnetzPoint> Points,
    IReadOnlyList<TonnetzEdge> Edges,
    IReadOnlyList<TonnetzTriangle> Triangles,
    IReadOnlyList<TonnetzSegment> Segments,
    IReadOnlyList<TonnetzChord> Chords);

/// <summary>A lattice point and the pitch class it holds.</summary>
public sealed record TonnetzPoint(double X, double Y, string Name);

/// <summary>A lattice edge: a fifth, major third or minor third between two points.</summary>
public sealed record TonnetzEdge(double X1, double Y1, double X2, double Y2);

/// <summary>
/// A triad the progression visits, as an SVG <c>points</c> list. <see cref="Steps"/>
/// are the 0-based chord indices that land on it (more than one when it is revisited).
/// </summary>
public sealed record TonnetzTriangle(string Triad, bool IsMinor, string SvgPoints, double Cx, double Cy, IReadOnlyList<int> Steps, string Title);

/// <summary>
/// The move from chord <see cref="From"/> to chord <see cref="To"/>, centroid to centroid.
/// <see cref="Word"/> is its shortest P/L/R path; <see cref="SkipsChords"/> marks a
/// move across chords that aren't on the lattice.
/// </summary>
public sealed record TonnetzSegment(int From, int To, double X1, double Y1, double X2, double Y2, string? Word, bool SkipsChords);

/// <summary>One chord of the progression; <see cref="Note"/> says why it isn't on the lattice, when it isn't.</summary>
public sealed record TonnetzChord(string Symbol, string? Note);

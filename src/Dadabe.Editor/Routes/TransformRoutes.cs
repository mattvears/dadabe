using System.Net;
using Dadabe.Core;
using Dadabe.Core.Chord;
using Dadabe.Core.Transform;
using Dadabe.Editor.Services;
using Dadabe.Editor.Slices;
using Dadabe.Fretboard;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Dadabe.Editor.Routes;

/// <summary>
/// The transform panel (v0.5.2 §7): chain builder, diff preview, playability
/// and key annotations, apply-all "Explore", and save/replace actions with
/// <see cref="DerivedFrom"/> provenance.
/// </summary>
public static class TransformRoutes
{
    public static void MapTransformRoutes(this WebApplication app)
    {
        MapTransformEndpoints(app.MapGroup("/api/progressions/{slug}/transform"), ResolveProgression);
        MapTransformEndpoints(app.MapGroup("/api/songs/{slug}/sections/{id}/transform"), ResolveSection);
    }

    /// <summary>
    /// What a transform group operates on: the chords (as a progression),
    /// where its endpoints live, how "Replace" writes the result back, and the
    /// hidden element that re-renders the page behind the dialog afterwards.
    /// </summary>
    private sealed record TransformSource(
        ProgressionModel Progression,
        ProgressionViewTarget Target,
        Func<List<string>, DerivedFrom?, (bool Ok, string Error)> Replace,
        string RefreshFragment);

    private static TransformSource? ResolveProgression(HttpContext ctx)
    {
        var progressions = ctx.RequestServices.GetRequiredService<ProgressionService>();
        var slug = (string)ctx.Request.RouteValues["slug"]!;
        var progression = progressions.Get(slug);
        if (progression is null) { return null; }
        return new TransformSource(
            progression,
            ProgressionViewTarget.ForProgression(slug),
            (chords, derivedFrom) => progressions.Update(progression.Slug, progression.Name, chords, progression.Tempo, derivedFrom),
            """<div hx-get="/progressions" hx-select="#progression-list" hx-target="#progression-list" hx-swap="innerHTML" hx-trigger="load" style="display:none"></div>""");
    }

    /// <summary>
    /// A song section transformed in place, without first saving it as a
    /// progression. Its chords become a transient <see cref="ProgressionModel"/>
    /// (never persisted); "Replace" rewrites the section's slots via
    /// <see cref="SongService.ReplaceSectionChords"/>.
    /// </summary>
    private static TransformSource? ResolveSection(HttpContext ctx)
    {
        var songs = ctx.RequestServices.GetRequiredService<SongService>();
        var slug = (string)ctx.Request.RouteValues["slug"]!;
        var id = (string)ctx.Request.RouteValues["id"]!;
        var (song, section) = songs.FindSection(slug, id);
        if (song is null || section is null) { return null; }
        return new TransformSource(
            SongService.SectionAsProgression(song, section),
            ProgressionViewTarget.ForSection(slug, id, song.Name),
            (chords, _) => songs.ReplaceSectionChords(slug, id, chords),
            $"""<div hx-get="/songs/{slug}" hx-select="#song-detail-body" hx-target="#song-detail-body" hx-swap="outerHTML" hx-trigger="load" style="display:none"></div>""");
    }

    private static void MapTransformEndpoints(RouteGroupBuilder group, Func<HttpContext, TransformSource?> resolve)
    {
        group.MapGet("", (HttpContext ctx) =>
            resolve(ctx) is { } source
                ? Results.RazorSlice<TransformPanel, TransformPanelModel>(new TransformPanelModel(source.Progression, source.Target))
                : Results.NotFound());

        group.MapPost("/apply", async (HttpContext ctx,
            [FromServices] Catalogs catalogs, [FromServices] ChordParser parser, [FromServices] ChordExpander expander) =>
        {
            if (resolve(ctx) is not { } source) { return Results.NotFound(); }

            var form = await ctx.Request.ReadFormAsync();
            var chainInputs = ReadChainInputs(form);
            var options = BuildRequestOptions(form);
            var model = RunTransform(source, chainInputs, form["tuning"].ToString(), form["tuningName"].ToString(),
                catalogs, parser, expander, options);
            return Results.RazorSlice<Dadabe.Editor.Slices.TransformResult, TransformResultViewModel>(model);
        });

        group.MapPost("/explore", async (HttpContext ctx,
            [FromServices] Catalogs catalogs, [FromServices] ChordParser parser, [FromServices] ChordExpander expander) =>
        {
            if (resolve(ctx) is not { } source) { return Results.NotFound(); }

            var form = await ctx.Request.ReadFormAsync();
            var model = RunExplore(source, form["tuning"].ToString(), form["tuningName"].ToString(), catalogs, parser, expander);
            return Results.RazorSlice<TransformExplore, TransformExploreModel>(model);
        });

        group.MapPost("/save", async (HttpContext ctx,
            [FromServices] ProgressionService progressions, [FromServices] Catalogs catalogs, [FromServices] ChordParser parser) =>
        {
            if (resolve(ctx) is not { } source) { return Results.NotFound(); }

            var form = await ctx.Request.ReadFormAsync();
            var name = form["name"].ToString();
            var (ok, error, chords, derivedFrom) = ApplyChainForCommit(source, ReadChainInputs(form), catalogs, parser, BuildRequestOptions(form));
            if (!ok) { return ErrorFragment(error!); }

            // Saving leaves a section untouched, so only the progressions list needs a refresh.
            var (createOk, createError) = progressions.Create(name, chords!, source.Progression.Tempo, derivedFrom);
            return createOk
                ? SuccessFragment($"Saved as '{name}'.", source.Target.IsSection ? "" : source.RefreshFragment)
                : ErrorFragment(createError);
        });

        group.MapPost("/replace", async (HttpContext ctx, [FromServices] Catalogs catalogs, [FromServices] ChordParser parser) =>
        {
            if (resolve(ctx) is not { } source) { return Results.NotFound(); }

            var form = await ctx.Request.ReadFormAsync();
            var (ok, error, chords, derivedFrom) = ApplyChainForCommit(source, ReadChainInputs(form), catalogs, parser, BuildRequestOptions(form));
            if (!ok) { return ErrorFragment(error!); }

            var (replaceOk, replaceError) = source.Replace(chords!, derivedFrom);
            return replaceOk ? SuccessFragment($"Replaced '{source.Progression.Name}'.", source.RefreshFragment) : ErrorFragment(replaceError);
        });
    }

    // ── helpers ──

    private static List<(string Type, string ParamsRaw)> ReadChainInputs(IFormCollection form)
    {
        var types = form["type"];
        var paramsRaw = form["paramsRaw"];
        var result = new List<(string, string)>();
        for (var i = 0; i < types.Count; i++)
        {
            var type = types[i]?.Trim();
            if (string.IsNullOrWhiteSpace(type)) { continue; }
            result.Add((type, i < paramsRaw.Count ? paramsRaw[i] ?? string.Empty : string.Empty));
        }
        return result;
    }

    private static Dictionary<string, object> ParseParams(string raw)
    {
        var dict = new Dictionary<string, object>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(raw)) { return dict; }
        foreach (var pair in raw.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            if (eq < 0) { throw new FormatException($"Malformed parameter '{pair}' — expected key=value."); }
            dict[pair[..eq]] = pair[(eq + 1)..];
        }
        return dict;
    }

    /// <summary>Builds the D54/D46 request-wide options from the transform panel's strictness select and key-override input, shared by every key-aware transform.</summary>
    private static TransformRequestOptions BuildRequestOptions(IFormCollection form)
    {
        var strictness = string.Equals(form["strictness"].ToString(), "strict", StringComparison.OrdinalIgnoreCase)
            ? Strictness.Strict
            : Strictness.Loose;

        (int RootPc, bool IsMinor)? keyOverride = null;
        var keyText = form["keyOverride"].ToString().Trim();
        if (!string.IsNullOrEmpty(keyText))
        {
            var isMinor = keyText.Length > 1 && keyText.EndsWith('m');
            var noteText = isMinor ? keyText[..^1] : keyText;
            if (Note.TryParse(noteText, out var note)) { keyOverride = (note.PitchClass.Value, isMinor); }
        }

        return new TransformRequestOptions(strictness, keyOverride);
    }

    private static TransformResultViewModel RunTransform(
        TransformSource source, List<(string Type, string ParamsRaw)> chainInputs,
        string tuningName, string tuningLabel, Catalogs catalogs, ChordParser parser, ChordExpander expander,
        TransformRequestOptions options)
    {
        var progression = source.Progression;
        if (chainInputs.Count == 0)
        {
            return new TransformResultViewModel(source.Target, [], null, null, null, [], chainInputs, "Add at least one transform step.");
        }

        var catalog = TransformCatalog.CreateDefault(catalogs.ChordGrammar);
        Dadabe.Core.Transform.TransformResult result;
        try
        {
            var steps = chainInputs.Select(c => new TransformStep(c.Type, ParseParams(c.ParamsRaw))).ToList();
            result = TransformChain.Apply(catalog, parser, progression.Chords, steps, options);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or KeyNotFoundException)
        {
            return new TransformResultViewModel(source.Target, [], null, null, null, [], chainInputs, ex.Message);
        }

        var diff = new List<DiffChordRow>();
        var maxLen = Math.Max(progression.Chords.Count, result.Chords.Count);
        for (var i = 0; i < maxLen; i++)
        {
            var original = i < progression.Chords.Count ? progression.Chords[i] : "";
            var transformed = i < result.Chords.Count ? result.Chords[i] : "";
            diff.Add(new DiffChordRow(i, original, transformed, !string.Equals(original, transformed, StringComparison.Ordinal)));
        }

        var keyBefore = KeyDisplay(progression.Chords, parser, expander);
        var keyAfter = KeyDisplay(result.Chords, parser, expander);
        var playability = TryScorePlayability(result.Chords, tuningName, tuningLabel, catalogs, parser, expander);
        var notes = result.Notes.Select(n => new TransformNoteRow(n.Index, n.Kind, n.Message)).ToList();

        return new TransformResultViewModel(source.Target, diff, keyBefore, keyAfter, playability, notes, chainInputs, null);
    }

    private static TransformExploreModel RunExplore(
        TransformSource source, string tuningName, string tuningLabel,
        Catalogs catalogs, ChordParser parser, ChordExpander expander)
    {
        var catalog = TransformCatalog.CreateDefault(catalogs.ChordGrammar);
        var chords = source.Progression.Chords.Select(parser.Parse).ToArray();
        var rows = new List<TransformExploreRow>();

        foreach (var transform in catalog)
        {
            Dadabe.Core.Transform.TransformResult result;
            try { result = transform.Apply(chords, DefaultParamsForExplore(transform.Id)); }
            catch (Exception ex) when (ex is FormatException or ArgumentException) { continue; }

            var playability = TryScorePlayability(result.Chords, tuningName, tuningLabel, catalogs, parser, expander);
            rows.Add(new TransformExploreRow(transform.Id, transform.DisplayName, result.Chords, playability, result.Notes.Count));
        }

        var ranked = rows
            .OrderBy(r => r.Playability?.Unplayable.Count ?? 0)
            .ThenByDescending(r => r.Playability?.WorstComfortPct ?? 0)
            .ThenBy(r => r.Playability?.TotalDistance ?? int.MaxValue)
            .ToList();

        return new TransformExploreModel(source.Target, ranked);
    }

    /// <summary>
    /// Re-applies a chain for a commit action (save/replace), producing the final
    /// chord list plus provenance. Provenance is only recorded for a saved
    /// progression source: <see cref="DerivedFrom.SourceSlug"/> names a
    /// progression, and a song section isn't one.
    /// </summary>
    private static (bool Ok, string? Error, List<string>? Chords, DerivedFrom? DerivedFrom) ApplyChainForCommit(
        TransformSource source, List<(string Type, string ParamsRaw)> chainInputs, Catalogs catalogs, ChordParser parser,
        TransformRequestOptions options)
    {
        if (chainInputs.Count == 0) { return (false, "No transform chain to commit.", null, null); }

        var catalog = TransformCatalog.CreateDefault(catalogs.ChordGrammar);
        try
        {
            var steps = chainInputs.Select(c => new TransformStep(c.Type, ParseParams(c.ParamsRaw))).ToList();
            var result = TransformChain.Apply(catalog, parser, source.Progression.Chords, steps, options);
            var derivedFrom = source.Target.IsSection ? null : new DerivedFrom(
                source.Progression.Slug,
                steps.Select(s => new TransformStepDto(
                    s.Type, s.Params.ToDictionary(kv => kv.Key, kv => kv.Value?.ToString() ?? string.Empty, StringComparer.Ordinal))).ToList());
            return (true, null, result.Chords.ToList(), derivedFrom);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or KeyNotFoundException)
        {
            return (false, ex.Message, null, null);
        }
    }

    private static PlayabilityViewModel? TryScorePlayability(
        IReadOnlyList<string> chords, string tuningName, string tuningLabel,
        Catalogs catalogs, ChordParser parser, ChordExpander expander)
    {
        if (string.IsNullOrWhiteSpace(tuningName) || chords.Count == 0) { return null; }
        try
        {
            var tuning = VoicingRoutes.ResolveTuningPublic(catalogs, tuningName, tuningLabel);
            var score = PlayabilityRanking.Score(
                chords, tuning, HandModel.Default, SearchParams.Default, catalogs.VoicingCategories, parser, expander);
            return new PlayabilityViewModel(score.WorstComfortPct, score.TotalDistance, score.MinFret, score.MaxFret, score.Unplayable);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Key inference is display-only (D39) — nothing branches on it.</summary>
    private static string KeyDisplay(IReadOnlyList<string> chords, ChordParser parser, ChordExpander expander)
    {
        var specs = new List<ChordSpec>();
        foreach (var symbol in chords)
        {
            if (parser.TryParse(symbol, out var chord, out _)) { specs.Add(expander.Expand(chord)); }
        }
        var inferred = KeyInference.InferKey(specs);
        if (inferred is null) { return "no clear key centre"; }
        var note = Note.Spell(inferred.Value.RootPc, Letter.C);
        return $"{note} {(inferred.Value.IsMinor ? "minor" : "major")}";
    }

    /// <summary>Sensible defaults for transforms that require a parameter, so Explore can run the whole catalogue unattended.</summary>
    private static Dictionary<string, object> DefaultParamsForExplore(string id) => id switch
    {
        "transpose" => new() { ["interval"] = "M2" },
        "invert" => new() { ["axis"] = "C" },
        "quality-map" => new() { ["to"] = "m7" },
        "plr" => new() { ["op"] = "P" },
        "parallel-mode" => new() { ["mode"] = "mixolydian" },
        _ => new(),
    };

    /// <summary>Raw "k=v;k=v" params matching <see cref="DefaultParamsForExplore"/>, for the Explore row's "Use" button.</summary>
    internal static string DefaultParamsRawFor(string id) => id switch
    {
        "transpose" => "interval=M2",
        "invert" => "axis=C",
        "quality-map" => "to=m7",
        "plr" => "op=P",
        "parallel-mode" => "mode=mixolydian",
        _ => "",
    };

    private static IResult ErrorFragment(string? message) =>
        Results.Content($"""<p style="color:var(--wa-color-danger-600)">{WebUtility.HtmlEncode(message)}</p>""", "text/html");

    /// <param name="refresh">A hidden load-triggered element that re-renders what the commit changed, or empty.</param>
    private static IResult SuccessFragment(string message, string refresh) =>
        Results.Content(
            $"""<p style="color:var(--wa-color-success-600)">{WebUtility.HtmlEncode(message)}</p>""" + refresh,
            "text/html");
}

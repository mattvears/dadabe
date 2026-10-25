using Dadabe.Core.Chord;
using Dadabe.Editor.Services;
using Dadabe.Editor.Slices;
using Dadabe.Fretboard;
using Microsoft.AspNetCore.Mvc;

namespace Dadabe.Editor.Routes;

public static class ProgressionRoutes
{
    public static void MapProgressionRoutes(this WebApplication app)
    {
        app.MapGet("/progressions", (ProgressionService svc) =>
            Results.RazorSlice<ProgressionsIndex,
                IReadOnlyList<ProgressionModel>>(svc.ListAll()));

        app.MapGet("/api/progressions/new", () =>
            Results.RazorSlice<ProgressionsForm, ProgressionModel?>(null));

        app.MapGet("/api/progressions/{slug}/edit", (string slug, ProgressionService svc) =>
        {
            var model = svc.Get(slug);
            return model is null
                ? Results.NotFound()
                : Results.RazorSlice<ProgressionsForm, ProgressionModel?>(model);
        });

        app.MapGet("/progressions/{slug}/plr", (string slug, string? key, string? infer, ProgressionService svc, [FromServices] ChordParser parser, [FromServices] Catalogs catalogs) =>
        {
            var model = svc.Get(slug);
            return model is null
                ? Results.NotFound()
                : Results.RazorSlice<PlrGraph, PlrGraphModel>(PlrGraphBuilder.Build(
                    model, parser, catalogs.ChordGrammar, keyText: key, infer: PlrGraphBuilder.InferEnabled(infer)));
        });

        app.MapGet("/progressions/{slug}/modes", (string slug, string? key, ProgressionService svc, [FromServices] ChordParser parser, [FromServices] Catalogs catalogs) =>
        {
            var model = svc.Get(slug);
            return model is null
                ? Results.NotFound()
                : Results.RazorSlice<ModalGridPage, ModalGridPageModel>(ModalGridBuilder.Build(model, parser, catalogs.ChordGrammar, key));
        });

        app.MapGet("/progressions/{slug}/tonnetz", (string slug, ProgressionService svc, [FromServices] ChordParser parser) =>
        {
            var model = svc.Get(slug);
            return model is null
                ? Results.NotFound()
                : Results.RazorSlice<Tonnetz, TonnetzModel>(TonnetzBuilder.Build(model, parser));
        });

        // The same three views over a song section's chords, without saving it as a progression.
        // The song's key is the PLR page's default key context for triad inference (D62).
        app.MapGet("/songs/{slug}/sections/{id}/plr", (string slug, string id, string? key, string? infer, SongService songs, [FromServices] ChordParser parser, [FromServices] Catalogs catalogs) =>
            SectionView(songs, slug, id, (song, p, target) =>
                Results.RazorSlice<PlrGraph, PlrGraphModel>(PlrGraphBuilder.Build(
                    p, parser, catalogs.ChordGrammar, target, keyText: key, songKey: song.Key, infer: PlrGraphBuilder.InferEnabled(infer)))));

        app.MapGet("/songs/{slug}/sections/{id}/modes", (string slug, string id, string? key, SongService songs, [FromServices] ChordParser parser, [FromServices] Catalogs catalogs) =>
            SectionView(songs, slug, id, (p, target) =>
                Results.RazorSlice<ModalGridPage, ModalGridPageModel>(ModalGridBuilder.Build(p, parser, catalogs.ChordGrammar, key, target))));

        app.MapGet("/songs/{slug}/sections/{id}/tonnetz", (string slug, string id, SongService songs, [FromServices] ChordParser parser) =>
            SectionView(songs, slug, id, (p, target) =>
                Results.RazorSlice<Tonnetz, TonnetzModel>(TonnetzBuilder.Build(p, parser, target))));

        app.MapPost("/api/progressions", async (HttpRequest req, ProgressionService svc) =>
        {
            var form = await req.ReadFormAsync();
            var name = form["name"].ToString();
            var chords = form["chords"].Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!).ToList();
            var tempo = int.TryParse(form["tempo"], out var t) ? t : (int?)null;

            var (ok, error) = svc.Create(name, chords, tempo);
            if (!ok) return Results.BadRequest(error);

            return Results.RazorSlice<ProgressionsList,
                IReadOnlyList<ProgressionModel>>(svc.ListAll());
        });

        app.MapPut("/api/progressions/{slug}", async (string slug, HttpRequest req, ProgressionService svc) =>
        {
            var form = await req.ReadFormAsync();
            var name = form["name"].ToString();
            var chords = form["chords"].Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!).ToList();
            var tempo = int.TryParse(form["tempo"], out var t) ? t : (int?)null;
            var existing = svc.Get(slug);

            var (ok, error) = svc.Update(slug, name, chords, tempo, existing?.DerivedFrom);
            if (!ok) return Results.BadRequest(error);

            return Results.RazorSlice<ProgressionsList,
                IReadOnlyList<ProgressionModel>>(svc.ListAll());
        });

        app.MapDelete("/api/progressions/{slug}", (string slug, ProgressionService svc) =>
        {
            svc.Delete(slug);
            return Results.Ok();
        });
    }

    private static IResult SectionView(SongService songs, string slug, string id, Func<ProgressionModel, ProgressionViewTarget, IResult> render) =>
        SectionView(songs, slug, id, (_, p, target) => render(p, target));

    private static IResult SectionView(SongService songs, string slug, string id, Func<SongModel, ProgressionModel, ProgressionViewTarget, IResult> render)
    {
        var (song, section) = songs.FindSection(slug, id);
        return song is null || section is null
            ? Results.NotFound()
            : render(song, SongService.SectionAsProgression(song, section), ProgressionViewTarget.ForSection(slug, id, song.Name));
    }
}

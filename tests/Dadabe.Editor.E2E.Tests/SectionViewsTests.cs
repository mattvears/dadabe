namespace Dadabe.Editor.E2E.Tests;

/// <summary>
/// The progression-screen buttons (transform, PLR, modes, Tonnetz) on each
/// song section, working on the section's chords without saving them as a
/// progression first.
/// </summary>
public sealed class SectionViewsTests(EditorAppFixture app) : EditorPageTest(app)
{
    private async Task<(string Slug, string SectionId)> SeedAsync(string name, params string[] chords)
    {
        var slug = await TestData.CreateSongAsync(Http, name, "STANDARD");
        var sectionId = await TestData.AddSectionAsync(Http, slug, "verse");
        foreach (var chord in chords) { await TestData.AddSlotAsync(Http, slug, sectionId, chord); }
        return (slug, sectionId);
    }

    [Fact]
    public async Task Section_view_buttons_open_the_views_on_its_chords()
    {
        var (slug, id) = await SeedAsync("Section Views Song", "C", "F", "G", "Bb");
        var basePath = $"/songs/{slug}/sections/{id}";

        await GotoAsync($"/songs/{slug}");
        await Page.Locator($"[hx-get='{basePath}/modes']").ClickAsync();
        await Page.WaitForFunctionAsync($"() => location.pathname === '{basePath}/modes'");
        var grid = Page.Locator("#modes-page .modal-grid table");
        await grid.WaitForAsync();
        Assert.Equal(["C", "F", "Gm", "Bb"], await grid.Locator("tr[data-mode='mixolydian'] td.modal-cell").AllTextContentsAsync());

        // The nav links stay on the section, and the back button returns to the song.
        await Page.Locator($".progression-view-nav [hx-get='{basePath}/tonnetz']").ClickAsync();
        await Page.Locator("#tonnetz-page .tonnetz-graph svg").WaitForAsync();
        await Page.Locator($".progression-view-nav [hx-get='{basePath}/plr']").ClickAsync();
        await Page.Locator("#plr-page .plr-graph svg").WaitForAsync();
        await Page.Locator($".progression-view-nav [hx-get='/songs/{slug}']").ClickAsync();
        await Page.Locator("#song-detail-body").WaitForAsync();
    }

    [Fact]
    public async Task Transform_replace_rewrites_the_section_in_place()
    {
        var (slug, id) = await SeedAsync("Section Transform Song", "C", "Am");

        await GotoAsync($"/songs/{slug}");
        await Page.Locator($"[hx-get='/api/songs/{slug}/sections/{id}/transform']").ClickAsync();
        await Page.Locator("#transform-form").WaitForAsync();

        await Page.Locator("#chain-steps wa-select[name='type']").First.WaSetValueAsync("transpose");
        await Page.Locator("#chain-steps wa-input[name='paramsRaw']").First.WaSetValueAsync("interval=M2");
        await Page.Locator("#transform-form wa-button[type='submit']").ClickAsync();
        await Page.Locator("#transform-output table").WaitForAsync();

        Page.Dialog += (_, dialog) => _ = dialog.AcceptAsync();
        await Page.Locator("#transform-output wa-button:has-text('Replace')").ClickAsync();
        await Page.Locator("#song-detail-body tbody code", new() { HasText = "Bm" }).WaitForAsync();
        Assert.Equal(["D", "Bm"], await Page.Locator("#song-detail-body tbody code").AllTextContentsAsync());
    }
}

namespace Dadabe.Editor.E2E.Tests;

public sealed class ProgressionViewsTests(EditorAppFixture app) : EditorPageTest(app)
{
    [Fact]
    public async Task Modes_button_opens_a_grid_of_the_progression_in_every_mode()
    {
        var slug = await TestData.CreateProgressionAsync(Http, "Modes Grid Test", ["C", "F", "G", "Bb"]);

        await GotoAsync("/progressions");
        await Page.Locator($"[hx-get='/progressions/{slug}/modes']").ClickAsync();

        await Page.WaitForFunctionAsync($"() => location.pathname === '/progressions/{slug}/modes'");
        var grid = Page.Locator("#modes-page .modal-grid table");
        await grid.WaitForAsync();

        Assert.Equal(7, await grid.Locator("tbody tr").CountAsync());
        Assert.Equal(["C", "F", "Gm", "Bb"], await grid.Locator("tr[data-mode='mixolydian'] td.modal-cell").AllTextContentsAsync());
        // Bb is out of C major; dorian, mixolydian and aeolian all contain it.
        Assert.Equal(3, await grid.Locator("tbody tr td.modal-cell:nth-child(5).modal-cell--contains").CountAsync());
    }

    [Fact]
    public async Task Clicking_a_chord_in_the_modes_grid_shows_its_voicings_inline()
    {
        var slug = await TestData.CreateProgressionAsync(Http, "Modes Voicings Test", ["C", "F", "G"]);

        await GotoAsync($"/progressions/{slug}/modes");
        var panel = Page.Locator("#modal-voicings");

        // A transformed cell: mixolydian turns G into Gm.
        var cell = Page.Locator("tr[data-mode='mixolydian'] td.modal-cell").Nth(2);
        await cell.ClickAsync();
        await panel.Locator(".vf-header code", new() { HasText = "Gm" }).WaitForAsync();
        Assert.True(await panel.Locator(".vf-table tbody tr").CountAsync() > 0);
        Assert.Contains("chord-link--active", await cell.GetAttributeAsync("class"));

        // The progression's own chord, from the column header.
        await Page.Locator("thead .modal-col-chord", new() { HasText = "F" }).ClickAsync();
        await panel.Locator(".vf-header code", new() { HasText = "F" }).WaitForAsync();
        Assert.DoesNotContain("chord-link--active", await cell.GetAttributeAsync("class"));
    }

    [Fact]
    public async Task Picking_a_key_regrids_under_that_key()
    {
        var slug = await TestData.CreateProgressionAsync(Http, "Modes Key Test", ["Am", "Dm", "E"]);

        await GotoAsync($"/progressions/{slug}/modes");
        Assert.Equal("", await Page.Locator("#modal-key").InputValueAsync());
        await Page.Locator("#modal-key").SelectOptionAsync("Am");

        await Page.WaitForFunctionAsync("() => location.search === '?key=Am'");
        await Page.Locator("tr.modal-row--home[data-mode='aeolian']").WaitForAsync();
        Assert.Equal("Am", await Page.Locator("#modal-key").InputValueAsync());
    }

    [Fact]
    public async Task Tonnetz_button_opens_a_lattice_with_the_progression_as_a_path()
    {
        var slug = await TestData.CreateProgressionAsync(Http, "Tonnetz Test", ["C", "Am", "F", "Bdim", "Cmaj7"]);

        await GotoAsync("/progressions");
        await Page.Locator($"[hx-get='/progressions/{slug}/tonnetz']").ClickAsync();

        await Page.WaitForFunctionAsync($"() => location.pathname === '/progressions/{slug}/tonnetz'");
        var svg = Page.Locator("#tonnetz-page .tonnetz-graph svg");
        await svg.WaitForAsync();

        // C (visited twice), Am and F; Bdim is listed as off the lattice.
        Assert.Equal(["C", "Am", "F"], await svg.Locator(".tonnetz-triad-name").AllTextContentsAsync());
        Assert.Equal("1,5", await svg.Locator(".tonnetz-steps").First.TextContentAsync());
        Assert.Equal(3, await svg.Locator(".tonnetz-step").CountAsync());
        Assert.Contains("Bdim", await Page.Locator(".tonnetz-off").TextContentAsync());
    }

    [Fact]
    public async Task Each_view_links_to_the_others()
    {
        var slug = await TestData.CreateProgressionAsync(Http, "Views Nav Test", ["C", "Am"]);

        await GotoAsync($"/progressions/{slug}/plr");
        await Page.Locator($".progression-view-nav [hx-get='/progressions/{slug}/tonnetz']").ClickAsync();
        await Page.Locator("#tonnetz-page .tonnetz-graph svg").WaitForAsync();
        await Page.Locator($".progression-view-nav [hx-get='/progressions/{slug}/modes']").ClickAsync();
        await Page.Locator("#modes-page .modal-grid table").WaitForAsync();
    }
}

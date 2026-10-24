namespace Dadabe.Editor.E2E.Tests;

public sealed class PlrGraphTests(EditorAppFixture app) : EditorPageTest(app)
{
    [Fact]
    public async Task Plr_button_opens_a_page_with_an_svg_graph_of_each_chords_neighbors()
    {
        var slug = await TestData.CreateProgressionAsync(Http, "PLR Graph Test", ["C", "Am", "F", "Bdim"]);

        await GotoAsync("/progressions");
        await Page.Locator($"[hx-get='/progressions/{slug}/plr']").ClickAsync();

        await Page.WaitForFunctionAsync($"() => location.pathname === '/progressions/{slug}/plr'");
        var svg = Page.Locator("#plr-page .plr-graph svg");
        await svg.WaitForAsync();

        // C, Am and F each get L/R/P; Bdim has no major/minor core.
        Assert.Equal(4, await svg.Locator(".plr-chord").CountAsync());
        Assert.Equal(9, await svg.Locator(".plr-neighbor").CountAsync());
        Assert.Equal(1, await svg.Locator(".plr-chord--inert").CountAsync());

        // C -> Am is R and Am -> F is L, so both arrows are labeled and the
        // neighbors they land on are highlighted.
        var labels = await svg.Locator(".plr-step-label").AllTextContentsAsync();
        Assert.Equal(["R", "L"], labels);
        Assert.Equal(["Am", "F"], await svg.Locator(".plr-neighbor--next text").AllTextContentsAsync());
    }

    [Fact]
    public async Task Two_step_arrows_name_the_triad_they_pass_through()
    {
        var slug = await TestData.CreateProgressionAsync(Http, "PLR Via Test", ["Am", "F", "C", "G"]);

        await GotoAsync($"/progressions/{slug}/plr");

        var svg = Page.Locator("#plr-page .plr-graph svg");
        Assert.Equal(["L", "LR", "LR"], await svg.Locator(".plr-step-label").AllTextContentsAsync());
        Assert.Equal(["via Am", "via Em"], await svg.Locator(".plr-step-via").AllTextContentsAsync());
    }

    [Fact]
    public async Task Plr_page_loads_directly_by_url()
    {
        var slug = await TestData.CreateProgressionAsync(Http, "PLR Direct Test", ["C", "Am"]);

        await GotoAsync($"/progressions/{slug}/plr");

        Assert.Equal(2, await Page.Locator("#plr-page .plr-graph svg .plr-chord").CountAsync());
    }
}

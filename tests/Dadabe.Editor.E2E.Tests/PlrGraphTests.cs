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
    public async Task Power_chords_are_read_as_triads_and_the_pickers_change_the_reading()
    {
        var slug = await TestData.CreateProgressionAsync(Http, "PLR Inference Test", ["D5/A", "Bm", "G"]);

        await GotoAsync($"/progressions/{slug}/plr");
        var svg = Page.Locator("#plr-page .plr-graph svg");

        // Bm's F# makes D5/A a D chord; its neighbors and the inference panel follow.
        Assert.Equal([" → D"], await svg.Locator(".plr-inferred-as").AllTextContentsAsync());
        Assert.Equal(9, await svg.Locator(".plr-neighbor").CountAsync());
        await Page.Locator(".plr-inferences .plr-inference-triad", new() { HasText = "D" }).WaitForAsync();

        // The key of C outweighs Bm: D5/A becomes Dm.
        await Page.Locator("#plr-key").SelectOptionAsync("C");
        await Page.WaitForFunctionAsync("() => location.search.includes('key=C')");
        await svg.Locator(".plr-inferred-as", new() { HasText = "Dm" }).WaitForAsync();

        // Turning inference off keeps the picked key and drops D5/A's neighbors. Reload
        // first: right after a swap, htmx may not have wired up the new select yet.
        await GotoAsync($"/progressions/{slug}/plr?key=C");
        await Page.Locator("#plr-infer").SelectOptionAsync("off");
        await Page.WaitForFunctionAsync("() => location.search.includes('infer=off') && location.search.includes('key=C')");
        await Page.Locator("#plr-page .plr-chord--inert").WaitForAsync();
        Assert.Equal(0, await svg.Locator(".plr-inferred-as").CountAsync());
        Assert.Equal(6, await svg.Locator(".plr-neighbor").CountAsync());
    }

    [Fact]
    public async Task Plr_page_loads_directly_by_url()
    {
        var slug = await TestData.CreateProgressionAsync(Http, "PLR Direct Test", ["C", "Am"]);

        await GotoAsync($"/progressions/{slug}/plr");

        Assert.Equal(2, await Page.Locator("#plr-page .plr-graph svg .plr-chord").CountAsync());
    }
}

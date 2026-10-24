namespace Dadabe.Editor.E2E.Tests;

/// <summary>
/// Regression coverage for docs/v0.6.1/bugs.md #3 and #4, plus the
/// click-an-unpinned-chord-to-search-voicings quick-fill flow.
/// </summary>
public sealed class SongsTests(EditorAppFixture app) : EditorPageTest(app)
{
    private const string Tuning = "STANDARD";

    [Fact]
    public async Task Unpinning_a_slot_keeps_the_chord_but_clears_the_voicing()
    {
        var slug = await TestData.CreateSongAsync(Http, "Unpin Test Song", Tuning);
        var sectionId = await TestData.AddSectionAsync(Http, slug, "verse");
        await TestData.AddSlotAsync(Http, slug, sectionId, "Fm7");

        var (comfort, structure, positions) = await TestData.SearchFirstVoicingAsync(Http, "Fm7", Tuning);
        await TestData.PinVoicingAsync(Http, slug, sectionId, "Fm7", comfort, structure, positions);

        await GotoAsync($"/songs/{slug}");
        var row = Page.Locator("tbody tr", new() { HasText = "Fm7" }).First;
        var unpinButton = row.Locator("wa-button[hx-delete$='/voicing']");
        await unpinButton.WaitForAsync(); // only rendered when the slot has a pinned voicing

        await unpinButton.ClickAsync();

        var refreshedRow = Page.Locator("tbody tr", new() { HasText = "Fm7" }).First;
        await refreshedRow.Locator(".form-hint", new() { HasText = "unpinned" }).WaitForAsync();
        Assert.Equal(0, await row.Locator("wa-button[hx-delete$='/voicing']").CountAsync());
    }

    [Fact]
    public async Task Editing_a_slots_beats_saves_the_new_length()
    {
        var slug = await TestData.CreateSongAsync(Http, "Beats Edit Test Song", Tuning);
        var sectionId = await TestData.AddSectionAsync(Http, slug, "verse");
        await TestData.AddSlotAsync(Http, slug, sectionId, "C", beats: 4);

        await GotoAsync($"/songs/{slug}");
        var row = Page.Locator("tbody tr", new() { HasText = "C" }).First;
        await row.Locator(".form-hint", new() { HasText = "1 bar" }).WaitForAsync();

        await row.Locator("wa-input[name='beats']").WaSetValueAsync("6");

        // The section re-renders from the server, so this label proves the save.
        await Page.Locator("tbody tr .form-hint", new() { HasText = "6 beats" }).WaitForAsync();
        Assert.Matches(@"""beats"":\s*6",await Http.GetStringAsync($"/api/songs/{slug}/export"));
    }

    [Fact]
    public async Task Fill_unpinned_does_not_reject_an_existing_pin_under_different_search_filters()
    {
        var slug = await TestData.CreateSongAsync(Http, "Fill Unpinned Test Song", Tuning);
        var sectionId = await TestData.AddSectionAsync(Http, slug, "verse");

        // Pin Bm9 under the default options (spread category included, requireAllTones
        // on) via the Voicings-tab path - the original bug repro (docs/v0.6.1/bugs.md #4).
        var (comfort, structure, positions) = await TestData.SearchFirstVoicingAsync(Http, "Bm9", Tuning);
        await TestData.PinVoicingAsync(Http, slug, sectionId, "Bm9", comfort, structure, positions);
        // A second, still-unpinned Bm9 slot, added separately from the song page - this
        // combination (one pinned + one unpinned instance of the same chord) is what
        // triggered the false "different tuning or hand model" error.
        await TestData.AddSlotAsync(Http, slug, sectionId, "Bm9");

        await GotoAsync($"/songs/{slug}");
        await Page.Locator("wa-details:has-text('Voicing options')").WaOpenAsync();

        // Narrow the *currently selected* search filters so a fresh search under them
        // would very plausibly not include the already-pinned shape - this is exactly
        // the condition that used to produce the misleading error.
        await Page.Locator("#song-voicing-options wa-checkbox[name='cat_spread']").WaSetCheckedAsync(false);

        await Page.Locator("wa-button:has-text('Fill unpinned')").ClickAsync();
        await Page.WaitForSelectorAsync("#song-detail-body");

        var errorText = await Page.Locator("text=was pinned under a different tuning or hand model").CountAsync();
        Assert.Equal(0, errorText);
    }

    [Fact]
    public async Task Clicking_an_unpinned_chord_opens_voicings_with_song_and_section_active_and_search_run()
    {
        var slug = await TestData.CreateSongAsync(Http, "Quick Fill Test Song", Tuning);
        var sectionId = await TestData.AddSectionAsync(Http, slug, "verse");
        await TestData.AddSlotAsync(Http, slug, sectionId, "Gm7");

        await GotoAsync($"/songs/{slug}");
        await Page.Locator("code.chord-link", new() { HasText = "Gm7" }).ClickAsync();

        await Page.WaitForFunctionAsync("() => location.pathname === '/voicings'");
        await Page.Locator(".pin-btn").First.WaitForAsync();

        Assert.Equal("Gm7", await Page.Locator("wa-input[name='chord']").WaGetValueAsync());
        Assert.Equal(slug, await Page.Locator("#global-song-select").WaGetValueAsync());
        Assert.Equal(sectionId, await Page.Locator("#global-section-select").WaGetValueAsync());
        Assert.False(await Page.Locator(".pin-btn").First.WaIsDisabledAsync());
    }

    [Fact]
    public async Task Clicking_a_chord_in_a_song_created_after_page_load_still_activates_it()
    {
        // The header's song options load once per full page load. A song created
        // afterwards (SPA navigation, no reload) had no <wa-option> there, so
        // wa-select silently dropped the assigned value and nothing became active.
        await GotoAsync("/songs");
        var slug = await TestData.CreateSongAsync(Http, "Late Song", Tuning);
        var sectionId = await TestData.AddSectionAsync(Http, slug, "verse");
        await TestData.AddSlotAsync(Http, slug, sectionId, "Gm7");

        await Page.EvaluateAsync(
            "url => htmx.ajax('GET', url, { target: '#main-content', select: '#page-body', swap: 'innerHTML' })",
            $"/songs/{slug}");
        await Page.Locator("code.chord-link", new() { HasText = "Gm7" }).ClickAsync();

        await Page.WaitForFunctionAsync("() => location.pathname === '/voicings'");
        await Page.Locator(".pin-btn").First.WaitForAsync();

        Assert.Equal(slug, await Page.Locator("#global-song-select").WaGetValueAsync());
        Assert.Equal(sectionId, await Page.Locator("#global-section-select").WaGetValueAsync());
        Assert.False(await Page.Locator(".pin-btn").First.WaIsDisabledAsync());
    }
}

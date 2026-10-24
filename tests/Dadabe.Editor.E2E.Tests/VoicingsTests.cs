using Microsoft.Playwright;

namespace Dadabe.Editor.E2E.Tests;

/// <summary>Regression coverage for docs/v0.6.1/bugs.md #5 and #6, plus a basic search smoke test.</summary>
public sealed class VoicingsTests(EditorAppFixture app) : EditorPageTest(app)
{
    [Fact]
    public async Task Running_a_search_returns_rows_with_a_pin_button()
    {
        await GotoAsync("/voicings");
        await SetChordAndTuningAsync("Dm7", "STANDARD");
        await Page.Locator("wa-button:has-text('Run')").ClickAsync();

        var firstPin = Page.Locator(".pin-btn").First;
        await firstPin.WaitForAsync();
        Assert.True(await Page.Locator(".pin-btn").CountAsync() > 0);
    }

    [Fact]
    public async Task Require_all_tones_defaults_on_and_forces_require_root_checked_and_disabled()
    {
        await GotoAsync("/voicings");
        await Page.Locator("wa-details:has-text('Advanced options')").WaOpenAsync();

        var allTones = Page.Locator("#vo-voicing-options wa-checkbox[name='requireAllTones']");
        var root = Page.Locator("#vo-voicing-options wa-checkbox[name='requireRoot']");

        Assert.True(await allTones.WaIsCheckedAsync());
        Assert.True(await root.WaIsCheckedAsync());
        Assert.True(await root.WaIsDisabledAsync());

        await allTones.ClickAsync();
        Assert.False(await root.WaIsDisabledAsync());

        await allTones.ClickAsync();
        Assert.True(await root.WaIsCheckedAsync());
        Assert.True(await root.WaIsDisabledAsync());
    }

    [Fact]
    public async Task Pin_button_is_disabled_without_an_active_song_and_section()
    {
        var slug = await TestData.CreateSongAsync(Http, "Pin Button Test Song", tuning: "STANDARD");
        await TestData.AddSectionAsync(Http, slug, "verse");

        await GotoAsync("/voicings");
        await SetChordAndTuningAsync("C", "STANDARD");
        await Page.Locator("wa-button:has-text('Run')").ClickAsync();

        var firstPin = Page.Locator(".pin-btn").First;
        await firstPin.WaitForAsync();
        Assert.True(await firstPin.WaIsDisabledAsync());

        await SelectActiveSongAsync(slug);
        await Page.WaitForFunctionAsync(
            "() => !document.querySelector('.pin-btn').disabled", null, new() { Timeout = 10_000 });
        Assert.False(await firstPin.WaIsDisabledAsync());
    }

    private async Task SetChordAndTuningAsync(string chord, string tuning)
    {
        await Page.Locator("wa-input[name='chord']").WaSetValueAsync(chord);
        await Page.EvaluateAsync(
            "t => { document.getElementById('form-tuning').value = t; document.getElementById('form-tuning-name').value = t; }",
            tuning);
    }

    private async Task SelectActiveSongAsync(string slug)
    {
        // Options load async via the select's own hx-trigger="load" - wait for
        // this song's option to actually be there (attached; a closed dropdown's
        // options are never "visible") before setting .value against it.
        await Page.Locator($"#global-song-select wa-option[value='{slug}']")
            .WaitForAsync(new() { State = WaitForSelectorState.Attached });
        await Page.EvaluateAsync(
            "s => { const sel = document.getElementById('global-song-select'); sel.value = s; sel.dispatchEvent(new Event('change')); }",
            slug);
    }
}

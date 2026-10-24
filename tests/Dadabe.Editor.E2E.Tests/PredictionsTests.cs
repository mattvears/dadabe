namespace Dadabe.Editor.E2E.Tests;

/// <summary>Regression coverage for docs/v0.6.1/bugs.md #2.</summary>
public sealed class PredictionsTests(EditorAppFixture app) : EditorPageTest(app)
{
    [Fact]
    public async Task Unchecking_a_voicing_option_is_reflected_in_the_next_chord_click()
    {
        var slug = await TestData.CreatePredictionAsync(Http, "Predictions Plumbing Test", "Dm7");

        await GotoAsync("/predictions");
        await Page.Locator($"tr#prediction-{slug} wa-button[hx-post]").First.ClickAsync();
        await Page.Locator(".result-card .chord-link").WaitForAsync();

        await Page.Locator("wa-details:has-text('Voicing options')").WaOpenAsync();
        var requireAllTones = Page.Locator("#pred-voicing-options wa-checkbox[name='requireAllTones']");
        Assert.True(await requireAllTones.WaIsCheckedAsync(), "defaults on (bug #6) - unchecking it is the thing under test");
        await requireAllTones.WaSetCheckedAsync(false);

        // Arm the listener before the click that's supposed to trigger the
        // request - the bug was that this request never reflected the toggle.
        var requestTask = Page.WaitForRequestAsync(r => r.Url.Contains("/api/voicings/fragment"));
        await Page.Locator(".result-card .chord-link").First.ClickAsync();
        var request = await requestTask;

        Assert.DoesNotContain("requireAllTones=true", request.Url, StringComparison.Ordinal);
    }
}

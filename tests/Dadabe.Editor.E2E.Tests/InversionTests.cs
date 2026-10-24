namespace Dadabe.Editor.E2E.Tests;

/// <summary>D58: relative chord inversions, end-to-end through the Voicings page.</summary>
public sealed class InversionTests(EditorAppFixture app) : EditorPageTest(app)
{
    [Theory]
    [InlineData("0", "root position")]
    [InlineData("1", "1st inversion")]
    [InlineData("2", "2nd inversion")]
    [InlineData("3", "3rd inversion")]
    public async Task Requesting_an_inversion_returns_only_matching_voicings_labeled_to_match(string ordinal, string expectedLabel)
    {
        await GotoAsync("/voicings");
        await SetChordAndTuningAsync("Cmaj7", "STANDARD");
        await Page.Locator("wa-select[name='inversion']").WaSetValueAsync(ordinal);
        await Page.Locator("wa-button:has-text('Run')").ClickAsync();

        var rows = Page.Locator(".result-card > table tbody tr");
        await rows.First.WaitForAsync();
        var count = await rows.CountAsync();
        Assert.True(count > 0);

        for (var i = 0; i < count; i++)
        {
            var label = await rows.Nth(i).Locator("td").Nth(2).InnerTextAsync();
            Assert.Equal(expectedLabel, label);
        }
    }

    [Fact]
    public async Task Without_a_requested_inversion_every_row_still_carries_a_real_label()
    {
        await GotoAsync("/voicings");
        await SetChordAndTuningAsync("Cmaj7", "STANDARD");
        // Leave the "Inversion" select on its default "Any" (unset) value.
        await Page.Locator("wa-button:has-text('Run')").ClickAsync();

        var rows = Page.Locator(".result-card > table tbody tr");
        await rows.First.WaitForAsync();
        var count = await rows.CountAsync();
        Assert.True(count > 0);

        for (var i = 0; i < count; i++)
        {
            var label = await rows.Nth(i).Locator("td").Nth(2).InnerTextAsync();
            Assert.False(string.IsNullOrEmpty(label));
            // Always-on tracking (D58) should label every voicing, not just ones that asked for an inversion.
            Assert.NotEqual("—", label);
        }
    }

    [Fact]
    public async Task Requesting_an_inversion_on_a_slash_chord_is_a_validation_error()
    {
        await GotoAsync("/voicings");
        await SetChordAndTuningAsync("C/E", "STANDARD");
        await Page.Locator("wa-select[name='inversion']").WaSetValueAsync("1");
        await Page.Locator("wa-button:has-text('Run')").ClickAsync();

        await Page.Locator("text=cannot be combined with a slash-chord bass").WaitForAsync();
    }

    [Fact]
    public async Task Requesting_an_out_of_range_inversion_on_a_triad_is_a_validation_error()
    {
        await GotoAsync("/voicings");
        await SetChordAndTuningAsync("C", "STANDARD");
        await Page.Locator("wa-select[name='inversion']").WaSetValueAsync("3");
        await Page.Locator("wa-button:has-text('Run')").ClickAsync();

        await Page.Locator("text=is out of range").WaitForAsync();
    }

    private async Task SetChordAndTuningAsync(string chord, string tuning)
    {
        await Page.Locator("wa-input[name='chord']").WaSetValueAsync(chord);
        await Page.EvaluateAsync(
            "t => { document.getElementById('form-tuning').value = t; document.getElementById('form-tuning-name').value = t; }",
            tuning);
    }
}

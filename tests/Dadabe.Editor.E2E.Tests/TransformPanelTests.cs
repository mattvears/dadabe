namespace Dadabe.Editor.E2E.Tests;

/// <summary>Regression coverage for docs/v0.6.1/bugs.md #1.</summary>
public sealed class TransformPanelTests(EditorAppFixture app) : EditorPageTest(app)
{
    [Fact]
    public async Task Add_step_still_works_after_removing_every_step()
    {
        var slug = await TestData.CreateProgressionAsync(Http, "Transform Panel Test", ["Dm7", "G7", "Cmaj7"]);

        await GotoAsync("/progressions");
        await Page.Locator($"[hx-get='/api/progressions/{slug}/transform']").ClickAsync();

        var steps = Page.Locator("#chain-steps .chain-step-wrap");
        await steps.First.WaitForAsync();
        Assert.Equal(1, await steps.CountAsync());

        // Remove the one existing step - the bug: this used to leave "Add step"
        // permanently broken (it cloned from the now-nonexistent first row).
        await steps.First.Locator("wa-button").ClickAsync();
        Assert.Equal(0, await steps.CountAsync());

        await Page.Locator("wa-button:has-text('Add step')").ClickAsync();
        await steps.First.WaitForAsync();
        Assert.Equal(1, await steps.CountAsync());
    }
}

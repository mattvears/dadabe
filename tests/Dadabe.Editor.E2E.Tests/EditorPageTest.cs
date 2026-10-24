using Microsoft.Playwright;

namespace Dadabe.Editor.E2E.Tests;

/// <summary>
/// Base class for a browser-driven test: one fresh <see cref="IBrowserContext"/>
/// (so localStorage/cookies — including the active song/section, D37/D38 — never
/// leak between tests) and <see cref="Page"/> per test method, reusing the one
/// app + browser the whole collection shares (see <see cref="EditorAppFixture"/>).
/// </summary>
[Collection("Editor app")]
public abstract class EditorPageTest(EditorAppFixture app) : IAsyncLifetime
{
    protected EditorAppFixture App { get; } = app;
    protected IPage Page { get; private set; } = null!;

    /// <summary>For Arrange-step seeding via the app's own routes — see <see cref="TestData"/>.</summary>
    protected HttpClient Http { get; } = new() { BaseAddress = new Uri(app.BaseUrl) };

    private IBrowserContext context = null!;

    public async Task InitializeAsync()
    {
        context = await App.Browser.NewContextAsync();
        Page = await context.NewPageAsync();
    }

    public async Task DisposeAsync()
    {
        await context.CloseAsync();
        Http.Dispose();
    }

    /// <summary>Resolves a site-relative path against the running app's base URL.</summary>
    protected string Url(string path) => App.BaseUrl + path;

    /// <summary>
    /// Navigates and waits for network idle, not just Playwright's default
    /// "load" — Web Awesome's loader lazily dynamic-imports dozens of
    /// per-component chunks independently of the page load lifecycle, and a
    /// wa-button's submit-on-click wiring (among other behavior) isn't
    /// reliably live until its chunk has actually landed. Load alone is not
    /// enough here, unlike a typical native-DOM app.
    /// </summary>
    protected async Task GotoAsync(string path) =>
        await Page.GotoAsync(Url(path), new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
}

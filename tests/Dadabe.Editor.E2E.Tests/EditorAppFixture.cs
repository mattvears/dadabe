using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Dadabe.Editor;
using Microsoft.Playwright;

namespace Dadabe.Editor.E2E.Tests;

/// <summary>
/// Boots one real, black-box instance of the Editor app (the actual compiled
/// output, via <c>dotnet exec</c> — not an in-process TestServer, since
/// Playwright drives a real browser over the network) plus one shared
/// headless Chromium, for the whole collection to reuse. Each test still
/// gets its own <see cref="IBrowserContext"/> (see <see cref="EditorPageTest"/>),
/// so tests don't see each other's cookies/localStorage/active song.
///
/// <c>DataRoot</c> is pointed at a fresh temp directory per run — see
/// <c>DataStore.cs</c> — so tests never read or write the real
/// <c>src/Dadabe.Editor/data/</c> content. <see cref="Catalogs.Default"/>
/// (tunings/chord-grammar/voicing-categories) loads from embedded resources
/// regardless, so an empty data directory is a fully valid starting state —
/// nothing needs to be seeded before a test creates its own songs/predictions.
/// </summary>
public sealed class EditorAppFixture : IAsyncLifetime, IDisposable
{
    private Process? process;
    private string? dataRoot;

    public string BaseUrl { get; private set; } = "";
    public IPlaywright Playwright { get; private set; } = null!;
    public IBrowser Browser { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        dataRoot = Path.Combine(Path.GetTempPath(), "dadabe-e2e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);

        var port = GetFreeTcpPort();
        BaseUrl = $"http://127.0.0.1:{port}";

        var dllPath = typeof(PageShell).Assembly.Location;
        process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = $"exec \"{dllPath}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                Environment =
                {
                    ["ASPNETCORE_URLS"] = BaseUrl,
                    ["DataRoot"] = dataRoot,
                    ["ASPNETCORE_ENVIRONMENT"] = "Development",
                },
            },
        };
        // Surface the app's own console output on test failure rather than
        // letting it vanish — cheap and saves a lot of blind debugging.
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) { Console.WriteLine("[editor-app] " + e.Data); } };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) { Console.WriteLine("[editor-app:err] " + e.Data); } };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await WaitForReadyAsync(BaseUrl, process);

        Playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        Browser = await Playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
    }

    public async Task DisposeAsync()
    {
        await Browser.CloseAsync();
        Playwright.Dispose();

        if (process is { HasExited: false })
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
        process?.Dispose();

        if (dataRoot is not null && Directory.Exists(dataRoot))
        {
            try { Directory.Delete(dataRoot, recursive: true); }
            catch (IOException) { /* best-effort cleanup */ }
        }
    }

    /// <summary>xUnit drives teardown via <see cref="DisposeAsync"/> — this exists only
    /// because the type owns a disposable <see cref="Process"/> field (CA1001).</summary>
    public void Dispose() => process?.Dispose();

    private static int GetFreeTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task WaitForReadyAsync(string baseUrl, Process process)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if (process.HasExited)
            {
                throw new InvalidOperationException(
                    $"Editor app process exited early (code {process.ExitCode}) before it became ready.");
            }
            try
            {
                using var response = await client.GetAsync(baseUrl);
                return; // any response at all means Kestrel is up
            }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) { }
            await Task.Delay(200);
        }
        throw new TimeoutException($"Editor app never became ready at {baseUrl} within 30s.");
    }
}

[CollectionDefinition("Editor app")]
public sealed class EditorAppSuite : ICollectionFixture<EditorAppFixture>;

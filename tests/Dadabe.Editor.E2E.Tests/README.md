# Dadabe.Editor.E2E.Tests

Browser-driven regression coverage for the Editor's htmx/Web-Awesome frontend —
the kind of bug `dotnet test`'s existing unit/integration suites structurally
can't catch (stale option panels, custom-element upgrade timing, active-song
client state). See `docs/v0.6.1/bugs.md` for the incidents most of these
tests exist to pin down.

## One-time setup

Playwright needs its own browser binaries, downloaded separately from the
NuGet package:

```
dotnet build
pwsh tests/Dadabe.Editor.E2E.Tests/bin/Debug/net10.0/playwright.ps1 install chromium
```

(Swap `Debug` for `Release` if that's what you build. Re-run after bumping
the `Microsoft.Playwright` package version — browser revisions are pinned per
package version.)

## Running

```
dotnet test tests/Dadabe.Editor.E2E.Tests
```

Each run boots one real instance of the compiled Editor app (`dotnet exec`
against its own DLL — a real Kestrel over the network, not an in-process
`TestServer`, since Playwright drives an actual browser) pointed at a fresh
temp `DataRoot`, plus one shared headless Chromium — see
`EditorAppFixture.cs`. Every test gets its own `IBrowserContext`, so
localStorage-backed client state (the active song/section, D37/D38) never
leaks between tests. Nothing touches `src/Dadabe.Editor/data/`.

## Adding a test

- Arrange test data through the app's own routes (`TestData.cs`), not by
  writing into `DataRoot` directly — a schema change should break a test
  here, not drift silently out of sync with what the app accepts.
- Reading or setting a `wa-input`/`wa-checkbox`/`wa-select`/`wa-details`
  value needs `WaHelpers.cs`'s `Wa*` methods, not Playwright's native
  `FillAsync`/`CheckAsync`/`IsCheckedAsync` — those expect a real
  `<input>`/`<select>`, and silently do the wrong thing (or throw) against a
  custom element. The `Wa` prefix is deliberate: a same-named extension
  method loses silently, with no compiler warning, to an instance method
  Playwright adds to `ILocator` later.
- Navigate via the base class's `GotoAsync`, not `Page.GotoAsync` — Web
  Awesome's loader dynamically imports dozens of per-component chunks
  independently of the page load lifecycle, and interacting with a
  just-navigated page before that settles is a real, reproducible source of
  flake (a `wa-button`'s submit-on-click wiring isn't live yet). `GotoAsync`
  waits for network idle for exactly this reason.

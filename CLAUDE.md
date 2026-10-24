# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

Dadabe is a C#/.NET music-theory engine for generating, analyzing, and transforming
guitar harmony **in alternate tunings** (notably the DADABE tuning from Pavement
songs). It models the fretboard as a voice-leading and interval system rather than
a bank of static chord shapes. Ships as a CLI (JSON output) and a web Editor UI.

Stack is C#/.NET only. The root `package.json`, `cspell.json`, and `.markdownlint.json`
are **docs tooling** (markdown lint + spellcheck), not an app manifest — don't treat
them as a Node project.

## Build, run, test

All projects target `net10.0` (pinned in `Directory.Build.props`, which also sets
`TreatWarningsAsErrors` + `EnforceCodeStyleInBuild` — a clean build is the CI bar).

```sh
dotnet build Dadabe.slnx                 # all 4 src + 4 test projects
dotnet test  Dadabe.slnx                 # Core, Fretboard, Cli, Editor unit tests
dotnet format --verify-no-changes        # CI format gate; run before commit/push

# single project / single test
dotnet test tests/Dadabe.Fretboard.Tests/Dadabe.Fretboard.Tests.csproj
dotnet test tests/Dadabe.Core.Tests/Dadabe.Core.Tests.csproj --filter "FullyQualifiedName~ChordParserTests"

# docs lint
npm run lint:docs                        # markdownlint + cspell over **/*.md
```

**Before committing/pushing: run a Release build and `dotnet format --verify-no-changes`
locally** — CI fails on warnings and on format drift.

### CLI

```sh
dotnet run --project src/Dadabe.Cli -- voicings Cmaj7 --tuning DADABE --pretty
```

Subcommands: `voicings`, `voice-lead`, `tuning`, `chord`, `predict`, `transform`
(all defined in `src/Dadabe.Cli/Program.cs`). Add `--validate-schema` to any to
validate output against its pinned schema inline. Exit codes: `0` ok, `1` bad input,
`2` unexpected, `3` schema violation.

### Editor (web UI)

```sh
dotnet run --project src/Dadabe.Editor                       # serves on http://localhost:5044
dotnet run --project src/Dadabe.Editor -- --DataRoot=/tmp/scratch-data   # throwaway data dir
```

By default the Editor reads/writes JSON in a per-user directory outside the repo
(`%LOCALAPPDATA%\Dadabe\data` on Windows, `~/.local/share/Dadabe/data` on Linux).
On first run that directory is seeded once from the tracked `src/Dadabe.Editor/data/`
(copied to the build output); after that the repo copy is never written at runtime.
Override with `--DataRoot` (or an unprefixed `DataRoot` env var) — an explicit
`DataRoot` is not seeded. Delete the per-user directory to reseed.
Request/response logs go to `src/Dadabe.Editor/logs/` (git-ignored).

### E2E tests (not in the solution)

`tests/Dadabe.Editor.E2E.Tests` is a Playwright suite **excluded from `Dadabe.slnx`**,
so `dotnet test Dadabe.slnx` does not run it. Run it explicitly, after a one-time
browser install:

```sh
dotnet build
pwsh tests/Dadabe.Editor.E2E.Tests/bin/Debug/net10.0/playwright.ps1 install chromium
dotnet test tests/Dadabe.Editor.E2E.Tests
```

Each run boots a real compiled Editor over Kestrel against a fresh temp `DataRoot`
(never touches tracked data) with a shared headless Chromium. When writing tests,
use `WaHelpers.Wa*` methods for Web Awesome custom elements (not Playwright's native
`FillAsync`/`CheckAsync`) and the base class's `GotoAsync` (waits for network idle) —
see that project's `README.md` for the rationale behind both.

## Architecture

Four source projects, dependency-ordered:

- **`Dadabe.Core`** — music theory + deterministic helpers. `Note`/`Pitch`/`PitchClass`/
  `Interval`/`Tuning`, `Chord/` (parser → symbol → expander → grammar, plus
  `NextChordPredictor`, `KeyInference`, `DiatonicModes`), `Transform/` (harmonic
  transforms: negative harmony, parallel mode, tritone/diatonic substitution, root
  motion, quality transforms — orchestrated via `TransformCatalog`/`ITransformation`),
  and `Memo/` (content-hash + memoization layer).
- **`Dadabe.Fretboard`** — fretboard engine. `VoicingSearch` (generation),
  `FingeringSolver`, `Classifier`, `Playability`/`Reachability`/`HandModel`,
  `VoiceLeadSolver`, and the `Environment`/`Catalogs` runtime wiring.
- **`Dadabe.Cli`** — `System.CommandLine` front-end. Each subcommand in `Commands/`;
  JSON envelope + DTOs in `Io/`.
- **`Dadabe.Editor`** — ASP.NET Core minimal-API web UI. Routes in `Routes/` (one
  `Map*Routes` extension per feature, wired in `Program.cs`), business logic in
  `Services/`, and **RazorSlices** views in `Slices/` (`.cshtml` fragments returned
  via `Results.RazorSlice<...>`). Frontend is **htmx v4 + Web Awesome** custom
  elements; `wwwroot/app.js` holds client state.

### Runtime flow

1. A run builds an `Environment` (`Dadabe.Fretboard.Environment.Build(cwd, hand, output)`) —
   the resolved catalogs + hand model + output target, passed to commands instead of
   threading every flag through the call graph. The CLI builds one per invocation;
   the Editor registers catalogs/parser/expander as DI singletons in `Program.cs`.
2. **Catalogs** (tunings, chord grammar, voicing categories) load from **embedded JSON
   defaults, then overlay a same-named file in the working directory** if present
   (`Catalogs.Load` → each catalog's own loader). This lets runs/tests customize
   behavior without code changes.
3. Chord parse + expand (Core) → voicing generation (Fretboard) → fingering solver →
   JSON envelope (CLI) or Razor slice (Editor).

### Conventions that cut across files

- **Content-hash IDs.** Domain objects are `IContentHashable`; JSON `id` fields are
  content hashes (`<namespace>:<version>:<hex>`) — same inputs produce the same id
  across runs/machines. Searches and memos key on these. Golden tests assert
  byte-identical output; the memo layer must not change output (there are tests
  asserting identical results with/without memoization).
- **Deterministic emission.** Voicing generation uses a fixed lexicographic order over
  per-string position tuples; `--limit` truncates a prefix. Tests depend on this.
- **`ModelVersion` gating.** The `ModelVersion` enum (`V1`/`V2`, in `Dadabe.Fretboard`)
  gates behavior via `Environment.Version`. v1 outputs are frozen — when changing
  generation behavior, gate the new path behind a version bump rather than mutating
  v1 output (e.g. `Voicing.Functions` is empty in v1).
- **Schema-first JSON contract.** Output shapes are pinned by `schemas/*.schema.json`.
  When adding consumer-visible fields, update the schema; prefer additive changes,
  bump schema version for breaking ones. Current voicing fields: `structure` (not
  `category`), `functions` (empty in v1), `id`; positions carry `voice` (null in v1).

## Docs layout

`docs/` keeps short-form canonical files at top level (`design.md`, `chord-grammar.md`,
`future.md`, whitepapers) and archives full per-release history under `docs/v{version}/`
(e.g. `docs/v0.6.3/`). Design decisions are referenced in code by ID (`D4`, `D22`,
`D58`, …) and design notes are tracked per-version under `docs/v{version}/design.md`
and `bugs.md`. **Update `CHANGELOG.md` proactively** when implementing changes.

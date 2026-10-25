# Changelog

All notable changes to Dadabe are documented here.
Format follows [Keep a Changelog](https://keepachangelog.com/en/1.0.0/).

---

## [Unreleased]

### Added

- **PLR on power chords and sus chords via contextual triad inference (D62,
  `docs/v0.6.4/design-triad-inference.md`).** A chord with no third (`D5/A`, `Dsus4`,
  `D7sus4`) is read as the major or minor triad its context implies: is the third in
  the key, in the chords up to two either side, or in the chord's own bass. `D5/A`
  before `Bm` reads as `D`. PLR then moves that triad, and the power-chord shape,
  suspension, extensions and bass are kept as separate metadata rather than applied.
  When the context doesn't decide, the chord is skipped as before.
  - `plr` transform: new `infer` param, on by default (`plr:op=L;infer=false` turns it
    off; strict mode never infers). Extended chords now act through their triad
    (`Cmaj7` → `C`, note `approximated`); inferred ones get an `inferred` note with
    the evidence. `PlrTransform` now takes the `ChordGrammar`.
  - PLR graph: inferred chords draw as `D5/A → D` with neighbors from the inferred
    triad. New "Triad inference" and "Key" pickers (`?infer=off`, `?key=`); section
    views default to the song's key (`F minor` style text is understood). A panel lists
    each inference's analysis, scored candidates, evidence and kept metadata.

- **Editable chord lengths in the song editor.** The Length column is now a beats input:
  change it (or press Enter) and the slot's length saves immediately
  (`PUT /api/songs/{slug}/sections/{id}/slots/{index}/beats`, `SongService.SetSlotBeats`).
  The chord and any pinned voicing are kept. The bars/beats label next to the input still
  shows the length in the song's metre. The request reads the input's live `.value` via
  `hx-vals` rather than FormData, because a `wa-input`'s form value can lag its `change`
  event.
- **`add2` and `add4` chord modifiers.** `Cadd2`, `Gadd4/C`, `Cmadd4` now parse (previously
  "Unparsed tail 'add4'"). Same pitch classes as `add9`/`add11` but their own tokens
  (functions `2`/`4`, in `ChordGrammar.json` and `ChordSymbol.ExtensionOrder`), so they
  emit as written rather than normalizing to `add9`/`add11`. They keep the 3rd: a shape
  with no 3rd, such as X3003X (C D G D), is `Gsus4/C` or `Csus2`, not `Gadd4/C`.
- **Transform, PLR, Modes and Tonnetz on song sections.** Every non-empty section card on a
  song page now has the four buttons from the progressions list, working directly on the
  section's chords with no need to promote it to a progression first. The views live at
  `/songs/{slug}/sections/{id}/{plr|modes|tonnetz}`, with nav that stays on the section and
  a back button to the song. The transform panel's **Save as new** still creates a
  progression (without `derivedFrom`, since that names a source progression). **Replace**
  rewrites the section in place: each slot keeps its length, and keeps its pinned voicing
  only if its chord didn't change (`SongService.ReplaceSectionChords`). Internally the
  views and transform endpoints now take a `ProgressionViewTarget` (where the chords come
  from) in place of a progression slug, and one set of transform handlers is mapped under
  both `/api/progressions/{slug}/transform` and `/api/songs/{slug}/sections/{id}/transform`.
- **`schemas/song.schema.json`.** Pins the Editor's stored song format (`data/songs/*.json`,
  `SongModel`): sections, slots, pinned voicings with their D43 provenance, and song-level
  hand constraints. `SongSchemaTests` validates what `SongService` actually writes, legacy
  `bars` files before and after migration, and rejects malformed slots. It also captures
  existing quirks rather than tidying them: null fields are omitted rather than written as
  `null`, and an open string may be stored either as `fret: 0` or with no `fret`.
- **Shortest P/L/R path on every PLR-graph step.** Arrows on the PLR page used to be
  labeled only when the step was a single P, L or R; now every step between two
  major/minor triads shows its shortest P/L/R word (`C → G` is `LR`, `=` when both chords
  share a triad), and the named compound moves (slide `S`, nebenverwandt `N`, hexatonic
  pole `H`) are named under the word. Backed by `NeoRiemannian.PathBetween` (a search over
  the 24 triads, with ties broken in P, L, R order so the result is deterministic) and
  `NeoRiemannian.Step`; the label gutter widens to fit longer words. Multi-step arrows also
  name the triads they pass through (`LR via Em`): a two-step route is unique, and for
  vi–IV–I–V it shows that I→V and I→IV are each two smooth voice-leading steps.
  Intermediate triads use `PlrTransform`'s spelling (now shared via `PlrTransform.Step`),
  eased to the fewest accidentals so a chain never names something like `E#m`.
- **Modal interchange grid for progressions (`/progressions/{slug}/modes`).** A new page
  lays the progression out against all seven modes of its key's tonic: each cell is what
  `parallel-mode` (D47) turns that chord into in that mode (bold when it changes it),
  and a green outline marks the modes that already contain the chord as written, so an
  out-of-key chord (♭VII in a major key, say) shows which modes it could be borrowed
  from. Column headers carry each chord's roman numeral; a "Contains n/N" column
  shows how well each mode fits the whole progression. Key is inferred or picked from a
  24-key selector (`?key=`). The music is in Core's new `ModalInterchange`, which runs
  the actual `ParallelModeTransform` once per mode under one key so the grid agrees with
  the transform panel; layout is in the Editor's `ModalGridBuilder`. Clicking any chord,
  whether a grid cell or a column header, shows its voicings inline below the grid
  through the same `/api/voicings/fragment` flow as Predictions, with a collapsible
  "Voicing options" panel and the header's (or active song's) tuning.
- **Tonnetz path for progressions (`/progressions/{slug}/tonnetz`).** A new page draws the
  progression on the Tonnetz as an inline SVG: fifths run left to right and major thirds
  up and to the right, so major triads are upward triangles and minor triads downward
  ones, and a single P/L/R step is a move to the neighboring triangle. Each chord is placed
  on the copy of its triangle nearest the previous chord, so the path stays compact; a
  revisited triad is one triangle listing every visit, and chords with no major/minor core
  are listed off the lattice and bridged with a dashed step. Layout in `TonnetzBuilder`.
- **PLR / Modes / Tonnetz switcher.** Each of the three progression views has buttons
  linking to the other two, and the progressions list has a button for each view.
- **PLR graph page for progressions.** A new button on each progression row opens
  `/progressions/{slug}/plr`, its own page with an inline-SVG graph (no Mermaid or other JS library): the progression runs
  top to bottom, and each chord fans out to its L, R and P neighbors on its right, with
  dash style and node shape distinguishing the three operations, as in the
  `docs/transform-explorer.md` sketch. When a step in the progression *is* a single P, L or R, its arrow is labeled
  and the neighbor it lands on is highlighted. Extended chords act through their triad
  core (`Cmaj7` → `C`, `Am7` → `Am`); dim/aug/sus/power chords are drawn greyed out with
  no neighbors. The operations reuse `PlrTransform` (D48) through a new
  `NeoRiemannian` helper in Core (triad-core mapping + `OpBetween`), with the layout in
  `PlrGraphBuilder` so it is unit-tested apart from the SVG view.
- **Relative chord inversions (D58, v0.6.1).** `--inversion <n>` (CLI, both `voicings` and
  `voice-lead`) / a `SearchParams.RequireInversion` field / an "Inversion" dropdown on the
  Editor's voicing-options panel request "the Nth chord tone in the bass" relative to the
  chord's own tone stack (`ChordSpec.NaturalToneOrder`, new) — 0 = root position, 1 = first
  inversion, 2 = second, 3 = third — without the caller pre-computing which absolute note
  that is. Independent of whether one was requested, every `Voicing` now always carries
  `Inversion` (`int?`) and a human-readable `InversionLabel` ("root position", "1st
  inversion", "slash (D)" for a foreign slash bass, "—" for an all-muted voicing), surfaced
  through the CLI JSON (`schemas/voicings.schema.json`, both fields now required) and a new
  "Inversion" column in the Editor's voicings table/fragment. Combining `--inversion` with an
  explicit slash-chord bass, or requesting an ordinal past the end of the chord's own tone
  stack (e.g. `--inversion 3` on a triad), is a validation error; a valid-but-unreachable
  request on the current tuning is a warning instead, matching the existing slash-bass-
  unreachable pattern. See `docs/v0.6.1/design.md` §1 and `docs/chord-grammar.md` for why
  this is a search preference rather than grammar syntax.
- **`Dadabe.Editor.E2E.Tests`: a Playwright suite for the Editor's browser frontend.**
  C#/xUnit + `Microsoft.Playwright`, not a separate Node toolchain — `dotnet test` boots
  one real instance of the compiled app (`dotnet exec`, a real Kestrel over the network,
  since a browser can't talk to an in-process `TestServer`) against an isolated temp
  `DataRoot` per run, plus one shared headless Chromium; each test gets its own
  `IBrowserContext` so the active-song/section client state (D37/D38, localStorage-backed)
  never leaks between tests. Initial coverage is the six `docs/v0.6.1/bugs.md` fixes plus
  the quick-fill flow below — see `tests/Dadabe.Editor.E2E.Tests/README.md`. Surfaced two
  real, previously-unverified races along the way: Web Awesome's loader dynamically
  imports dozens of per-component chunks independently of the page-load lifecycle, so a
  `wa-button`'s submit-on-click wiring isn't reliably live immediately after navigation
  (worked around with a network-idle wait); and Playwright's native
  `FillAsync`/`CheckAsync`/`IsCheckedAsync`/`IsDisabledAsync` require a real
  `<input>`/`<select>` and silently do the wrong thing — or, for same-named extension
  methods, get silently shadowed with no compiler warning — against a `wa-*` custom
  element, needing a small `Wa`-prefixed property-access helper set instead.
- **Quick-fill: click an unpinned chord in a song to search voicings for it.** Clicking an
  unpinned chord in a song section sets that song/section active and jumps to the Voicings
  page with the chord pre-filled and the search already run (default options), so the
  pin button is one click away. Wired through `GET /voicings?chord=` and a new
  `window.goToVoicingsForChord`/`window.setActiveTuning` (now callable before
  `bindTuningSelect()` has ever run) in `app.js`. Uncovered along the way: freshly
  SPA-swapped `wa-*` custom elements aren't upgraded at the exact synchronous instant their
  markup lands — clicking a `wa-button` or `.requestSubmit()`-ing its form threw / silently
  fell back to a real page reload, and reading a `wa-input`'s `.value` returned `undefined`
  — so the auto-run POST reads fields after a `setTimeout(0)` and is issued directly via
  `htmx.ajax()` rather than simulating a submit.
- **`RequireAllTones` search option (v0.6.1).** A new opt-in floor alongside `RequireRoot`:
  when set, every one of the chord's tones must sound, excluding shell, drop, and any other
  form that deliberately omits a tone (e.g. the 5th). Threaded through the same three layers
  `RequireRoot` already touches — `SearchParams` (and its `ContentHash`), the CLI
  (`--require-all-tones` on both `voicings` and `voice-lead`), and the Editor (a "Require all
  tones" checkbox in the shared voicing-options panel, plus the per-song hand override).
- **Regression-coverage pass ahead of v0.6.1** (`docs/v0.6.1/design.md`'s inversions and
  open-position/resonance work): `SearchParams.ContentHash` had no direct tests despite
  D58 adding a new field to it — `SearchParamsTests` now pins which fields participate and
  that `Categories` hashes order-independently. `VoicingsCommand.Run`'s `minComfort` filter
  and slash-bass-unreachable warning had no direct tests either, despite `minResonance` (D59)
  and the inversion-unreachable warning (D58) following those exact patterns —
  `VoicingsCommandTests` covers both. The `voicings` CLI command had never been exercised
  through the actual argument parser at all (only `chord`/`tuning` were); `ProgramTests`
  gained coverage that `--require-root` and `--min-comfort` actually reach `SearchParams`/
  `VoicingsCommand.Run`, the exact spot `--inversion` will be wired in next to.
- **`sus4` as a modifier, not just a form (D57).** `7sus4`, `9sus4`, `13sus4` (and the
  `sus`/`sus4` shorthand — `E13sus`) now parse: `sus4`/`sus` is registered as an alteration
  modifier (`displaces: "3"`, adds `"4"`) alongside `b5`/`#5`/etc., composing with any form
  that has a plain 3rd to displace and with other alterations in the same symbol
  (`E7sus4b9`). Previously `sus4`/`sus`/`sus2` existed only as standalone triad forms, so
  the far more common extended-dominant-sus chords from real chord charts couldn't be typed
  at all. The reverse order (`Esus13`) is intentionally not supported — it isn't standard
  notation and would require the parser to backtrack past a form it already committed to.
  New `docs/chord-grammar.md` documents the form/modifier/extension/alteration model this
  fix builds on.

### Changed

- **Next-chord prediction reads the chord in every key it belongs to (D61,
  `docs/v0.6.4/design.md`).** `NextChordPredictor` no longer assumes the input is the
  tonic or draws from a fixed 5–7 entry table. `D` is read as I of D, V of G, IV of A,
  III of B minor and so on, each reading contributes its key's transitions, and each
  target expands into grammar-supported variants (7, maj7, sus, add9, 5, m7, m7b5, …).
  Asking for 50 candidates now returns 50 (was 7 for `D`). Without context `D → G`
  leads (V → I in G as well as I → IV in D), with `A` second. The input chord's
  colour carries over (7ths → 7ths, power chords → power chords). Context now weights
  each key reading by fit instead of a ×1.4/×1.0/×0.7 multiplier on one inferred key.
  Each candidate carries its strongest reading (`V → I in G major`), emitted as the
  `predict` result's `reasons` and shown in the Editor's Predictions table. Probabilities
  are over the full candidate set, so a top-N slice sums to ≤ 1.

- **Song slot durations are in beats, not bars.** `bars` was an integer clamped to ≥ 1, so a
  chord shorter than a bar (two beats of G7 in 4/4) couldn't be stored. Slots now store
  `beats` (≥ 1), and songs gain an optional `beatsPerBar` (default 4; "Beats per bar" in
  the song form) used only to display lengths: the song table and chart show "2 bars"
  when the beats fill whole bars and "6 beats" otherwise. Changing the metre re-bars a
  song without changing any chord's length. Existing files migrate on load (`beats =
  bars × beatsPerBar`); the old `bars` field is read once and never written again. A
  chord added or pinned without a length gets one bar of the song's metre. Voice Lead's
  "use active section" and "Replace pinned voicings" carry beats through as well.
- **Editor user data lives outside the repo.** The Editor's default data directory is now
  per-user (`%LOCALAPPDATA%\Dadabe\data` on Windows, `~/.local/share/Dadabe/data` on Linux,
  `~/Library/Application Support/Dadabe/data` on macOS) rather than the tracked
  `src/Dadabe.Editor/data/`, so creating or editing songs, progressions, predictions,
  tunings, and reference entries no longer mutates files in git. The tracked directory is now
  seed content: it's copied to the build/publish output, and `DataStore.SeedIfMissing` copies
  it once into the per-user directory on first run (staged and moved into place, so an
  interrupted copy never leaves a half-seeded root). An explicit `DataRoot` is used as-is
  and never seeded.

### Fixed

- **Predicted chords were always spelled with flats.** The iii of D came out as `Gbm`
  and the vi of E as `Dbm`. Prediction roots are now spelled in key (`F#m`, `C#m`) and
  follow the input's accidental direction (`C#` predicts `G#`, `Db` predicts `Ab`) (D61).

- **Comfort scores ranked an easy barre below an awkward straddled shape (D60).** A full
  barre G `[3 5 5 4 3 3]` scored 0.535 while G#dim `[7 5 6 7 0 x]` scored 0.733. D54's
  Rule 1 (hand angle) placed a barring index on the barre's bass-most string, so every
  E-shape barre's middle/ring read as a reverse stretch; it now uses the treble-most
  string. A new Rule 5 (straddle) charges 0.08 per fretted finger that an anatomically
  adjacent pair (index/middle, middle/ring, ring/pinky) has to splay around while that
  finger sits behind both. The G barre now scores 0.685 and the G#dim 0.493; open
  A/D/E/Am/Dm/F shapes are unchanged, while open G (2-1-3 fingering) and C7 drop by
  0.08.
- **Clicking a song's chord didn't activate the song when it was created after page load.**
  The header's song select loads its options once per full page load, so a song created
  since then had no `<wa-option>` — `wa-select` silently dropped the assigned value, the
  song/section dropdowns stayed unset on the Voicings page, and pinning was disabled.
  `goToVoicingsForChord` now refetches the header's song options when the song is missing
  (covered by a new E2E test).
- **Six Editor bugs from `docs/v0.6.1/bugs.md`.** Transform panel's "add step" broke for
  good after removing every step (cloned from a DOM position that no longer existed —
  now clones from a template captured at render time). Predictions' voicing-options panel
  (and Songs' "Fill unpinned") silently ignored checkbox/input changes because `hx-include`
  doesn't recognize `<wa-checkbox>`/`<wa-input>` outside a real `<form>` — both now read the
  panel explicitly via a new `window.collectVoicingOptions()`. Songs gained an "unpin"
  action (`SongService.UnpinSlot`) that clears a slot's voicing without removing the chord.
  "Fill unpinned" no longer rejects an already-pinned slot just because the *currently
  selected* search filters (categories/require-root/etc.) differ from whatever was checked
  at pin time — that re-validation is now filter-independent, checking only tuning/hand
  playability. The Voicings pin button now disables itself without an active song/section
  (`window.updatePinButtonsState()`, since that state is client-side only). "Require all
  tones" now defaults on and forces "Require root" checked+disabled while it's set (the
  latter needed `customElements.whenDefined('wa-checkbox')` — the panel can render before
  the component upgrades).
- **`ChordExpander` modifier collisions on the same pitch class.** Applying a modifier that
  adds a tone an octave apart from one already present (e.g. `sus4`'s `4` vs. a stacked
  `13`'s `11` — same pitch class, different octave) now drops the existing tone instead of
  leaving both. `Reachability` keys chord tones by pitch class, so `E13sus` was keeping an
  unreachable stacked `11` alongside the sus `4` on the same pitch class. The newly-applied
  tone always wins, so the grammar doesn't need to spell out every such collision via
  `displaces`.
- Clarified `docs/v0.6/design.md` §1: the strict/loose split only ever concerns the triad
  quality baked into `ChordSymbol.Quality` (`maj7`, `9`, `13`, etc.) — `Extensions`
  (`add9`/`add11`/`add13`) and other `Alterations` always survive a key-aware transform
  untouched, in both modes. The doc's original "triad-reduce then re-extend" phrasing
  implied loose mode reconstructs an equivalent seventh on the new triad; it does not — it
  reassigns a bare triad quality outright (`Cmaj7` → `Cm`, not `Cm7`).

## [v0.6] — 2026-09-05 — Key-aware transforms

### Added

- **Strictness policy (D54) and out-of-key chord policy (D46).** New `TransformRequestOptions`
  (`Strictness: Strict | Loose`, optional key override) threaded through `TransformChain.Apply`
  via two reserved step-parameter keys, so the eleven existing key-blind transforms are
  unaffected. Defaults to `loose`: approximate (nearest diatonic, triad-reduce then re-extend)
  and flag every approximation, rather than v0.5.2's blanket skip-and-report. An out-of-key
  chord chromatic-transposes with quality left alone and is always flagged (`out-of-key` note,
  never silent); a progression `KeyInference.InferKey` cannot resolve (below 50% coverage)
  produces a uniform `needs-key` note instead of falling back to C major.
- **Key-aware transform family (D47)**: `diatonic-transpose` (moves by scale degree, not
  semitone — quality changes as a side effect), `parallel-mode` (rebuilds each chord on its
  degree in a different mode of the same tonic; a `positions` param doubles as selective
  borrowing), `substitute` (functional-group substitution — tonic/subdominant/dominant — chosen
  by live common-tone count rather than a fixed per-key table), and `negative-harmony` (mirrors
  roots about the inferred key's tonic and flips major↔minor). `TransformCatalog` grows from
  eleven to fifteen registered transforms. Built on new shared `Dadabe.Core.Transform` helpers —
  `KeyAwareTransform` (key resolution + the strict/loose branch), `ScaleTriads` (generalizes
  `KeyInference`'s degree/quality table to any 7-note scale), `ChordApproximation` (the
  triad-reduce-and-reassign-quality logic, shared with a refactored `ReduceTransform`) — plus a new
  Core-native `DiatonicModes` table (ionian…locrian), kept separate from the Editor's
  reference-glossary `ModeModel` catalog and cross-checked against it in tests.
- Editor transform panel gains request-level strictness and key-override controls (shared by
  every key-aware transform) plus the four new transform types in the chain-step select; the
  CLI `transform` subcommand's `--all` discovery mode and single-arg (`type:value`) shorthand
  are extended to match.

---

## [v0.5.4] — 2026-09-05 — Transform engine, song mode, and comfort model refinements

Covers what shipped across the v0.5.2/v0.5.3 development commits and was tagged as v0.5.4;
this range was never split into per-patch changelog entries, so it is recorded here as one.

### Added

- Power-chord (fifth) support. New `5` form in `ChordGrammar.json` — `C5`, `F#5`, `Bb5`
  parse to root + perfect fifth with no third. Unlike the triad forms, `required` lists
  `1` alongside `5`, since a rootless root-and-fifth dyad has no meaning.
- New `power` voicing category in `VoicingCategories.json`, ordered ahead of `triad` in
  the priority list so the octave-doubled root/fifth/root shape is not mis-labelled a
  triad. Exposed as a filter checkbox on the Editor voicings form and in the
  `VoicingStructureGlossary` tooltips.
- Slash chords now affect voicing generation. `ChordSpec` gains `Bass`; `VoicingSearch`
  emits only voicings whose lowest sounding pitch matches it, so `C/G` and `C` no longer
  return the same set. Previously the bass was parsed and then discarded at expansion.
- A slash bass foreign to the chord (`C/D`, `Dm7/G`) is appended to the tone set with the
  `ChordSpec.BassFunction` (`"bass"`) label, keeping the spelling the user typed, so the
  fretboard search can reach it. An inverted chord tone (`C/G`) keeps its own function.
- `bassNote` added to the `chord` command payload and `chord.schema.json`.
- Unplayable slash bass reports a warning on the CLI envelope and a non-fatal notice in the
  Editor result panel (new `VoicingResultModel.Notice`) instead of silently falling back to
  root position.
- Rows in the Voicings screen's "next chords" panel are clickable, drilling into voicings for
  the candidate the same way the Predictions screen does. New `VoicingResultModel.TuningValue`
  carries the raw tuning the search ran with — result cards stack, so a card must query its
  own tuning rather than re-reading a form that may have moved on. Active-row highlighting
  moved into `window.selectChordRow()`, which scopes the clear to the owning `.result-card`.
- **Symbol emission (D44).** `ChordSymbol.ToSymbol()` renders a parsed chord back to text in
  canonical grammar order (root, quality, extensions, alterations, bass), normalising aliases
  (`C-` → `Cm`) and modifier order (`C7b13#9` and `C7#9b13` both emit `C7#9b13`). Verified by a
  round-trip property test over the full grammar cross-product.
- **Spelling-correct transposition (D45).** `Interval.DiatonicSteps` derives letter-steps from
  a quality label's digits; `Note.Transpose(Interval)` walks the stacked-thirds letter then
  corrects the accidental, so `m2` and `A1` — both one semitone — spell as `Db` and `C#`
  respectively. Overflow (more than ±2 accidentals) respells enharmonically instead of
  throwing, reporting a human-readable note (`"Fbb respelled as Eb"`) rather than crashing a
  transform chain three steps in. New `Note.Spell(pitchClass, preferredLetter)` picks the
  simplest accidental for transforms with no diatonically "correct" spelling to aim for
  (inversion, serial multiplication), so double application returns to the original spelling.
- **Transform engine (D50) and eleven key-blind transforms** in `Dadabe.Core.Transform`:
  `transpose`, `retrograde`, `rotate`, `invert`, `interval-negate`, `interval-reverse`,
  `interval-multiply`, `quality-map`, `reduce`, `tritone-sub`, and `plr` (Neo-Riemannian
  P/L/R). Chord-shape guards (D53) skip thirdless chords under `quality-map`/`plr`,
  non-triads under `plr`, and non-dominants under `tritone-sub`, reporting a `TransformNote`
  rather than silently no-opping. Chains (`TransformChain`) parse once at the front and emit
  once at the back. `TransformCatalog` is the DI-friendly registry.
- **Playability ranking (D51).** `PlayabilityRanking.Score` runs the deployed
  `VoicingSearch`/`VoiceLeadSolver` pipeline over a transform's output and reports worst
  comfort, total hand-travel distance, fret span, and any chord with no voicing above the
  floor — which always sorts last, labelled rather than hidden.
- **CLI `transform` subcommand**: `dadabe transform --chords "C F G" --chain
  "retrograde,transpose:M2"` or `--all` to run the whole catalogue ranked by playability.
  New `schemas/transform-result.schema.json`; `schemas/transformation.schema.json` tightened
  from its placeholder state to enumerate the eleven registered transform ids.
- **Editor transform panel** on `/progressions`: a chain builder (add/remove steps, each a
  transform type plus free-form `k=v;k=v` parameters), a diff preview, key-before/after and
  playability annotations, an **Explore** action that ranks the whole catalogue with one-click
  **Use**, and **Save as new** / **Replace** actions. `ProgressionModel` gains an optional
  `derivedFrom` field (`{ sourceSlug, chain }`) recording the transform chain that produced it.
- **Song mode foundation (D37, D38, D42, D43).** New `Song` / `SongSection` / `SongSlot` data
  model (`SongService`, one JSON file per song under `data/songs/`); a slot with a null
  `Voicing` is a chord you know but haven't fingered yet. Active-song and active-section
  selects in the header (mirroring the tuning select); selecting a song sets the active tuning
  to the song's own tuning (D38) and warns if the user then changes it while the song is
  active. Song-level hand constraints (D42) fall back to `HandModel.Default` per null field.
  Each pin records `{ modelVersion, tuning, handHash }` (D43) and is badged stale when that no
  longer matches the current model/tuning/hand.
- **Pin and fill.** Every voicings-result row gets a pin button that fills the active song
  section's matching unpinned slot (or appends a new one). *Fill unpinned slots* runs
  `VoiceLeadSolver` over the whole section, treating pinned slots as single-candidate layers
  the solver routes around — the two shapes you love stay put; everything between them is
  chosen at minimum motion.
- **Song read-outs**: inferred (or user-overridden) key per song, per-section position range
  and hardest-chord ("weakest link") labels, and completion counts. Voice-lead and song
  section views now render the per-string move for each transition (`VoiceMoveSummary`) —
  "only string 6 moves (7→8, 1 fret) — 5 common tones held" — instead of a bare scalar
  distance.
- **Chord diagram rendering.** `VoicingRow.Diagram` (computed on every voicings request since
  v0.4.1 but never rendered) now renders as a collapsible CSS-grid diagram — no JS, no canvas
  — on the voicings results table and, as the primary display, on the song chart. Shared by
  `ChordDiagramBuilder.FromVoicing`/`FromPinned` so both a live search result and a stored
  pinned shape use the same partial.
- **Song chart, export/import, and progression interop.** `/songs/{slug}/chart` is a
  print-friendly chart (`@media print` hides the shell nav) with position ranges in the
  header. Song JSON export/import round-trips the file as-is. A pasted chart becomes unpinned
  slots in a section; a saved progression can be instantiated as a section; a section can be
  promoted to a saved progression — the same whitespace-split parse path the voice-lead form
  already uses.

### Changed

- Barre comfort is no longer a flat 0.15 per barre (D15). `Voicing.ComputeComfort` now takes
  the `BarreGroup`s themselves and scores each via the new public `Voicing.BarrePenalty`,
  which weighs fret position, width, and finger. Barre cost is dominated by *where* the barre
  sits: the nut surcharge decays quadratically to zero by fret 5, so a full barre at fret 3
  costs 0.105 while the same shape at the nut costs 0.240. Width contributes at most 0.03,
  and a non-index barre is scaled by 1.7.
- Net effect on real output: F major `[1 3 3 2 1 1]` drops 0.647 → 0.557, while the same
  shape at fret 5 rises to 0.723 and `C/G [3 3 5 5 5 3]` rises 0.64 → 0.685.
- Muted strings forming an unbroken run off either end of the neck now cost **nothing**.
  They are not muted at all — the picking hand simply never strikes them. `ComputeComfort`
  takes `interiorMutedStrings` (total mutes minus the new `Voicing.CountEdgeMutes`) in place
  of a raw mute count; the 0.15 isolated-mute surcharge is unchanged. `CountIsolatedMutes`
  moved from `VoicingSearch` to `Voicing` to sit beside it.
- Combined effect of both comfort changes: `C5/G [3 3 5 5 x x]` 0.59 → 0.79, and voicings
  clearing a 70% comfort filter rise roughly 4× (C/G: 5 → 46 of 266). Sparse shapes with
  unstruck outer strings now score near the top of the range, which is correct for *comfort*
  but means comfort is even less of a proxy for musical quality than before.
- `docs/future.md`: the slash-chord half of "Slash chords and polychord input parsing" is
  done; polychords remain.

### Fixed

- The Voicings "next chords" probability bar was invisible: it painted with
  `var(--wa-color-brand-600)`, which is not a Web Awesome 3 token, and had no fallback.
  Both screens now share `.prob-cell`/`.prob-bar`/`.prob-pct` in `app.css`, with a literal
  fallback color and a 2px minimum width so low-probability rows still render a stub.
- Voicing *structure* labels rendered as blank cells wherever they were wrapped in
  `wa-tooltip`. In Web Awesome 3 the tooltip's default slot is the tooltip body, not the
  anchor, so the label was only ever shown inside the popup. `VoicingsResult`,
  `VoicingFragment`, and `VoiceLeadingResult` now use `<abbr title>` instead.

### Notes

- `ChordSpec.ContentHash` appends bass bytes only when a bass is present, so root-position
  specs keep their exact canonical form and published voicing ids do not churn.

---

## [v0.5] — 2026-06-05 — Progression voice leading + UI refresh

### Added

- `dadabe voice-lead --chords "<progression>" [options]` subcommand: finds the minimum
  fret-travel path through a chord progression using backward DP + A* search (D28, D29).
  `--solutions 1–10` returns k distinct paths. Output: `Envelope<VoiceLeadingResultDto>`.
- `VoiceLeadSolver` in `Dadabe.Fretboard`: `TotalFretDistance`, Dijkstra/A* path search,
  `BuildTransition` helper.
- `VoiceMove` (fret-based: `StringIndex`, `FromFret`, `ToFret`, `Distance`) and updated
  `Transition` (`TotalDistance`, `IReadOnlyList<VoiceMove>`) activate the D16 stubs.
- `KeyInference.cs` in `Dadabe.Core.Chord`: infers key centre from context chord list;
  `Classify` returns `Diatonic / ValidNonDiatonic / Unrelated` per candidate.
- Context-weighted prediction scoring (D33): `NextChordPredictor.Predict` accepts optional
  `IReadOnlyList<ChordSpec>? context`; diatonic candidates get ×1.4, unrelated ×0.7.
  `PredictCommand` parses context chords and passes them through.
- `schemas/voice-lead-result.schema.json` (embedded resource in `Dadabe.Cli`).
- Web Awesome UI migration: all Editor slices migrated from BeerCSS + Material Symbols to
  `<wa-*>` Web Awesome components. `PageShell.cs` swaps CDN; `app.css` pruned of
  BeerCSS and `.vcd*` rules.
- Editor voicings form — Advanced options collapsible (`<wa-details>`): exposes `--frets`,
  `--span`, `--min-strings`, `--max-strings`, `--allow-open`, `--allow-barre`,
  `--allow-thumb`, `--categories`. `VoicingRoutes` maps these to `SearchParams`.
- Editor `/voice-lead` page: form with tuning/solutions/minComfort, A* result panel
  (chord | ASCII | structure | comfort | distance columns), and "About voice leading"
  theory panel.
- `VoicingStructureGlossary.cs`: static inline definitions shown as `<wa-tooltip>` on
  voicing structure cells throughout the Editor.
- Next-chord prediction theory note in `VoicingsResult.cshtml` (collapsible `<wa-details>`).

### Changed

- `Transition.cs`: `VoiceMove` is now fret-based (`StringIndex / FromFret / ToFret /
  Distance`); `Transition.TotalDistance` replaces `TotalSemitones`.
- `VoicingRoutes.cs`: reads advanced form fields; falls back to `SearchParams.Default`
  values when absent.
- `JsonEnvelope.ToolVersion` bumped to `0.5.0`.
- `VoicingsResult.cshtml`: index column removed; structure column gains glossary tooltip;
  next-chord section gains collapsible theory note.

### Notes

- No breaking schema changes; all new envelope fields are nullable/optional.
- Chord diagram rendering remains deferred (`.vcd*` CSS and `ChordDiagram` model are
  leftover scaffolding cleaned up in this release).
- Bass-note enforcement in voicing search (Q4) remains deferred beyond v0.5.

---

## [v0.4] — 2026-06-04 — Prediction pipeline + slash chords

### Added

- `dadabe predict --input <file.json>` subcommand: reads a `prediction.schema.json`
  request, runs `NextChordPredictor`, applies hard filters, and writes a
  schema-valid `Envelope<PredictionResultDto>`.
- `byChord` and `byQuality` hard filters in `PredictCommand`; unimplemented filter
  types (`byScale`, `byMode`, `custom`) emit a warning and are skipped.
- `--validate-schema` flag on all subcommands: post-write JSON schema validation;
  exit code `3` on violation (`SchemaViolationException`).
- Schema files embedded as assembly resources in `Dadabe.Cli` for offline validation.
- Slash chord parsing: `C/E`, `Cmaj7/G`, `F#m7/A` etc. are now accepted by
  `ChordParser`. Bass note stored in `ChordSymbol.Bass` and emitted as
  `chord.bassNote` in JSON output. Grammar `rejectSlash` flag retained for overlays.
- `Note? Bass` on `ChordSymbol`; included in `ContentHash` when non-null.
- `PredictCommandTests` — round-trip, filter-wiring, per-request entropy override,
  context echo, and schema-validation tests.
- `SchemaValidationTests` — invalid-output `SchemaViolationException` and
  valid-output exit-0 tests via the CLI pipeline.
- `ChordParserTests` — slash chord round-trip, bad bass token, double-slash,
  overlay-rejection tests.
- `docs/v0.4/examples/prediction-request.json` and `prediction-response.json`.

### Changed

- `voicings` subcommand gains `--min-comfort` (filter voicings below comfort threshold)
  and `--top-n` / `--entropy` are now documented in the usage text.
- `JsonEnvelope.ToolVersion` bumped to `0.4.0`.

### Notes

- No breaking schema changes; all new fields are nullable/optional.
- Bass-note enforcement in voicing search (filter to voicings where lowest note
  matches slash chord bass) is deferred to v0.5.
- Context-weighted prediction scoring (D27) deferred to v0.5.

---

## [v0.3] — 2026-05-28 — Scaffolding (polish release)

### Added

- `ITransformation` interface placeholder in `Dadabe.Core` — surface for
  future harmonic transformations (tritone sub, modal interchange, etc.).
- `IOutputRenderer` interface placeholder in `Dadabe.Cli.Io` — abstracts the
  JSON sink so future diagram/tab renderers share the same contract.
- `schemas/prediction-result.schema.json` — response shape for next-chord
  prediction (`results[].chord`, `results[].score` in `[0,1]`, optional
  `reasons[]`).
- `schemas/voicing-category.schema.json` — schema for `VoicingCategories.json`
  overlay files; enables third-party category extensions.
- Parser extension TODO comments + `[Skip]` polychord test in
  `ChordParserTests` documenting the desired future split-symbol behaviour.
- `TransitionTests` — content-hash determinism and direction-sensitivity tests
  for `Transition` / `VoiceMove` (D16/D17).
- `MemoBackendTests` — mock persistent-backend scaffold asserting the
  `IMemo<TIn,TOut>` contract for any future filesystem/SQLite implementation
  (D18).
- `VoicingCategoryCatalogTests` — overlay loading, priority replacement, and
  determinism tests for `VoicingCategoryCatalog` (D20).
- CI step: validates `docs/v0.3/examples/*.json` are well-formed JSON on every
  pull request.
- README updated: v0.3 section, full CLI option listing, schemas table.

### Changed

- README Features list indentation fixed (MD007 compliance).
- `CHANGELOG.md` introduced (this file).

### Notes

- No breaking schema changes; all new fields are optional and additive.
- No new CLI commands; all new types are scaffolding for future releases.
- `--predict`, `--validate-schema`, progression engine, and rendering
  backends remain deferred (see `docs/future.md`).

---

## [v0.2] — 2026-05-28 — Next-chord prediction

### Added

- Rules-based `NextChordPredictor` in `Dadabe.Core.Chord`: softmax-scored
  candidates per chord quality family; exposed via `voicings --top-n` /
  `--entropy`.
- `ProgressionDto`, `ScaleDto`, `ModeDto`, `CadenceDto`,
  `PredictionFilterDto`, `NextChordPredictionRequestDto` scaffolding DTOs.
- `schemas/progression.schema.json`, `schemas/prediction.schema.json`,
  `schemas/scale.schema.json`, `schemas/mode.schema.json`,
  `schemas/cadence.schema.json`, `schemas/transformation.schema.json`.
- `ProgressionTests`, `ScaleCadenceModeTests`, `PredictionContractsTests`.
- Expanded `VoicingSearchTests` and `FingeringSolverTests`.
- `docs/v0.3/` design documents: `plan.md`, `contracts.md`,
  `contracts-scales.md`, `contracts-prediction.md`,
  `prediction-requirements.md`, and example JSON files.

---

## [v0.1] — initial release

### Added

- `Dadabe.Core`: `Note`, `Pitch`, `PitchClass`, `Interval`, `Tuning`,
  `TuningCatalog`, chord grammar (`ChordGrammar`, `ChordParser`,
  `ChordExpander`, `ChordSpec`), memoization layer (`IMemo`,
  `InMemoryMemo`, `ContentHash`, `Canonical`).
- `Dadabe.Fretboard`: `VoicingSearch`, `FingeringSolver`, `Classifier`,
  `VoicingCategoryCatalog`, `HandModel`, `Transition` / `VoiceMove` (types
  only), `Playability`, `Reachability`.
- `Dadabe.Cli`: `voicings`, `tuning`, `chord` subcommands with JSON envelope
  output; `--pretty`, `--out`, `--limit`, and all search-control flags.
- JSON schemas for envelope, voicings, tuning, and chord.
- Content-hash IDs (D17): deterministic `id` fields across runs and machines.
- CI: build, format-check, and test on every push/PR.

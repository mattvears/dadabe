# Dadabe v0.6.1 — Design doc: chord inversions

## Overview

This document is the design pass over relative chord inversions, filed here next to
`bugs.md`, where the rest of this release's notes live.

**Relative chord inversions (D58)** — today a voicing's bass note is either whatever
the search happens to find, or an *absolute* pitch typed via slash-chord syntax
(`C/E`). Nothing lets a caller ask for "the first inversion" without already knowing
which letter that is, and nothing labels which inversion a voicing turned out to be
once found.

(Open-position comfort modeling was originally drafted alongside this as a second,
independent ask — it has since moved to its own document, `docs/v0.6.3/design.md`.)

Decisions continue from D57 (`chord-grammar.md` — `sus4` as a modifier). The new
decision here is D58.

---

## 1. Relative chord inversions (D58)

### 1.1 What already exists

More of this is already in place than the prompt assumes:

- **`FretPosition.Function`** labels every sounded string with its chord-tone function
  (`"1"`, `"3"`, `"b7"`, …), assigned by `Reachability.Compute`.
- **`Voicing.BassNote`** already finds the lowest sounding pitch.
- **`ChordSpec.Bass`** already constrains a search to a specific bass pitch class
  (`VoicingSearch.LowestSoundingPitchClassIs`) — this is how slash chords work today.
- **`VoicingCategories.json`**'s `drop-2`/`drop-3` templates already encode inversion
  structurally: each is "one template per inversion (bass = 5, 7, 1, 3 …)" via
  `functionSequenceLowToHigh`. The concept of "which chord tone sits in the bass"
  already drives classification — it just isn't exposed as data.

What's missing is exactly the two things the prompt asks for:

- **Input**: a way to request "the Nth inversion" *relatively* — without the caller
  pre-computing which absolute note that is. `ChordSpec.Bass` only accepts an absolute
  `Note`, sourced from typed slash-chord syntax.
- **Output**: nothing computes or labels *which* inversion a found voicing is in. A
  plain `Cmaj7` search today can return a voicing with `E` in the bass, and nothing on
  `Voicing` says "that's a first inversion."

### 1.2 What "relative inversion" means here

Standard stacked-thirds numbering, relative to the chord's own tone stack rather than
to any absolute note: inversion 0 = root in the bass, 1 = the chord's 3rd in the bass,
2 = the 5th, 3 = the 7th (only reachable on a four-note-or-larger form). The ordinal
indexes into the chord's *natural* tone order — its `Tones` sorted by scale degree,
**excluding** any tone carrying the `ChordSpec.BassFunction` label (D17's "foreign
slash bass" tone, e.g. the `D` in `C/D`, isn't part of the stack being inverted).

`ChordExpander.ScaleDegreeOf` already parses a function string to a degree — the
ordering this needs already exists, just not exposed for reuse outside `ChordExpander`.

### 1.3 Data model: a new ordering helper, shared by input and output

Both the search-time constraint (1.4) and the always-on label (1.5) need the same
"natural tone order" — so it belongs on `ChordSpec`, not duplicated in both places:

```csharp
// ChordSpec.cs
/// <summary>
/// This chord's tones in stacked-thirds order (root, 3rd, 5th, 7th, 9th, …),
/// excluding a foreign slash bass (BassFunction) — that tone isn't part of the
/// stack an inversion is relative to. Backs both the relative-inversion search
/// constraint and the always-on Voicing.Inversion label (D58).
/// </summary>
public ImmutableArray<ChordTone> NaturalToneOrder =>
    Tones
        .Where(t => t.Function != BassFunction)
        .OrderBy(t => ChordExpander.ScaleDegreeOf(t.Function))
        .ToImmutableArray();
```

(`ChordExpander.ScaleDegreeOf` moves from `internal` to `internal` visible via
`InternalsVisibleTo` it already has for `Dadabe.Core` — no access change needed since
`ChordSpec` and `ChordExpander` are both in `Dadabe.Core.Chord`.)

### 1.4 Input: requesting an inversion

**Rejected: grammar syntax** (e.g. `Cmaj7^1`). It would have to coexist with slash-chord
syntax (`C/E`), which already occupies "say what's in the bass" — two notations for
the same slot invites `Cmaj7/E^1` ambiguity for no real gain, and it complicates
`ChordSymbol`'s round-trip identity (D12) for a feature that is a *search* preference,
not a property of the chord itself. A `Cmaj7` and "a `Cmaj7` played in first inversion"
are the same chord; the inversion is a fact about the voicing, not the symbol.

**Resolved: a `SearchParams` field**, following the precedent already shipped for
`RequireRoot` (2026-09-04: CLI flag → `SearchParams` → `VoicingSearch` → Editor
checkbox):

```csharp
// SearchParams.cs
public sealed record SearchParams(
    int MaxFret,
    int MaxSpan,
    int MinStrings,
    int MaxStrings,
    bool AllowOpen,
    bool AllowBarre,
    bool AllowThumb,
    ImmutableArray<string> Categories,
    bool RequireRoot = false,
    int? RequireInversion = null) : IContentHashable   // <-- new
```

`RequireInversion` joins `RequireRoot` in the `ContentHash` (one more conditional byte
block — `null` hashes as absent, `0..N` as `U8(1)` + the ordinal, matching how `Bass`
is appended to `ChordSpec.ContentHash` today).

Validation: `RequireInversion` must be `< spec.NaturalToneOrder.Length`, and it is a
request error (not silently zero results) to combine it with an explicit slash-chord
`spec.Bass` — the two are different ways of pinning the same slot and one has to lose;
better to reject than silently pick a winner. `VoicingsCommand.Run` and the Editor route
both check this before calling `VoicingSearch.Search`.

### 1.5 Search-time enforcement

`VoicingSearch.TryEmit` already has exactly this shape of check for the absolute case
(`LowestSoundingPitchClassIs`, keyed on pitch class). The relative case is the same
check keyed on **function** instead, which is actually simpler because `FretPosition`
already carries `Function`:

```csharp
// VoicingSearch.cs, alongside the existing spec.Bass check in TryEmit
if (p.RequireInversion is { } inv)
{
    var targetFunction = spec.NaturalToneOrder[inv].Function;
    if (!LowestSoundingFunctionIs(positions, targetFunction)) { return; }
}

private static bool LowestSoundingFunctionIs(ImmutableArray<FretPosition> positions, string function)
{
    var lowestMidi = int.MaxValue;
    string? lowestFn = null;
    foreach (var p in positions)
    {
        if (p.Muted || p.SoundingPitch is not { } pitch) { continue; }
        if (pitch.Midi < lowestMidi) { lowestMidi = pitch.Midi; lowestFn = p.Function; }
    }
    return lowestFn == function;
}
```

No change to `Reachability`, `Classifier`, or `Playability` — the constraint slots in
next to the existing bass check, at the same point in the pipeline, using data that's
already computed.

### 1.6 Output: always-on tracking, independent of whether one was requested

This is the part the prompt calls out as a hard requirement ("always calculated,
tracked, and displayed"), and it's the cheap half of this feature: `Voicing` already
carries `ChordSpec` and `Positions`, so the inversion label is a pure derived property
— no constructor change, no `VoicingSearch.TryEmit` change, no `ContentHash` impact,
following the same pattern as `BassNote`/`TopNote`/`Span` (computed, not stored):

```csharp
// Voicing.cs
/// <summary>
/// Ordinal into ChordSpec.NaturalToneOrder of the function sounding in the
/// bass: 0 = root position, 1 = first inversion, 2 = second, 3 = third.
/// Null when there is no sounded bass (all muted) or the bass is a foreign
/// slash tone (BassFunction) rather than a member of the chord's own stack —
/// that case is reported via InversionLabel instead (D58).
/// </summary>
public int? Inversion
{
    get
    {
        var bassFn = Sounded.OrderBy(p => p.SoundingPitch!.Value.Midi)
            .FirstOrDefault(p => p.SoundingPitch is not null)?.Function;
        if (bassFn is null || bassFn == ChordSpec.BassFunction) { return null; }
        var order = ChordSpec.NaturalToneOrder;
        for (var i = 0; i < order.Length; i++)
        {
            if (order[i].Function == bassFn) { return i; }
        }
        return null;  // bass function not in the natural stack at all (shouldn't happen)
    }
}

private static readonly string[] OrdinalNames =
    ["root position", "1st inversion", "2nd inversion", "3rd inversion", "4th inversion", "5th inversion"];

/// <summary>Human-readable form of <see cref="Inversion"/> for display (D58).</summary>
public string InversionLabel
{
    get
    {
        var bassFn = Sounded.OrderBy(p => p.SoundingPitch!.Value.Midi)
            .FirstOrDefault(p => p.SoundingPitch is not null)?.Function;
        if (bassFn is null) { return "—"; }
        if (bassFn == ChordSpec.BassFunction) { return $"slash ({BassNote})"; }
        var inv = Inversion;
        return inv is { } i && i < OrdinalNames.Length ? OrdinalNames[i] : $"inversion {inv}";
    }
}
```

### 1.7 Scoring-system impact

The honest assessment: **inversion is a classification/labeling concern, not a new
comfort penalty.** Physical difficulty is already fully explained by span, finger
assignment, and barre placement (D15/D54) — none of that changes because a 5th
happens to be in the bass instead of the root. Adding an inversion-specific term to
`ComputeComfort` would double-count difficulty that the existing rules already price
in via the actual fret/finger geometry of whatever shape realizes that inversion.

Two real (smaller) interactions, both handled by composition rather than new code:

- **`RequireRoot` + `RequireInversion`** compose without conflict — requiring the root
  present (anywhere) and requiring the 5th in the bass are independent constraints
  (`requiredFunctions.Add("1")` and the bass-function check run separately in
  `TryEmit`).
- **Voice leading** (`VoiceLeadSolver`) is not changed by this design. A smooth bass
  line that prefers a particular inversion at each step is real and desirable, but is
  new solver behavior, not a data-model gap — flagged as future work, not in scope
  here.

### 1.8 UI and output surface

Same three layers `RequireRoot` already touches:

| Layer | Change |
| --- | --- |
| `Program.cs` | New `--inversion <n>` CLI option (`Option<int?>`), threaded into `SearchParams.RequireInversion` next to `requireRootOption`, on both the `voicings` and `voice-lead` commands. |
| `Mappings.cs` `ToDto` | `VoicingDto` gains `Inversion` (`int?`) and `InversionLabel` (`string`), read straight off the new `Voicing` properties. |
| `schemas/voicings.schema.json` | `$defs.voicing.properties` gains `"inversion": {"type": ["integer","null"], "minimum": 0}` and `"inversionLabel": {"type": "string"}`, both added to `required` — "always calculated" means the schema should not treat them as optional. |
| `Dadabe.Editor/Slices/VoicingOptionsFields.cshtml` | New control alongside the existing checkboxes: `<wa-select label="Inversion" name="inversion">` with options `Any` (default, `RequireInversion` unset), `Root`, `1st`, `2nd`, `3rd`. |
| `Dadabe.Editor/Routes/VoicingRoutes.cs` | Parse `inversion` the same way `requireRoot` is parsed today; pass through to `SearchParams`. |
| `Models.cs` | `VoicingRow` and `VoicingFragmentRow` each gain an `InversionLabel` (`string`) field. |
| `VoicingsResult.cshtml` / `VoicingFragment.cshtml` | New `Inversion` column next to `Structure`, rendered plainly (no glossary lookup needed — the label is already human-readable, unlike `Structure`'s category codes). |

### 1.9 Open questions

- **[OQ]** Extended chords (9th/11th/13th forms) have more than four tones in
  `NaturalToneOrder`, so inversions 4/5/6 exist mechanically but are rarely called
  that in practice (nobody says "the fourth inversion of C13"). Recommend capping the
  UI's dropdown at 3rd and leaving `--inversion 4` etc. reachable only via the CLI/API
  for the rare caller who wants it — `OrdinalNames` above already covers up to 5th
  defensively so the API never returns a raw `$"inversion {n}"` fallback for a normal
  seventh-chord search.
- **[OQ]** Whether a requested-but-unreachable inversion (e.g. `--inversion 3` on a
  triad, which has no 7th to invert to) should be a hard validation error (matches
  1.4's slash-bass conflict handling) or an empty result set with a warning (matches
  the existing slash-bass-unreachable pattern in `VoicingsCommand.Run`, which emits a
  warning rather than erroring). **Recommend the warning path**, for consistency with
  that existing precedent — but the ordinal-out-of-range case (`--inversion 3` on a
  triad, which will never have a 3rd tone in `NaturalToneOrder`) should still be a
  request-validation error, since it's a caller mistake rather than "no voicing found
  it," whereas the reachable-but-not-on-this-tuning case should warn.

---

## 2. Step-by-step implementation plan

1. **`ChordSpec.NaturalToneOrder`** (§1.3) — add the property; unit tests over a
   triad, a seventh chord, and a chord with a foreign slash bass (confirm the foreign
   tone is excluded).
2. **`SearchParams.RequireInversion`** (§1.4) — add the field, default `null`, extend
   `ContentHash`; update `SearchParams.Default`.
3. **`VoicingSearch` inversion constraint** (§1.5) — add `LowestSoundingFunctionIs` and
   the `TryEmit` check; validate `RequireInversion < NaturalToneOrder.Length` and the
   mutual-exclusion with `spec.Bass` at the call site (`VoicingsCommand.Run` /
   `VoiceLeadCommand`), matching where `spec.Bass`-unreachable warnings already live.
4. **`Voicing.Inversion` / `InversionLabel`** (§1.6) — derived properties, no
   constructor change. Unit tests: root position, each inversion of a seventh chord,
   an all-muted voicing (`Inversion` is `null`), a slash-bass voicing (label reads
   `"slash (D)"` style).
5. **CLI**: `--inversion` option on `voicings` and `voice-lead` (`Program.cs`); wire to
   `SearchParams.RequireInversion`.
6. **`Mappings.cs`**: `VoicingDto` gains `Inversion`, `InversionLabel`.
7. **`schemas/voicings.schema.json`**: add the two new required properties
   (`inversion`, `inversionLabel` — the `inversion` request param is `input`, not
   `data`, and doesn't need a schema change since `input` is typed as an open
   `object`). Run schema validation (`--validate-schema`) against a sample voicings
   response before merging.
8. **Editor**: `VoicingRoutes.cs` parses `inversion` from the form; `SongHandResolver`/
   `SongService` are untouched (both are per-song *hand-model* overrides, not
   per-search params — inversion is request-scoped, not song-scoped).
9. **Editor UI**: `VoicingOptionsFields.cshtml` gets the inversion `wa-select`;
   `Models.cs` row types gain the new field; `VoicingsResult.cshtml`/
   `VoicingFragment.cshtml` get the new table column.
10. **Manual verification**: run the Editor, search a seventh chord with each
    `--inversion`/dropdown value and confirm the returned voicings' `InversionLabel`
    matches what was requested.
11. **Docs**: fold this document's decision into `docs/chord-grammar.md` (a short
    cross-reference note, the way D57 references the strict/loose split).

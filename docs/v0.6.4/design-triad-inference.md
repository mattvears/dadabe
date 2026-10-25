# Dadabe v0.6.4 — Design doc: contextual triad inference for PLR

## Overview

**Triad inference (D62, extends D48 and D53).** PLR only acts on major and minor
triads. Before this change a chord with no third (`D5/A`, `Dsus4`, `D7sus4`) was
skipped by the `plr` transform and drawn without neighbors on the PLR graph, even
when the progression made its implied third obvious. `D5/A` between `Bm` and `G` in
D major is a D major chord in all but voicing.

D62 reads the implied triad out of such a chord from its context, applies PLR to
that triad, and keeps the original's power-chord shape, suspension, extensions and
bass as separate metadata. It is on by default and can be turned off.

Decisions continue from D61. The new decision here is D62.

---

## 1. Algorithm (D62)

`Dadabe.Core.Transform.TriadInference` reads every chord of a progression at once
(the progression is the context):

1. **Analyze.** Root, quality, pitch content (from `ChordExpander`), bass, and
   whether the chord's stacked tones include a `3` or `b3`.
2. **Candidates.**
   - A chord with a third and a major/minor core: its core (`Cmaj7` → `C`), kind
     `Written` for a bare triad and `Core` otherwise. No inference needed.
   - A chord with no third whose family is major, minor, `5`, `sus2` or `sus4`:
     the major and minor triads on its root.
   - Anything else (dim, aug): no reading (`None`).
3. **Score.** Each candidate's third earns evidence:

   | Evidence                                          | Weight            |
   | ------------------------------------------------- | ----------------- |
   | The third already sounds in the chord (`D5/F#`)   | 3.0               |
   | The third is in a given key (song key, picked)    | 2.0               |
   | The third is in the best-fit key(s)               | 1.0 × share       |
   | The third is in the melody over the chord         | 1.5               |
   | The third sounds in an adjacent chord             | 1.0               |
   | The third sounds in a chord two away              | 0.5               |

   *Best-fit keys* are the major/minor keys whose scales leave out the fewest of
   the progression's tones. Ties are kept, and the weight is the share of tied keys
   that contain the third. So `D5 G5 A5`, which fits C major exactly as well as
   G major, gets no key evidence either way. `KeyInference.InferKey` isn't used
   here: it scores roots only and breaks ties by loop order, which would pick F
   or F♯ arbitrarily.
4. **Decide.** The top candidate wins if its score is positive and leads the other
   by at least 0.5 (`Inferred`). Otherwise the reading is `Ambiguous` and the chord
   is treated as before (skipped / no neighbors).
5. **Retain.** `RetainedColor` records the non-triad quality (`5`, `sus4`, `maj7`),
   extensions, alterations and bass. PLR moves the triad only; these are reported,
   not applied. Re-applying them to the moved triad (what is a "power-chord F♯m"
   with an A bass?) is a voicing question left to the user.

Inference is deterministic: fixed weights, candidates ordered major-first on ties.
The melody input exists in the Core API but nothing supplies it yet, because songs
store no melody.

## 2. `plr` transform

- New param `infer` (default on). `infer=false` (also `off`, `no`, `0`) restores
  the old behavior: only bare triads are moved.
- Strict mode (D54) never infers, like every other approximation.
- A `key` param (or the request key override) counts as a given key.
- A bare triad is unchanged. `Cmaj7` → `C` → move, note kind `approximated`.
  `D5/A` → `D` → move, note kind `inferred` with the evidence and the retained
  metadata. Ambiguous or dim/aug chords are `skipped` with the reason.
- CLI: `--chain "plr:op=L;infer=false"`.
- `PlrTransform` now takes the `ChordGrammar` (for the expander).

## 3. PLR graph

- `GET {view}/plr?key=&infer=`. Key precedence: picked key, then the song's
  `key` (section views; free text like `F minor` is read by
  `ModalInterchange.TryParseKeyName`), then best-fit keys.
- Inferred chords draw as `D5/A → D` with a dashed outline; their neighbors and
  step paths use the inferred triad. The tooltip gives the rationale.
- Ambiguous chords stay inert with the note "major or minor? not enough context".
- A "Triad inference" panel under the graph lists, for each chord without a third:
  the analysis, both candidates with score and evidence, the decision, and the kept
  metadata. The header shows the key context used.
- Pickers: "Triad inference" (On/Off) and "Key" (song key or inferred, or any of
  the 24 keys). Each includes the other's value, and a picked key survives turning
  inference off and on.
- With inference off the graph matches the previous behavior exactly, including
  `C7sus4` acting as `C` through its quality's core.

The Tonnetz and modal-grid views are unchanged.

## 4. Files

- `src/Dadabe.Core/Transform/TriadInference.cs` (new).
- `src/Dadabe.Core/Transform/QualityTransforms.cs` — `PlrTransform` inference.
- `src/Dadabe.Core/Transform/TransformParams.cs` — `GetBool`.
- `src/Dadabe.Core/Transform/ModalInterchange.cs` — `TryParseKeyName`.
- `src/Dadabe.Core/Transform/NeoRiemannian.cs`, `TransformCatalog.cs` — wiring.
- `src/Dadabe.Editor/Services/PlrGraphBuilder.cs`, `Routes/ProgressionRoutes.cs`,
  `Slices/Models.cs`, `Slices/PlrGraph.cshtml`, `wwwroot/app.css`.
- Tests: `TriadInferenceTests.cs` (new), `PlrTests.cs`, `TransformGuardTests.cs`,
  `PlrGraphBuilderTests.cs`, E2E `PlrGraphTests.cs`.

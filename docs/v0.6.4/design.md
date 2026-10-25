# Dadabe v0.6.4 — Design doc: key-hypothesis next-chord prediction

## Overview

**Key-hypothesis prediction (D61, replaces the D24 candidate table, reworks D33)**.
`NextChordPredictor` used a hand-written table of 5–7 moves per chord-quality family,
always read the input chord as the tonic, and spelled every root with flats. In
practice:

- Asking for 50 next chords after `D` returned 7, none of them a 7th, sus, add9 or
  power chord, despite the grammar supporting all of them.
- `D → G` scored only as I → IV in D. The equally strong reading, V → I in G, did
  not exist.
- Context could only reweight those 7 candidates (×1.4 / ×1.0 / ×0.7), never add one.
- The iii of D came out as `Gbm`.

Decisions continue from D60. The new decision here is D61.

---

## 1. Model (D61)

1. **Key hypotheses.** For each of the 24 major/minor keys, each degree whose root
   matches the input's root and whose kind fits the input's shape is a hypothesis.
   Degrees cover the diatonic chords, common borrowed chords (bVII, bVI, bIII, iv in
   major; IV, bII in minor), the harmonic-minor V and vii°, and secondary dominants
   (V/V, V/vi, V/ii, V/IV).
2. **Weights.** hypothesis = mode prior (major 1.0, minor 0.8) × degree prior (how
   likely an isolated chord of that kind plays that role: I 1.0, IV/V 0.6, bVII 0.12, …)
   × role fit (e.g. a maj7 chord fits I/IV fully but V only at 0.1; a dominant 7th
   fits V at 1.2; a m7 fits ii at 1.4).
3. **Transitions.** Each degree has a corpus-informed row of target degrees
   (`I → V .26, IV .22, vi .16, …`; `V → I .50, vi .18, …`). A same-degree target is a
   colour change on the same root. The exact input chord is skipped.
4. **Variants.** Each target expands into realistic qualities with weights: major
   (triad, maj7, add9, 5, sus2, sus4, 6, 7, maj9), dominant-function major (adds 7,
   7sus4, 9, 13), minor (m, m7, madd9, m9, 5, sus2, m6, m11), diminished (dim, m7b5,
   dim7), secondary dominant (7, triad, 9, 7b9). Every emitted symbol parses with the
   default grammar (tested).
5. **Colour bias.** The input's colour carries over: 7th → 7ths ×2.2 (triads ×0.7),
   power chord → power chords ×5, sus/add/6/extension → colour variants ×1.6.
6. **Sum, then softmax.** Contributions sum per `(root pc, suffix)`. Probability =
   softmax(log(mass) / T), where T is the clamped entropy, so T = 1 is the model's own
   distribution.

## 2. Context (reworks D33)

`InferKey`'s single-key, ≥ 50%-coverage gate is replaced by a soft weight per key
hypothesis: `exp(8·(fit − 1))`. `fit` is the recency-weighted (`1 + 0.2·i`, later chords
heavier) fraction of context chords matching a degree of the key (diatonic 1, borrowed
or secondary 0.5), plus 0.1 when the context starts or ends on the tonic. A diatonic
context collapses the prediction onto its key. An ambiguous one (G–D) keeps both
readings. A chromatic one weights all keys down about evenly.

`KeyInference` itself is unchanged: transforms and the song key display still use it.

## 3. Spelling

- The hypothesised tonic is letter-walked back from the input root, so the user's
  spelling survives (`C#` as V → F# major). It falls back to a conventional key name
  past ±1 accidental or seven sharps/flats.
- Degree roots are letter-walked from the tonic (`F#m` in D), respelled plainly on a
  double accidental or E#/B#/Cb/Fb.
- A candidate merged from several keys takes its strongest reading's spelling, then
  flips single accidentals to the direction of the input + context roots
  (`C#` → `D#`, not `Eb`).

## 4. Output

`NextChordCandidate` gains `Reason` (the strongest single reading, e.g.
`V → I in G major`). The CLI emits it as the schema's existing `reasons` array, which
is additive. The Editor's Predictions table shows it in a "Reading" column.
Probabilities are over the full candidate set, so a top-N slice sums to ≤ 1.

## 5. Files

- `src/Dadabe.Core/Chord/NextChordPredictor.cs` — rewrite.
- `src/Dadabe.Cli/Commands/PredictCommand.cs` — map `Reason` → `reasons`.
- `src/Dadabe.Editor/Routes/PredictionRoutes.cs`, `Slices/Models.cs`,
  `Slices/PredictionsResult.cshtml` — "Reading" column.
- `tests/Dadabe.Core.Tests/Chord/NextChordPredictorTests.cs` (new),
  `ContextWeightedPredictionTests.cs` (updated).

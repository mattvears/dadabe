# Dadabe v0.6.3 — Design doc: open-position comfort modeling

## Overview

Split out of `docs/v0.6.1/design.md`, which originally covered this alongside relative
chord inversions (D58, shipped in v0.6.1) as two independent asks in the same document.
Open-position comfort modeling is unrelated in scope and touches a different part of the
codebase (`Voicing.ComputeComfort`/`BarrePenalty` rather than `ChordSpec`/`VoicingSearch`),
so it moves to its own release rather than riding along.

**Open-position comfort modeling (D59, extends D54)** — the D54 biomechanics penalties
(v0.5.3) score how hard a shape is to *fret*; they don't credit what a shape gets for
free by using open strings. This document audits which of the relevant comfort criteria
are already covered and which are covered but under-weighted, then adjusts
`ComputeComfort` accordingly. (Acoustic modeling — open-string sustain and sympathetic
resonance — is a separate axis entirely and is deferred; see `docs/future.md`.)

Decisions continue from D58 (`docs/v0.6.1/design.md` — relative chord inversions). The
new decision here is D59.

---

## 1. Open-position ("cowboy chord") comfort modeling (D59, extends D54)

### 1.1 What D54 already covers

`Voicing.ComputeComfort` (v0.5.3, D54) is a deduction-only model starting at `1.0`:
span, interior/isolated mutes, barre cost, lowest-fret, plus the four biomechanics
rules (hand-angle, tendon-interdependence, arch, abduction). Auditing it against each
relevant comfort criterion (the acoustics criteria — open-string sustain and
sympathetic resonance — are deferred; see `docs/future.md`):

| Criterion | Status |
| --- | --- |
| Neutral wrist angle, frets 1–3 | **Partially covered.** `- 0.05 * (lowestFret/maxFret)` rewards low frets, but linearly and weakly, and it only looks at the *lowest fretted* note — it does not recognize "everything in this shape sits in the neutral zone" as its own thing. |
| Ulnar deviation / tendon strain, high-fret barres | **Covered but under-weighted.** `BarrePenalty`'s `high` term already scales barre cost up past `EasyBarreFret` (5). `HighBarreSurcharge` (0.05) is small relative to `NutBarreSurcharge` (0.18) — the model currently worries far more about barring at the nut than barring in an awkward high position, which is backwards for sustained ulnar deviation. |
| "Zero-resistance" nut clamping | **Implicitly true, not rewarded.** An open string is simply absent from `Fingering.Assignments` — it already costs nothing. But "costs nothing" and "is credited for the isometric effort a fretted equivalent would have cost" are different things, and the ask is for the latter. |

### 1.2 Comfort adjustments (biomechanics — extends D54, same function)

Three changes to `ComputeComfort`/`BarrePenalty`, all deductions or bonuses on the
existing `Comfort` scale — these stay biomechanical, so they belong in the existing
function rather than a new one:

```csharp
// Voicing.cs — new constants alongside the existing D54 ones
/// <summary>Flat bonus when every fretted note sits in the neutral-wrist zone (frets 1-3).</summary>
private const double NeutralZoneBonus = 0.05;

/// <summary>Bonus per open string, crediting the nut's clamping force against isometric index-finger strain.</summary>
private const double OpenStringBonusPerString = 0.015;

/// <summary>Cap on the total open-string bonus — reward the advantage without letting an all-open chord dominate comparisons against genuinely harder shapes elsewhere in a result set.</summary>
private const double OpenStringBonusCap = 0.06;
```

1. **Neutral-zone bonus.** In `ComputeComfort`, when `highestFret > 0 && highestFret <=
   3`, add `NeutralZoneBonus` outright, rather than relying solely on the existing
   linear `lowestFret` term. This is what makes a first-position `E`, `A`, or `C` shape
   score distinctly better than the linear span/fret terms alone would credit — this
   zone is *qualitatively* different (straight wrist), not just quantitatively lower on
   a continuous scale.
2. **Open-string bonus.** Add `Math.Min(OpenStringBonusPerString * OpenStrings,
   OpenStringBonusCap)`. This is the explicit form of "the nut absorbs the clamping
   force" — today that advantage only shows up as an *absence* of penalty; this makes
   it a present, comparison-visible reward, which is the actual ask ("verify comfort
   scoring **rewards**...", not "verify it doesn't penalize").
3. **Rebalance the barre-height surcharge.** `HighBarreSurcharge` (0.05) is smaller
   than the nut surcharge for a reason that no longer fully holds once ulnar deviation
   is taken seriously as its own failure mode distinct from nut-tightness. Recommend
   raising it to **0.10** and, more importantly, scaling it by span the same way
   `WideBarreSurcharge` scales by width — a high partial barre is routine, a high
   *wide* barre under sustained flexor tension is the case actually being flagged:
   ```csharp
   var high = HighBarreSurcharge * Math.Clamp(
       (barre.Fret - EasyBarreFret) / (double)Math.Max(1, maxFret - EasyBarreFret), 0.0, 1.0)
       * (1.0 + 0.5 * Math.Clamp((width - 2) / 4.0, 0.0, 1.0));
   ```

All three are additive/small and clamp-compatible with the existing `Math.Clamp(raw,
0.0, 1.0)` at the end of `ComputeComfort` — no change to that clamp or to the function
signature (bonuses just make `raw` larger before the same clamp applies).

### 1.3 Open questions / future work

- **[OQ]** Exact constants above (`NeutralZoneBonus`, `OpenStringBonusPerString`) are
  first-pass estimates in the same spirit as D54's original constants — they should be
  tuned against a corpus of known-good open voicings (E, A, C, D, G major/minor in
  standard tuning) the way D54's four rules were validated, not treated as final.
- Acoustic modeling (open-string sustain/energy, sympathetic resonance / harmonic
  clarity) is out of scope for this release — see `docs/future.md`.

---

## 2. Step-by-step implementation plan

1. **`Voicing.ComputeComfort` adjustments** (§1.2) — neutral-zone bonus, open-string
   bonus, rebalanced `HighBarreSurcharge`; update/extend existing D54 comfort unit
   tests, since the rebalance changes expected values for existing barre-chord fixtures
   — re-run and re-baseline `tests/Dadabe.Fretboard.Tests` before merging.
2. **Manual verification**: run the Editor, search a first-position open chord (`E`,
   `A`, `C`, `D`, `G`) and confirm the neutral-zone `Comfort` bonus reads high relative
   to an equivalent barre voicing of the same chord further up the neck.
3. **Docs**: fold this document's decision into `docs/chord-grammar.md` (a short
   cross-reference note, the way D57 references the strict/loose split).

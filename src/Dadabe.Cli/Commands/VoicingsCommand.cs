using System.Collections.Immutable;
using Dadabe.Cli.Io;
using Dadabe.Core.Chord;
using Dadabe.Fretboard;
using static Dadabe.Cli.Commands.Mappings;
using Environment = Dadabe.Fretboard.Environment;
using NextChordPredictor = Dadabe.Core.Chord.NextChordPredictor;

namespace Dadabe.Cli.Commands;

/// <summary>
/// <c>dadabe voicings &lt;chord&gt; [options]</c>: enumerate all musically
/// meaningful playable voicings of <c>chord</c> on <c>tuning</c> within the
/// hand model's geometric envelope, then write them to <see cref="Environment.Output"/>.
/// </summary>
public static class VoicingsCommand
{
    public static void Run(
        Environment env,
        string chordSymbol,
        string tuningName,
        SearchParams searchParams,
        int limit,
        int topN = 0,
        double entropy = 0.5,
        double minComfort = 0.0,
        bool validateSchema = false)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(chordSymbol);
        ArgumentNullException.ThrowIfNull(tuningName);
        ArgumentNullException.ThrowIfNull(searchParams);

        var parser = new ChordParser(env.Catalogs.ChordGrammar);
        var expander = new ChordExpander(env.Catalogs.ChordGrammar);

        var symbol = parser.Parse(chordSymbol);
        var spec = expander.Expand(symbol);
        var tuning = ResolveTuning(env, tuningName);

        ValidateRequireInversion(searchParams, spec, chordSymbol);

        var set = VoicingSearch.Search(spec, tuning, env.HandModel, searchParams, env.Catalogs.VoicingCategories, version: env.Version);

        var warnings = new List<string>();
        if (spec.Bass is { } bass && set.Voicings.IsEmpty)
        {
            warnings.Add(
                $"No playable voicing on {tuning.Name} places {bass} in the bass; " +
                $"try '{symbol.Root}{symbol.Quality}' without the slash bass, or widen the search.");
        }
        if (searchParams.RequireInversion is { } reqInv && set.Voicings.IsEmpty)
        {
            warnings.Add(
                $"No playable voicing on {tuning.Name} has inversion {reqInv} of '{chordSymbol}' in the bass; " +
                "try a different inversion, or widen the search.");
        }

        var voicings = set.Voicings;
        if (minComfort > 0.0)
            voicings = voicings.Where(v => v.Comfort >= minComfort).ToImmutableArray();
        if (limit > 0 && voicings.Length > limit)
            voicings = voicings[..limit];

        var nextChords = NextChordPredictor.Predict(spec, topN, entropy)
            .Select(c => new NextChordDto(c.Symbol, c.Probability))
            .ToList();

        var payload = new VoicingsPayload(
            Chord: ToDto(spec, symbol, chordSymbol),
            Tuning: ToDto(tuning),
            Voicings: voicings.Select(ToDto).ToList(),
            NextChords: nextChords);

        var envelope = new Envelope<VoicingsPayload>(
            Tool: JsonEnvelope.ToolName,
            Version: JsonEnvelope.ToolVersion,
            SchemaVersion: JsonEnvelope.SchemaVersion,
            Command: "voicings",
            Input: JsonEnvelope.BuildInput(env.HandModel, chord: chordSymbol, tuning: tuningName),
            Data: payload,
            Warnings: warnings);

        JsonEnvelope.Write(envelope, env.Output);

        if (validateSchema)
        {
            JsonEnvelope.ValidateSchema(envelope, "voicings", env.WorkingDirectory, env.Output);
        }
    }

    /// <summary>
    /// Rejects a <c>--inversion</c> request that can never be satisfied by construction
    /// (D58): combined with an explicit slash-chord bass (both pin the same slot, and
    /// one has to lose — better to reject than silently pick a winner), or an ordinal
    /// past the end of the chord's own tone stack (a caller mistake, not "no voicing
    /// found it" — that case is a warning instead, once the search actually runs).
    /// </summary>
    internal static void ValidateRequireInversion(SearchParams searchParams, ChordSpec spec, string chordSymbol)
    {
        if (searchParams.RequireInversion is not { } inv) { return; }

        if (spec.Bass is not null)
        {
            throw new FormatException(
                "--inversion cannot be combined with a slash-chord bass — they are two different ways of " +
                "pinning what's in the bass; drop one.");
        }
        if (inv < 0 || inv >= spec.NaturalToneOrder.Length)
        {
            throw new FormatException(
                $"--inversion {inv} is out of range for '{chordSymbol}': it has {spec.NaturalToneOrder.Length} " +
                $"invertible tone(s) (0..{spec.NaturalToneOrder.Length - 1}).");
        }
    }

    internal static Dadabe.Core.Tuning ResolveTuning(Environment env, string tuningNameOrSpec)
    {
        if (env.Catalogs.Tunings.TryGet(tuningNameOrSpec, out var named))
        {
            return named!;
        }
        if (tuningNameOrSpec.Contains(',', StringComparison.Ordinal))
        {
            return Dadabe.Core.Tuning.ParseSpec(tuningNameOrSpec);
        }
        throw new FormatException($"Unknown tuning '{tuningNameOrSpec}' (not a named tuning and not a comma spec).");
    }
}

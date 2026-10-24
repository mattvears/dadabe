using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Dadabe.Editor.E2E.Tests;

/// <summary>
/// Plain-HTTP Arrange helpers for seeding data through the app's own routes
/// (never by writing into <c>DataRoot</c> directly, so a schema change to a
/// song/prediction JSON file breaks a test here rather than silently drifting
/// out of sync with what the app actually accepts). Not testing these routes
/// themselves — that's SongsTests/PredictionsTests' job — just using them to
/// get a test into the state a UI interaction should start from.
/// </summary>
public static partial class TestData
{
    /// <summary>Creates a song and returns its slug (deterministic — matches DataStore.ToSlug).</summary>
    public static async Task<string> CreateSongAsync(HttpClient http, string name, string? tuning = null)
    {
        var form = new Dictionary<string, string> { ["name"] = name };
        if (tuning is not null) { form["tuning"] = tuning; }
        using var response = await http.PostAsync("/api/songs", new FormUrlEncodedContent(form));
        response.EnsureSuccessStatusCode();
        return ToSlug(name);
    }

    /// <summary>Adds a section to a song and returns its (server-generated, random) id.</summary>
    public static async Task<string> AddSectionAsync(HttpClient http, string slug, string name)
    {
        using var response = await http.PostAsync(
            $"/api/songs/{slug}/sections", new FormUrlEncodedContent(new Dictionary<string, string> { ["name"] = name }));
        response.EnsureSuccessStatusCode();

        var optionsHtml = await http.GetStringAsync($"/api/songs/{slug}/sections/options");
        var match = Regex.Match(optionsHtml, $"""<wa-option value="([^"]+)">{Regex.Escape(name)}</wa-option>""");
        if (!match.Success)
        {
            throw new InvalidOperationException($"Section '{name}' not found in options after creating it: {optionsHtml}");
        }
        return match.Groups[1].Value;
    }

    /// <summary>Creates a saved progression and returns its slug (deterministic — matches DataStore.ToSlug).</summary>
    public static async Task<string> CreateProgressionAsync(HttpClient http, string name, IEnumerable<string> chords)
    {
        var form = new List<KeyValuePair<string, string>> { new("name", name) };
        form.AddRange(chords.Select(c => new KeyValuePair<string, string>("chords", c)));
        using var response = await http.PostAsync("/api/progressions", new FormUrlEncodedContent(form));
        response.EnsureSuccessStatusCode();
        return ToSlug(name);
    }

    /// <summary>Adds an unpinned chord slot to a section.</summary>
    public static async Task AddSlotAsync(HttpClient http, string slug, string sectionId, string symbol, int beats = 4)
    {
        using var response = await http.PostAsync(
            $"/api/songs/{slug}/sections/{sectionId}/slots",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["symbol"] = symbol, ["beats"] = beats.ToString(CultureInfo.InvariantCulture) }));
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Creates a saved prediction request and returns its slug.</summary>
    public static async Task<string> CreatePredictionAsync(HttpClient http, string name, string chord)
    {
        var form = new Dictionary<string, string> { ["name"] = name, ["chord"] = chord };
        using var response = await http.PostAsync("/api/predictions", new FormUrlEncodedContent(form));
        response.EnsureSuccessStatusCode();
        return ToSlug(name);
    }

    /// <summary>Voicing-options form fields matching VoicingOptionsFields.cshtml's own defaults.</summary>
    public static Dictionary<string, string> DefaultSearchParams => new()
    {
        ["frets"] = "15",
        ["span"] = "4",
        ["minStrings"] = "3",
        ["maxStrings"] = "6",
        ["allowOpen"] = "true",
        ["allowBarre"] = "true",
        ["requireRoot"] = "true",
        ["requireAllTones"] = "true",
        ["cat_power"] = "power",
        ["cat_triad"] = "triad",
        ["cat_shell"] = "shell",
        ["cat_drop2"] = "drop-2",
        ["cat_drop3"] = "drop-3",
        ["cat_spread"] = "spread",
    };

    /// <summary>
    /// Runs a voicing search and returns the first result's comfort/structure/positions —
    /// everything <see cref="PinVoicingAsync"/> needs to pin a real, playable shape rather
    /// than a hand-authored one that might not round-trip through a later re-search.
    /// </summary>
    public static async Task<(int ComfortPct, string Structure, string PositionsJson)> SearchFirstVoicingAsync(
        HttpClient http, string chord, string tuning, IReadOnlyDictionary<string, string>? searchParams = null)
    {
        var form = new Dictionary<string, string>(searchParams ?? DefaultSearchParams)
        {
            ["chord"] = chord,
            ["tuning"] = tuning,
            ["tuningName"] = tuning,
            ["limit"] = "50",
            ["topN"] = "0",
            ["entropy"] = "0.5",
        };
        using var response = await http.PostAsync("/api/voicings/run", new FormUrlEncodedContent(form));
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();

        var comfort = Regex.Match(html, "data-comfort=\"(\\d+)\"");
        var structure = Regex.Match(html, "data-structure=\"([^\"]+)\"");
        var positions = Regex.Match(html, "data-positions='([^']+)'");
        if (!comfort.Success || !structure.Success || !positions.Success)
        {
            throw new InvalidOperationException($"No voicing found for '{chord}' in tuning '{tuning}'.");
        }
        return (
            int.Parse(comfort.Groups[1].Value, CultureInfo.InvariantCulture),
            structure.Groups[1].Value,
            WebUtility.HtmlDecode(positions.Groups[1].Value));
    }

    /// <summary>Pins a voicing (as returned by <see cref="SearchFirstVoicingAsync"/>) into a section.</summary>
    public static async Task PinVoicingAsync(
        HttpClient http, string slug, string sectionId, string symbol, int comfortPct, string structure, string positionsJson)
    {
        var form = new Dictionary<string, string>
        {
            ["slug"] = slug,
            ["sectionId"] = sectionId,
            ["symbol"] = symbol,
            ["beats"] = "4",
            ["comfortPct"] = comfortPct.ToString(CultureInfo.InvariantCulture),
            ["structure"] = structure,
            ["positions"] = positionsJson,
        };
        using var response = await http.PostAsync("/api/songs/pin", new FormUrlEncodedContent(form));
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Mirrors DataStore.ToSlug — see that file for the canonical rule.</summary>
    private static string ToSlug(string name) =>
        NonSlugCharsRegex().Replace(name.ToLowerInvariant().Trim(), "-").Trim('-');

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlugCharsRegex();
}

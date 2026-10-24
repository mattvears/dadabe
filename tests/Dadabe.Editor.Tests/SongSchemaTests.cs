using System.Text.Json.Nodes;
using Dadabe.Editor.Services;
using FluentAssertions;
using Json.Schema;
using Microsoft.Extensions.Configuration;

namespace Dadabe.Editor.Tests;

/// <summary>
/// Pins <c>schemas/song.schema.json</c> to what <see cref="SongService"/>
/// actually writes, so the schema can't drift from the stored format.
/// </summary>
public class SongSchemaTests : IDisposable
{
    private static readonly JsonSchema Schema = JsonSchema.FromFile(Path.Combine(RepoRoot(), "schemas", "song.schema.json"));

    private readonly string _tempRoot;
    private readonly DataStore _store;
    private readonly SongService _songs;

    public SongSchemaTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "dadabe-song-schema-test-" + Guid.NewGuid().ToString("N"));
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DataRoot"] = _tempRoot })
            .Build();
        _store = new DataStore(config);
        _songs = new SongService(_store);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot)) { Directory.Delete(_tempRoot, recursive: true); }
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void A_song_written_by_SongService_validates()
    {
        _songs.Create("Full Song", "STANDARD", "F minor", 96, beatsPerBar: 3);
        _songs.Update("full-song", "Full Song", "STANDARD", "F minor", 96,
            new SongHand(12, 4, 3, 6, true, true, false, ["spread", "close"], RequireRoot: true));
        var (_, _, section) = _songs.AddSection("full-song", "verse");
        _songs.AppendSlots("full-song", section!.Id, ["Fm7"], beatsPerSlot: 2);
        _songs.PinSlot("full-song", section.Id, "C7", beats: null,
            new PinnedVoicing(
                [
                    new PinnedPosition(0, 8, false, false),
                    new PinnedPosition(1, 0, false, true),
                    new PinnedPosition(2, null, true, false),
                    new PinnedPosition(3, null, false, true),  // open strings are also stored fret-less
                ],
                71, "spread"),
            new PinProvenance(1, "STANDARD", "hand-model:1:b752495652ff64052ca2bfeb2eb85795"));

        var results = Evaluate(File.ReadAllText(SongPath("full-song")));
        results.IsValid.Should().BeTrue(Describe(results));
    }

    [Fact]
    public void A_legacy_bars_file_validates_before_and_after_migration()
    {
        const string legacy = """
            { "slug": "old", "name": "Old", "sections": [ { "id": "a", "name": "A", "slots": [ { "symbol": "C", "bars": 2 } ] } ] }
            """;
        Evaluate(legacy).IsValid.Should().BeTrue();

        Directory.CreateDirectory(_store.SongsDir);
        File.WriteAllText(SongPath("old"), legacy);
        _songs.AddSection("old", "B");

        var migrated = File.ReadAllText(SongPath("old"));
        migrated.Should().NotContain("\"bars\"");
        var results = Evaluate(migrated);
        results.IsValid.Should().BeTrue(Describe(results));
    }

    [Theory]
    [InlineData("""{ "symbol": "C" }""")]
    [InlineData("""{ "symbol": "C", "beats": 0 }""")]
    [InlineData("""{ "symbol": "C", "beats": 4, "voicing": { "positions": [ { "string": 0, "fret": 3, "muted": false, "open": false } ], "comfortPct": 90, "structure": "close" } }""")]
    [InlineData("""{ "symbol": "C", "beats": 4, "voicing": { "positions": [ { "string": 0, "fret": 3, "muted": true, "open": false } ], "comfortPct": 90, "structure": "close" }, "pinnedUnder": { "modelVersion": 1, "tuning": "DADABE", "handHash": "hand-model:1:ab" } }""")]
    [InlineData("""{ "symbol": "C", "beats": 4, "voicing": { "positions": [ { "string": 0, "fret": 0, "muted": false, "open": false } ], "comfortPct": 90, "structure": "close" }, "pinnedUnder": { "modelVersion": 1, "tuning": "DADABE", "handHash": "hand-model:1:ab" } }""")]
    [InlineData("""{ "symbol": "C", "beats": 4, "voicing": { "positions": [ { "string": 0, "muted": true, "open": true } ], "comfortPct": 90, "structure": "close" }, "pinnedUnder": { "modelVersion": 1, "tuning": "DADABE", "handHash": "hand-model:1:ab" } }""")]
    public void Malformed_slots_are_rejected(string slot)
    {
        // In order: no duration at all, zero length, a voicing without its
        // provenance, a muted string that still carries a fret, a "fretted"
        // string at fret 0, a string both muted and open.
        var song = $$"""{ "slug": "x", "name": "X", "sections": [ { "id": "a", "name": "A", "slots": [ {{slot}} ] } ] }""";
        Evaluate(song).IsValid.Should().BeFalse();
    }

    private string SongPath(string slug) => Path.Combine(_store.SongsDir, slug + ".json");

    private static EvaluationResults Evaluate(string json) =>
        Schema.Evaluate(JsonNode.Parse(json), new EvaluationOptions { OutputFormat = OutputFormat.List });

    private static string Describe(EvaluationResults results) =>
        string.Join("; ", results.Details
            .Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}")));

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < 10; i++)
        {
            if (Directory.Exists(Path.Combine(dir, "schemas")) && Directory.Exists(Path.Combine(dir, "src")))
            {
                return dir;
            }
            var parent = Directory.GetParent(dir)?.FullName;
            if (parent is null || parent == dir) { break; }
            dir = parent;
        }
        throw new InvalidOperationException("Could not locate repo root from " + AppContext.BaseDirectory);
    }
}

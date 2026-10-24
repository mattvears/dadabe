using Dadabe.Editor.Services;
using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace Dadabe.Editor.Tests;

public class SongServiceTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly DataStore _store;
    private readonly SongService _songs;

    public SongServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "dadabe-song-test-" + Guid.NewGuid().ToString("N"));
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
    public void Create_then_get_round_trips()
    {
        var (ok, error) = _songs.Create("My Song", "DADABE", key: null, tempo: 120);
        ok.Should().BeTrue(error);

        var song = _songs.Get("my-song");
        song.Should().NotBeNull();
        song!.Name.Should().Be("My Song");
        song.Tuning.Should().Be("DADABE");
        song.Tempo.Should().Be(120);
        song.Sections.Should().BeEmpty();
    }

    [Fact]
    public void Create_rejects_duplicate_slug()
    {
        _songs.Create("Dup", null, null, null);
        var (ok, error) = _songs.Create("Dup", null, null, null);
        ok.Should().BeFalse();
        error.Should().Contain("already exists");
    }

    [Fact]
    public void Update_changes_fields()
    {
        _songs.Create("Original", "DADABE", null, null);
        var (ok, _) = _songs.Update("original", "Renamed", "STANDARD", "A minor", 90, null);
        ok.Should().BeTrue();

        var song = _songs.Get("original");
        song!.Name.Should().Be("Renamed");
        song.Tuning.Should().Be("STANDARD");
        song.Key.Should().Be("A minor");
        song.Tempo.Should().Be(90);
    }

    [Fact]
    public void Delete_removes_the_song()
    {
        _songs.Create("Gone", null, null, null);
        _songs.Delete("gone").Should().BeTrue();
        _songs.Get("gone").Should().BeNull();
    }

    [Fact]
    public void AddSection_then_AppendSlots_produces_unpinned_slots()
    {
        _songs.Create("Verse Song", "DADABE", null, null);
        var (ok, _, section) = _songs.AddSection("verse-song", "Verse");
        ok.Should().BeTrue();

        _songs.AppendSlots("verse-song", section!.Id, ["Am7", "D7", "Gmaj7"]);

        var song = _songs.Get("verse-song")!;
        var slots = song.Sections.Single().Slots;
        slots.Should().HaveCount(3);
        slots.Should().OnlyContain(s => s.Voicing == null);
    }

    /// <summary>A slot with a null voicing must survive a save/load round trip (v0.5.2 §8 "the slot is the load-bearing shape").</summary>
    [Fact]
    public void Unpinned_slot_survives_save_and_load_round_trip()
    {
        _songs.Create("RT", null, null, null);
        var (_, _, section) = _songs.AddSection("rt", "A");
        _songs.AppendSlots("rt", section!.Id, ["Cmaj7"]);

        var reloaded = _songs.Get("rt")!;
        var slot = reloaded.Sections.Single().Slots.Single();
        slot.Symbol.Should().Be("Cmaj7");
        slot.Voicing.Should().BeNull();
        slot.PinnedUnder.Should().BeNull();
    }

    [Fact]
    public void PinSlot_fills_the_matching_unpinned_slot_rather_than_appending()
    {
        _songs.Create("Pin", null, null, null);
        var (_, _, section) = _songs.AddSection("pin", "A");
        _songs.AppendSlots("pin", section!.Id, ["Cmaj7"]);

        var voicing = new PinnedVoicing([new PinnedPosition(0, 3, false, false)], 90, "triad");
        var provenance = new PinProvenance(1, "DADABE", "hash-1");
        var (ok, error) = _songs.PinSlot("pin", section.Id, "Cmaj7", 1, voicing, provenance);

        ok.Should().BeTrue(error);
        var slots = _songs.Get("pin")!.Sections.Single().Slots;
        slots.Should().HaveCount(1, "pinning should fill the existing unpinned slot, not append a duplicate");
        // PinnedVoicing carries a List<T>, whose default equality inside a record
        // is reference-based — compare structurally instead.
        slots[0].Voicing.Should().BeEquivalentTo(voicing);
        slots[0].PinnedUnder.Should().Be(provenance);
    }

    [Fact]
    public void ReplaceSectionChords_keeps_lengths_and_only_the_pins_of_unchanged_chords()
    {
        _songs.Create("Replace", null, null, null);
        var (_, _, section) = _songs.AddSection("replace", "A");
        _songs.AppendSlots("replace", section!.Id, ["C", "F", "G"], beatsPerSlot: 2);
        var voicing = new PinnedVoicing([new PinnedPosition(0, 3, false, false)], 90, "triad");
        var provenance = new PinProvenance(1, "DADABE", "hash-1");
        _songs.PinSlot("replace", section.Id, "C", null, voicing, provenance, slotIndex: 0);
        _songs.PinSlot("replace", section.Id, "F", null, voicing, provenance, slotIndex: 1);

        var (ok, error) = _songs.ReplaceSectionChords("replace", section.Id, ["C", "Fm", "G", "Am"]);

        ok.Should().BeTrue(error);
        var slots = _songs.Get("replace")!.Sections.Single().Slots;
        slots.Select(s => s.Symbol).Should().Equal("C", "Fm", "G", "Am");
        slots.Select(s => s.Beats).Should().Equal(2, 2, 2, SongModel.DefaultBeatsPerBar);
        slots[0].Voicing.Should().NotBeNull("C is unchanged, so its pinned shape still fits");
        slots[1].Voicing.Should().BeNull("F became Fm, so the F shape no longer applies");
        slots[1].PinnedUnder.Should().BeNull();
    }

    [Fact]
    public void SetSlotBeats_changes_only_the_length()
    {
        _songs.Create("Beats", null, null, null);
        var (_, _, section) = _songs.AddSection("beats", "A");
        var voicing = new PinnedVoicing([new PinnedPosition(0, 3, false, false)], 90, "triad");
        _songs.PinSlot("beats", section!.Id, "C", 4, voicing, new PinProvenance(1, "DADABE", "hash-1"));

        var (ok, error) = _songs.SetSlotBeats("beats", section.Id, 0, 2);

        ok.Should().BeTrue(error);
        var slot = _songs.Get("beats")!.Sections.Single().Slots.Single();
        slot.Beats.Should().Be(2);
        slot.Symbol.Should().Be("C");
        slot.Voicing.Should().NotBeNull();
        _songs.SetSlotBeats("beats", section.Id, 0, 0).ok.Should().BeFalse();
        _songs.SetSlotBeats("beats", section.Id, 5, 2).ok.Should().BeFalse();
    }

    [Fact]
    public void SectionAsProgression_carries_the_section_chords_in_order()
    {
        var song = new SongModel("s", "Song", null, null, 96, null,
            [new SongSection("abc", "Verse", [new SongSlot("Am", 4, null, null), new SongSlot("E7", 2, null, null)])]);

        var progression = SongService.SectionAsProgression(song, song.Sections[0]);

        progression.Chords.Should().Equal("Am", "E7");
        progression.Name.Should().Be("Song — Verse");
        progression.Tempo.Should().Be(96);
    }

    [Fact]
    public void PinSlot_appends_when_no_unpinned_slot_matches()
    {
        _songs.Create("Append", null, null, null);
        var (_, _, section) = _songs.AddSection("append", "A");

        var voicing = new PinnedVoicing([new PinnedPosition(0, 3, false, false)], 90, "triad");
        var provenance = new PinProvenance(1, "DADABE", "hash-1");
        _songs.PinSlot("append", section!.Id, "Cmaj7", 1, voicing, provenance);

        _songs.Get("append")!.Sections.Single().Slots.Should().HaveCount(1);
    }

    /// <summary>Provenance {modelVersion, tuning, handHash} is recorded on pin (D43).</summary>
    [Fact]
    public void Pin_records_provenance()
    {
        _songs.Create("Prov", "DADABE", null, null);
        var (_, _, section) = _songs.AddSection("prov", "A");
        var voicing = new PinnedVoicing([new PinnedPosition(0, 0, false, true)], 100, "triad");
        var provenance = new PinProvenance(1, "DADABE", "abc123");

        _songs.PinSlot("prov", section!.Id, "C", 2, voicing, provenance);

        var slot = _songs.Get("prov")!.Sections.Single().Slots.Single();
        slot.Beats.Should().Be(2);
        slot.PinnedUnder.Should().NotBeNull();
        slot.PinnedUnder!.ModelVersion.Should().Be(1);
        slot.PinnedUnder.Tuning.Should().Be("DADABE");
        slot.PinnedUnder.HandHash.Should().Be("abc123");
    }

    [Fact]
    public void RemoveSlot_and_DeleteSection_work()
    {
        _songs.Create("Remove", null, null, null);
        var (_, _, section) = _songs.AddSection("remove", "A");
        _songs.AppendSlots("remove", section!.Id, ["C", "F"]);

        _songs.RemoveSlot("remove", section.Id, 0).ok.Should().BeTrue();
        _songs.Get("remove")!.Sections.Single().Slots.Should().ContainSingle(s => s.Symbol == "F");

        _songs.DeleteSection("remove", section.Id).ok.Should().BeTrue();
        _songs.Get("remove")!.Sections.Should().BeEmpty();
    }

    [Fact]
    public void Legacy_bars_migrate_to_beats_in_the_songs_metre_and_are_not_written_back()
    {
        Directory.CreateDirectory(_store.SongsDir);
        var path = Path.Combine(_store.SongsDir, "waltz.json");
        File.WriteAllText(path, """
            {
              "slug": "waltz", "name": "Waltz", "beatsPerBar": 3,
              "sections": [ { "id": "s1", "name": "A", "slots": [
                { "symbol": "C", "bars": 2 },
                { "symbol": "G7", "bars": 1 }
              ] } ]
            }
            """);

        _songs.Get("waltz")!.Sections.Single().Slots.Select(s => s.Beats).Should().Equal(6, 3);

        // Any write persists the migrated form: beats, no bars.
        _songs.AddSection("waltz", "B");
        var saved = File.ReadAllText(path);
        saved.Should().Contain("\"beats\": 6").And.NotContain("\"bars\"");
    }

    [Fact]
    public void A_slot_added_without_a_length_lasts_one_bar_of_the_songs_metre()
    {
        _songs.Create("Three Four", "DADABE", null, null, beatsPerBar: 3);
        var (_, _, section) = _songs.AddSection("three-four", "A");

        _songs.AppendSlots("three-four", section!.Id, ["C"]);
        _songs.AppendSlots("three-four", section.Id, ["G7"], beatsPerSlot: 2);

        _songs.Get("three-four")!.Sections.Single().Slots.Select(s => s.Beats).Should().Equal(3, 2);
    }

    [Theory]
    [InlineData(4, 4, "1 bar")]
    [InlineData(8, 4, "2 bars")]
    [InlineData(2, 4, "2 beats")]
    [InlineData(1, 4, "1 beat")]
    [InlineData(6, 3, "2 bars")]
    [InlineData(6, 4, "6 beats")]
    public void Duration_label_uses_bars_only_when_the_beats_fill_whole_bars(int beats, int beatsPerBar, string expected)
    {
        var song = new SongModel("s", "S", null, null, null, null, [], beatsPerBar);
        song.DurationLabel(beats).Should().Be(expected);
    }
}

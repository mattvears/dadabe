using System.Text.Json.Serialization;

namespace Dadabe.Editor.Services;

/// <param name="Tuning">Catalog name or comma spec (D38). Null before the user has set one.</param>
/// <param name="Key">User override; key inference is display-only (D39).</param>
/// <param name="Hand">Song-level hand constraints (D42). Null fields fall back to <c>HandModel.Default</c>.</param>
/// <param name="BeatsPerBar">Metre for showing slot durations as bars; null means <see cref="DefaultBeatsPerBar"/>.</param>
public sealed record SongModel(
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("tuning")] string? Tuning,
    [property: JsonPropertyName("key")] string? Key,
    [property: JsonPropertyName("tempo")] int? Tempo,
    [property: JsonPropertyName("hand")] SongHand? Hand,
    [property: JsonPropertyName("sections")] List<SongSection> Sections,
    [property: JsonPropertyName("beatsPerBar")] int? BeatsPerBar = null) : ISlugged
{
    public const int DefaultBeatsPerBar = 4;

    [JsonIgnore]
    public int EffectiveBeatsPerBar => BeatsPerBar is > 0 ? BeatsPerBar.Value : DefaultBeatsPerBar;

    /// <summary>"2 bars" when the beats fill whole bars of this song's metre, otherwise "6 beats".</summary>
    public string DurationLabel(int beats) =>
        beats % EffectiveBeatsPerBar == 0
            ? Plural(beats / EffectiveBeatsPerBar, "bar")
            : Plural(beats, "beat");

    private static string Plural(int n, string unit) => n == 1 ? $"1 {unit}" : $"{n} {unit}s";

    /// <summary>
    /// Migrates slots saved before durations were in beats: a legacy
    /// <c>bars</c> value becomes <c>bars × beatsPerBar</c> beats (a slot
    /// with neither gets one bar). Mutates in place; the legacy field is
    /// dropped so the next save writes only <c>beats</c>.
    /// </summary>
    public SongModel Normalized()
    {
        foreach (var section in Sections)
        {
            for (var i = 0; i < section.Slots.Count; i++)
            {
                var slot = section.Slots[i];
                if (slot.Beats <= 0 || slot.LegacyBars is not null)
                {
                    var beats = slot.Beats > 0 ? slot.Beats : Math.Max(1, slot.LegacyBars ?? 1) * EffectiveBeatsPerBar;
                    section.Slots[i] = slot with { Beats = beats, LegacyBars = null };
                }
            }
        }
        return this;
    }
}

public sealed record SongSection(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("slots")] List<SongSlot> Slots);

/// <param name="Voicing">Pinned shape, or null for a chord whose fingering is unchosen.</param>
/// <param name="Beats">Duration in beats (≥ 1) — finer than whole bars, so a two-beat chord in 4/4 is representable.</param>
/// <param name="LegacyBars">Read-only: the pre-beats <c>bars</c> field, migrated by <see cref="SongModel.Normalized"/> and never written back.</param>
public sealed record SongSlot(
    [property: JsonPropertyName("symbol")] string Symbol,
    [property: JsonPropertyName("beats")] int Beats,
    [property: JsonPropertyName("voicing")] PinnedVoicing? Voicing,
    [property: JsonPropertyName("pinnedUnder")] PinProvenance? PinnedUnder,
    [property: JsonPropertyName("bars")] int? LegacyBars = null);

/// <summary>
/// Positions, not a search-result index — result ordering is not stable
/// across model versions or search parameters.
/// </summary>
public sealed record PinnedVoicing(
    [property: JsonPropertyName("positions")] List<PinnedPosition> Positions,
    [property: JsonPropertyName("comfortPct")] int ComfortPct,
    [property: JsonPropertyName("structure")] string Structure);

public sealed record PinnedPosition(
    [property: JsonPropertyName("string")] int String,
    [property: JsonPropertyName("fret")] int? Fret,
    [property: JsonPropertyName("muted")] bool Muted,
    [property: JsonPropertyName("open")] bool Open);

public sealed record SongHand(
    [property: JsonPropertyName("frets")] int? Frets,
    [property: JsonPropertyName("span")] int? Span,
    [property: JsonPropertyName("minStrings")] int? MinStrings,
    [property: JsonPropertyName("maxStrings")] int? MaxStrings,
    [property: JsonPropertyName("allowOpen")] bool? AllowOpen,
    [property: JsonPropertyName("allowBarre")] bool? AllowBarre,
    [property: JsonPropertyName("allowThumb")] bool? AllowThumb,
    [property: JsonPropertyName("categories")] List<string>? Categories,
    [property: JsonPropertyName("requireRoot")] bool? RequireRoot = null,
    [property: JsonPropertyName("requireAllTones")] bool? RequireAllTones = null);

/// <summary>
/// Records the conditions a pin was scored under (D43). Positions stay
/// playable forever, but the comfort *number* was computed under a
/// particular comfort model and hand — when provenance no longer matches
/// current, the slot is badged stale and offered a one-click re-score.
/// </summary>
public sealed record PinProvenance(
    [property: JsonPropertyName("modelVersion")] int ModelVersion,
    [property: JsonPropertyName("tuning")] string Tuning,
    [property: JsonPropertyName("handHash")] string HandHash);

public sealed class SongService(DataStore store)
{
    public IReadOnlyList<SongModel> ListAll() =>
        store.LoadAll<SongModel>(store.SongsDir).Select(s => s.Normalized()).ToList();

    public SongModel? Get(string slug) =>
        store.Load<SongModel>(store.SongsDir, slug)?.Normalized();

    public (bool ok, string error) Create(string name, string? tuning, string? key, int? tempo, int? beatsPerBar = null)
    {
        var slug = DataStore.ToSlug(name);
        if (string.IsNullOrEmpty(slug)) return (false, "Name is required.");
        if (store.Exists(store.SongsDir, slug))
            return (false, $"A song named '{name}' already exists.");
        store.Save(store.SongsDir, slug, new SongModel(slug, name, tuning, key, tempo, Hand: null, Sections: [], BeatsPerBar: beatsPerBar));
        return (true, string.Empty);
    }

    /// <remarks>
    /// Slot durations are stored in beats, so changing <paramref name="beatsPerBar"/>
    /// re-bars the song (eight beats is two bars of 4/4 or about 2.7 of 3/4)
    /// without changing how long any chord lasts.
    /// </remarks>
    public (bool ok, string error) Update(string slug, string name, string? tuning, string? key, int? tempo, SongHand? hand, int? beatsPerBar = null)
    {
        var existing = Get(slug);
        if (existing is null) return (false, "Not found.");
        store.Save(store.SongsDir, slug, existing with
        {
            Name = name,
            Tuning = tuning,
            Key = key,
            Tempo = tempo,
            Hand = hand,
            BeatsPerBar = beatsPerBar ?? existing.BeatsPerBar,
        });
        return (true, string.Empty);
    }

    public bool Delete(string slug) => store.Delete(store.SongsDir, slug);

    /// <summary>Writes an imported song as-is (§12 export/import) — overwrites on slug collision.</summary>
    public void SaveImported(SongModel song) => store.Save(store.SongsDir, song.Slug, song.Normalized());

    public (bool ok, string error, SongSection? section) AddSection(string slug, string name)
    {
        var song = Get(slug);
        if (song is null) return (false, "Song not found.", null);
        if (string.IsNullOrWhiteSpace(name)) return (false, "Section name is required.", null);

        var section = new SongSection(Guid.NewGuid().ToString("N")[..8], name.Trim(), []);
        song.Sections.Add(section);
        store.Save(store.SongsDir, slug, song);
        return (true, string.Empty, section);
    }

    public (bool ok, string error) DeleteSection(string slug, string sectionId)
    {
        var song = Get(slug);
        if (song is null) return (false, "Song not found.");
        var removed = song.Sections.RemoveAll(s => s.Id == sectionId) > 0;
        if (!removed) return (false, "Section not found.");
        store.Save(store.SongsDir, slug, song);
        return (true, string.Empty);
    }

    /// <summary>
    /// Appends unpinned slots parsed from a pasted chart (D57 §12 "paste a
    /// chart into a section") — same whitespace-split path the voice-lead
    /// form uses.
    /// </summary>
    public (bool ok, string error) AppendSlots(string slug, string sectionId, IEnumerable<string> symbols, int? beatsPerSlot = null)
    {
        var (song, section) = FindSection(slug, sectionId);
        if (song is null || section is null) return (false, "Song or section not found.");
        foreach (var symbol in symbols)
        {
            section.Slots.Add(new SongSlot(symbol, beatsPerSlot ?? song.EffectiveBeatsPerBar, Voicing: null, PinnedUnder: null));
        }
        store.Save(store.SongsDir, slug, song);
        return (true, string.Empty);
    }

    /// <summary>
    /// Pins a voicing to a chord in a section (D37 §5.2). If the section
    /// already has an unpinned slot for this symbol, that slot is filled;
    /// otherwise a new slot is appended. When <paramref name="slotIndex"/>
    /// is given, that slot's voicing is replaced outright — this is how a
    /// user swaps a shape they have changed their mind about.
    /// </summary>
    public (bool ok, string error) PinSlot(
        string slug, string sectionId, string symbol, int? beats,
        PinnedVoicing voicing, PinProvenance provenance, int? slotIndex = null)
    {
        var (song, section) = FindSection(slug, sectionId);
        if (song is null || section is null) return (false, "Song or section not found.");

        if (slotIndex is { } idx)
        {
            if (idx < 0 || idx >= section.Slots.Count) return (false, "Slot index out of range.");
            section.Slots[idx] = section.Slots[idx] with { Voicing = voicing, PinnedUnder = provenance };
        }
        else
        {
            var unpinnedIdx = section.Slots.FindIndex(s => s.Symbol == symbol && s.Voicing is null);
            if (unpinnedIdx >= 0)
            {
                section.Slots[unpinnedIdx] = section.Slots[unpinnedIdx] with { Voicing = voicing, PinnedUnder = provenance };
            }
            else
            {
                section.Slots.Add(new SongSlot(symbol, beats ?? song.EffectiveBeatsPerBar, voicing, provenance));
            }
        }

        store.Save(store.SongsDir, slug, song);
        return (true, string.Empty);
    }

    /// <summary>
    /// Clears a slot's pinned voicing while keeping the chord symbol/beats in place
    /// (the chord stays in the section, only the specific voicing choice is removed).
    /// </summary>
    public (bool ok, string error) UnpinSlot(string slug, string sectionId, int slotIndex)
    {
        var (song, section) = FindSection(slug, sectionId);
        if (song is null || section is null) return (false, "Song or section not found.");
        if (slotIndex < 0 || slotIndex >= section.Slots.Count) return (false, "Slot index out of range.");
        section.Slots[slotIndex] = section.Slots[slotIndex] with { Voicing = null, PinnedUnder = null };
        store.Save(store.SongsDir, slug, song);
        return (true, string.Empty);
    }

    /// <summary>Changes a slot's length; the chord and any pinned voicing are untouched.</summary>
    public (bool ok, string error) SetSlotBeats(string slug, string sectionId, int slotIndex, int beats)
    {
        if (beats < 1) return (false, "Length must be at least 1 beat.");
        var (song, section) = FindSection(slug, sectionId);
        if (song is null || section is null) return (false, "Song or section not found.");
        if (slotIndex < 0 || slotIndex >= section.Slots.Count) return (false, "Slot index out of range.");
        section.Slots[slotIndex] = section.Slots[slotIndex] with { Beats = beats };
        store.Save(store.SongsDir, slug, song);
        return (true, string.Empty);
    }

    public (bool ok, string error) RemoveSlot(string slug, string sectionId, int slotIndex)
    {
        var (song, section) = FindSection(slug, sectionId);
        if (song is null || section is null) return (false, "Song or section not found.");
        if (slotIndex < 0 || slotIndex >= section.Slots.Count) return (false, "Slot index out of range.");
        section.Slots.RemoveAt(slotIndex);
        store.Save(store.SongsDir, slug, song);
        return (true, string.Empty);
    }

    /// <summary>Replaces a section's slots wholesale — used by fill (§9) and by promote/instantiate (§12).</summary>
    public (bool ok, string error) ReplaceSlots(string slug, string sectionId, List<SongSlot> slots)
    {
        var (song, section) = FindSection(slug, sectionId);
        if (song is null || section is null) return (false, "Song or section not found.");
        section.Slots.Clear();
        section.Slots.AddRange(slots);
        store.Save(store.SongsDir, slug, song);
        return (true, string.Empty);
    }

    /// <summary>
    /// Rewrites a section's chords from a transform result. Each slot keeps its
    /// length, and keeps its pinned voicing only when its chord is unchanged — a
    /// pin is a shape for one specific chord. Slots past the end of
    /// <paramref name="chords"/> are dropped; extra chords get one bar each.
    /// </summary>
    public (bool ok, string error) ReplaceSectionChords(string slug, string sectionId, IReadOnlyList<string> chords)
    {
        var (song, section) = FindSection(slug, sectionId);
        if (song is null || section is null) return (false, "Song or section not found.");
        var slots = chords.Select((symbol, i) =>
        {
            if (i >= section.Slots.Count) return new SongSlot(symbol, song.EffectiveBeatsPerBar, Voicing: null, PinnedUnder: null);
            var old = section.Slots[i];
            return old.Symbol == symbol ? old : old with { Symbol = symbol, Voicing = null, PinnedUnder = null };
        }).ToList();
        section.Slots.Clear();
        section.Slots.AddRange(slots);
        store.Save(store.SongsDir, slug, song);
        return (true, string.Empty);
    }

    /// <summary>
    /// A section's chords as a transient, never-saved progression, so the
    /// progression views and transform panel can run on it in place.
    /// </summary>
    public static ProgressionModel SectionAsProgression(SongModel song, SongSection section) =>
        new(section.Id, $"{song.Name} — {section.Name}", section.Slots.Select(s => s.Symbol).ToList(), song.Tempo);

    public (SongModel? Song, SongSection? Section) FindSection(string slug, string sectionId)
    {
        var song = Get(slug);
        var section = song?.Sections.FirstOrDefault(s => s.Id == sectionId);
        return (song, section);
    }
}

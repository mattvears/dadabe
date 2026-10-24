using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dadabe.Editor.Services;

public sealed class DataStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string Root { get; }

    public DataStore(IConfiguration config)
    {
        var configured = config["DataRoot"];
        Root = configured ?? DefaultRoot;

        // Only the default per-user location is seeded: an explicit DataRoot (tests,
        // scratch runs) means the caller owns its contents.
        if (configured is null)
            SeedIfMissing(SeedRoot, Root);

        EnsureDirectories();
    }

    /// <summary>
    /// Per-user data directory, outside the repo: <c>%LOCALAPPDATA%\Dadabe\data</c> on
    /// Windows, <c>~/.local/share/Dadabe/data</c> on Linux, and
    /// <c>~/Library/Application Support/Dadabe/data</c> on macOS.
    /// </summary>
    public static string DefaultRoot => Path.Combine(
        System.Environment.GetFolderPath(
            System.Environment.SpecialFolder.LocalApplicationData,
            System.Environment.SpecialFolderOption.Create),
        "Dadabe", "data");

    /// <summary>The repo's tracked <c>data/</c> tree, copied next to the binary at build time.</summary>
    public static string SeedRoot => Path.Combine(AppContext.BaseDirectory, "data");

    /// <summary>
    /// Copies every JSON file under <paramref name="seedDir"/> into <paramref name="root"/>
    /// if <paramref name="root"/> doesn't exist yet. Runs once: after that the user's
    /// edits and deletions are theirs, and later seed changes don't overwrite them.
    /// Staged through a sibling temp dir so an interrupted copy never leaves a half-seeded root.
    /// </summary>
    internal static void SeedIfMissing(string seedDir, string root)
    {
        if (Directory.Exists(root) || !Directory.Exists(seedDir))
            return;

        var parent = Path.GetDirectoryName(Path.GetFullPath(root))!;
        Directory.CreateDirectory(parent);
        var staging = Path.Combine(parent, ".seed-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var file in Directory.EnumerateFiles(seedDir, "*.json", SearchOption.AllDirectories))
            {
                var dest = Path.Combine(staging, Path.GetRelativePath(seedDir, file));
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest);
            }
            Directory.CreateDirectory(staging);
            Directory.Move(staging, root);
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }

    private void EnsureDirectories()
    {
        foreach (var dir in new[]
        {
            ProgressionsDir, TuningsDir, PredictionsDir,
            CadencesDir, ModesDir, ScalesDir, SongsDir,
            Path.Combine(Root, "reference"),
        })
        {
            Directory.CreateDirectory(dir);
        }
    }

    public string ProgressionsDir => Path.Combine(Root, "progressions");
    public string TuningsDir => Path.Combine(Root, "tunings");
    public string PredictionsDir => Path.Combine(Root, "predictions");
    public string CadencesDir => Path.Combine(Root, "reference", "cadences");
    public string ModesDir => Path.Combine(Root, "reference", "modes");
    public string ScalesDir => Path.Combine(Root, "reference", "scales");
    public string SongsDir => Path.Combine(Root, "songs");
    public string VoicingCategoriesFile => Path.Combine(Root, "reference", "voicing-categories.json");

    public IReadOnlyList<T> LoadAll<T>(string dir) where T : ISlugged
    {
        if (!Directory.Exists(dir))
            return [];

        return Directory.GetFiles(dir, "*.json")
            .Select(f => JsonSerializer.Deserialize<T>(File.ReadAllText(f), JsonOptions)!)
            .OrderBy(x => x.Slug)
            .ToList();
    }

    public T? Load<T>(string dir, string slug)
    {
        var path = Path.Combine(dir, $"{slug}.json");
        return File.Exists(path)
            ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions)
            : default;
    }

    public void Save<T>(string dir, string slug, T item)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"{slug}.json"),
            JsonSerializer.Serialize(item, JsonOptions));
    }

    public bool Delete(string dir, string slug)
    {
        var path = Path.Combine(dir, $"{slug}.json");
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    public bool Exists(string dir, string slug) =>
        File.Exists(Path.Combine(dir, $"{slug}.json"));

    public static string ToSlug(string name) =>
        System.Text.RegularExpressions.Regex.Replace(
            name.ToLowerInvariant().Trim(), @"[^a-z0-9]+", "-").Trim('-');
}

public interface ISlugged
{
    string Slug { get; }
}

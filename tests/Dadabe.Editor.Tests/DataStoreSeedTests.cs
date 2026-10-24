using Dadabe.Editor.Services;
using FluentAssertions;

namespace Dadabe.Editor.Tests;

public class DataStoreSeedTests : IDisposable
{
    private readonly string _tempRoot =
        Path.Combine(Path.GetTempPath(), "dadabe-seed-test-" + Guid.NewGuid().ToString("N"));

    private string SeedDir => Path.Combine(_tempRoot, "seed");
    private string UserDir => Path.Combine(_tempRoot, "user", "data");

    public DataStoreSeedTests()
    {
        Directory.CreateDirectory(Path.Combine(SeedDir, "songs"));
        Directory.CreateDirectory(Path.Combine(SeedDir, "reference", "modes"));
        File.WriteAllText(Path.Combine(SeedDir, "songs", "a.json"), "{\"slug\":\"a\"}");
        File.WriteAllText(Path.Combine(SeedDir, "reference", "modes", "ionian.json"), "{}");
        File.WriteAllText(Path.Combine(SeedDir, "notes.txt"), "not json");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot)) { Directory.Delete(_tempRoot, recursive: true); }
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Seeds_json_tree_into_missing_root()
    {
        DataStore.SeedIfMissing(SeedDir, UserDir);

        File.ReadAllText(Path.Combine(UserDir, "songs", "a.json")).Should().Be("{\"slug\":\"a\"}");
        File.Exists(Path.Combine(UserDir, "reference", "modes", "ionian.json")).Should().BeTrue();
        File.Exists(Path.Combine(UserDir, "notes.txt")).Should().BeFalse();
        Directory.GetDirectories(Path.GetDirectoryName(UserDir)!)
            .Should().ContainSingle("the staging dir is moved into place, not left behind");
    }

    [Fact]
    public void Existing_root_is_never_reseeded()
    {
        Directory.CreateDirectory(Path.Combine(UserDir, "songs"));

        DataStore.SeedIfMissing(SeedDir, UserDir);

        Directory.GetFiles(Path.Combine(UserDir, "songs")).Should().BeEmpty(
            "a user who deleted the sample songs shouldn't get them back");
    }

    [Fact]
    public void Missing_seed_dir_is_a_no_op()
    {
        DataStore.SeedIfMissing(Path.Combine(_tempRoot, "nope"), UserDir);

        Directory.Exists(UserDir).Should().BeFalse();
    }

    [Fact]
    public void Default_root_is_outside_the_repo()
    {
        var repoData = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        DataStore.DefaultRoot.Should().NotStartWith(repoData);
        DataStore.DefaultRoot.Should().EndWith(Path.Combine("Dadabe", "data"));
    }
}

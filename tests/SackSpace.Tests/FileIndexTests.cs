using SackSpace.Core.Widgets;

namespace SackSpace.Tests;

public class FileIndexTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sackspace-index-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private string Touch(params string[] parts)
    {
        var path = Path.Combine([_root, "disco", .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public async Task Each_file_keeps_its_own_folder_and_skipped_folders_stay_out()
    {
        // Several files per folder, folders revisited after subfolders: the folder id cache must not mix them up.
        var a = Touch("fotos", "playa.jpg");
        Touch("fotos", "verano", "playa-2.jpg");
        var b = Touch("fotos", "montaña.jpg");
        var c = Touch("trabajo", "informe playa.docx");
        Touch("node_modules", "playa.js");
        Touch(".oculta", "playa.txt");

        var data = Path.Combine(_root, "datos");
        Directory.CreateDirectory(data);
        using var index = new FileIndex(data, () => false, () => [], (message, error) => Assert.Null(error), watch: false) { Roots = [Path.Combine(_root, "disco")] };
        await index.BuildAsync();

        var found = await index.SearchAsync("playa", allowSimilar: false, max: 20, CancellationToken.None);
        var paths = found.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains(a, paths);
        Assert.Contains(c, paths);
        Assert.Contains(Path.Combine(_root, "disco", "fotos", "verano", "playa-2.jpg"), paths);
        Assert.DoesNotContain(paths, p => p.Contains("node_modules") || p.Contains(".oculta"));
        Assert.All(found, f => Assert.True(File.Exists(f.Path), f.Path));

        var other = await index.SearchAsync("montaña", allowSimilar: false, max: 5, CancellationToken.None);
        Assert.Equal(b, Assert.Single(other).Path);
    }

    [Fact]
    public async Task A_file_deleted_since_the_build_is_left_out_even_if_windows_did_not_tell()
    {
        var stays = Touch("fotos", "playa.jpg");
        var goes = Touch("fotos", "playa vieja.jpg");
        var data = Path.Combine(_root, "datos");
        Directory.CreateDirectory(data);
        using var index = new FileIndex(data, () => false, () => [], (_, error) => Assert.Null(error), watch: false) { Roots = [Path.Combine(_root, "disco")] };
        await index.BuildAsync();
        File.Delete(goes);

        Assert.Equal(stays, Assert.Single(await index.SearchAsync("playa", allowSimilar: false, max: 20, CancellationToken.None)).Path);
    }

    [Theory]
    [InlineData(11, false, false)]
    [InlineData(13, false, true)]
    [InlineData(0.5, true, false)] // floods come in bursts: not one build after another
    [InlineData(2, true, true)]
    public void A_list_that_missed_changes_is_rebuilt_sooner(double hours, bool missed, bool due) =>
        Assert.Equal(due, FileIndex.Due(TimeSpan.FromHours(hours), missed));
}

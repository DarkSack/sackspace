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
}

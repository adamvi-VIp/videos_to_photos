using VideosToPhotos.Core.Settings;

namespace VideosToPhotos.Integration.Tests;

public sealed class SourceReplacementStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "VideosToPhotos_ReplacementTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ReplacementCanBeRevertedWithoutLosingVideo()
    {
        var input = Path.Combine(_root, "input");
        var generated = Path.Combine(input, "clip");
        var video = Path.Combine(input, "clip.mp4");
        var unrelated = Path.Combine(input, "keep.txt");
        var archive = Path.Combine(_root, "input-converted-20260711.zip");
        var backups = Path.Combine(_root, "backups");
        Directory.CreateDirectory(generated);
        await File.WriteAllTextAsync(video, "original video bytes");
        await File.WriteAllTextAsync(unrelated, "keep me");
        await File.WriteAllTextAsync(Path.Combine(generated, "0001_first.jpg"), "photo");
        await File.WriteAllTextAsync(archive, "zip");
        var store = new SourceReplacementStore(backups);

        await store.StoreReplacementAsync(input, video, generated);
        store.RegisterArchive(input, archive);

        Assert.False(File.Exists(video));
        Assert.True(store.HasRestorableVideos(input));
        var result = store.Revert(input);
        Assert.Empty(result.Errors);
        Assert.Equal(1, result.RestoredVideos);
        Assert.Equal(1, result.DeletedArchives);
        Assert.Equal("original video bytes", await File.ReadAllTextAsync(video));
        Assert.Equal("keep me", await File.ReadAllTextAsync(unrelated));
        Assert.False(Directory.Exists(generated));
        Assert.False(File.Exists(archive));
        Assert.False(store.HasRestorableVideos(input));
    }

    [Fact]
    public async Task ExpiredBackupIsDeletedButGeneratedPhotosRemain()
    {
        var input = Path.Combine(_root, "input");
        var generated = Path.Combine(input, "clip");
        var video = Path.Combine(input, "clip.mp4");
        var backups = Path.Combine(_root, "backups");
        Directory.CreateDirectory(generated);
        await File.WriteAllTextAsync(video, "original video bytes");
        await File.WriteAllTextAsync(Path.Combine(generated, "0001_first.jpg"), "photo");
        var store = new SourceReplacementStore(backups, TimeSpan.Zero);
        await store.StoreReplacementAsync(input, video, generated);

        Assert.True(store.CleanupExpired() > 0);
        Assert.False(store.HasRestorableVideos(input));
        Assert.True(Directory.Exists(generated));
        Assert.Empty(Directory.EnumerateFiles(backups));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}

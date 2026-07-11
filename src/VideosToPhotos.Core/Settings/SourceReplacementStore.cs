using System.Security.Cryptography;
using System.Text.Json;

namespace VideosToPhotos.Core.Settings;

public sealed record RevertResult(int RestoredVideos, int DeletedArchives, IReadOnlyList<string> Errors);

public sealed class SourceReplacementStore
{
    public static readonly TimeSpan DefaultRetention = TimeSpan.FromDays(7);

    private readonly string _backupRoot;
    private readonly TimeSpan _retention;
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public SourceReplacementStore(string? backupRoot = null, TimeSpan? retention = null)
    {
        _backupRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(
            backupRoot ?? Path.Combine(SettingsStore.SettingsDirectory, "replacements")));
        _retention = retention ?? DefaultRetention;
    }

    public async Task StoreReplacementAsync(
        string inputRoot,
        string originalVideo,
        string generatedDirectory,
        CancellationToken cancellationToken = default)
    {
        var root = Normalize(inputRoot);
        var original = Path.GetFullPath(originalVideo);
        var generated = Normalize(generatedDirectory);
        if (!File.Exists(original)) throw new FileNotFoundException("Source video no longer exists.", original);
        if (!Directory.Exists(generated)) throw new DirectoryNotFoundException(generated);
        if (!IsInside(original, root) || !IsInside(generated, root) || generated == root)
            throw new InvalidOperationException("Replacement paths must stay inside the input folder.");

        Directory.CreateDirectory(_backupRoot);
        var id = Guid.NewGuid().ToString("N");
        var backup = Path.Combine(_backupRoot, id + Path.GetExtension(original));
        var manifest = Path.Combine(_backupRoot, id + ".json");

        try
        {
            await using (var source = new FileStream(original, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.SequentialScan))
            await using (var destination = new FileStream(backup, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.SequentialScan))
            {
                await source.CopyToAsync(destination, cancellationToken);
                await destination.FlushAsync(cancellationToken);
            }

            if (new FileInfo(original).Length != new FileInfo(backup).Length)
                throw new IOException("Temporary video backup verification failed.");

            var record = new ReplacementRecord
            {
                InputRoot = root,
                OriginalPath = original,
                BackupPath = backup,
                GeneratedDirectory = generated,
                CreatedUtc = DateTimeOffset.UtcNow
            };
            await File.WriteAllTextAsync(manifest, JsonSerializer.Serialize(record, _jsonOptions), cancellationToken);
            File.Delete(original);
        }
        catch
        {
            TryDeleteFile(manifest);
            TryDeleteFile(backup);
            if (File.Exists(original)) TryDeleteDirectory(generated);
            throw;
        }
    }

    public void RegisterArchive(string inputRoot, string archivePath)
    {
        var root = Normalize(inputRoot);
        var archive = Path.GetFullPath(archivePath);
        if (!File.Exists(archive) || !IsArchiveBesideInput(archive, root))
            throw new InvalidOperationException("Converted archive must be a ZIP beside the input folder.");

        Directory.CreateDirectory(_backupRoot);
        var manifest = Path.Combine(_backupRoot, Guid.NewGuid().ToString("N") + ".json");
        var record = new ReplacementRecord
        {
            InputRoot = root,
            ArchivePath = archive,
            CreatedUtc = DateTimeOffset.UtcNow
        };
        File.WriteAllText(manifest, JsonSerializer.Serialize(record, _jsonOptions));
    }

    public bool HasRestorableVideos(string inputRoot)
    {
        if (string.IsNullOrWhiteSpace(inputRoot)) return false;
        var root = Normalize(inputRoot);
        var cutoff = DateTimeOffset.UtcNow - _retention;
        return LoadRecords().Any(item =>
            item.Record.CreatedUtc >= cutoff &&
            PathsEqual(item.Record.InputRoot, root) &&
            item.Record.BackupPath is { } backup && File.Exists(backup));
    }

    public int CleanupExpired()
    {
        var cutoff = DateTimeOffset.UtcNow - _retention;
        var removed = 0;
        foreach (var item in LoadRecords().Where(item => item.Record.CreatedUtc < cutoff))
        {
            try
            {
                if (item.Record.BackupPath is { } backup && IsInside(backup, _backupRoot))
                    TryDeleteFile(backup);
                TryDeleteFile(item.ManifestPath);
                removed++;
            }
            catch
            {
                // An unsafe or corrupt record is retained for manual inspection.
            }
        }

        return removed;
    }

    public RevertResult Revert(string inputRoot)
    {
        CleanupExpired();
        var root = Normalize(inputRoot);
        var records = LoadRecords()
            .Where(item => PathsEqual(item.Record.InputRoot, root))
            .OrderByDescending(item => item.Record.CreatedUtc)
            .ToList();
        var errors = new List<string>();
        var restored = 0;

        foreach (var item in records.Where(item => item.Record.BackupPath is not null))
        {
            var record = item.Record;
            try
            {
                ValidateVideoRecord(record, root);
                var original = record.OriginalPath!;
                var backup = record.BackupPath!;
                var generated = record.GeneratedDirectory!;
                if (!File.Exists(backup)) throw new FileNotFoundException("Temporary backup is missing.", backup);

                if (File.Exists(original))
                {
                    if (!FilesMatch(original, backup))
                        throw new IOException($"A different file already exists at '{original}'.");
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(original)!);
                    var tempRestore = original + ".restore-" + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.Copy(backup, tempRestore);
                        if (new FileInfo(tempRestore).Length != new FileInfo(backup).Length)
                            throw new IOException("Restored video verification failed.");
                        File.Move(tempRestore, original);
                    }
                    finally
                    {
                        TryDeleteFile(tempRestore);
                    }
                }

                if (Directory.Exists(generated)) Directory.Delete(generated, recursive: true);
                File.Delete(backup);
                File.Delete(item.ManifestPath);
                restored++;
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(record.OriginalPath)}: {ex.Message}");
            }
        }

        var deletedArchives = 0;
        if (errors.Count == 0)
        {
            foreach (var item in records.Where(item => item.Record.ArchivePath is not null))
            {
                try
                {
                    var archive = Path.GetFullPath(item.Record.ArchivePath!);
                    if (!IsArchiveBesideInput(archive, root))
                        throw new InvalidOperationException("Recorded archive is outside the expected folder.");
                    if (File.Exists(archive)) File.Delete(archive);
                    File.Delete(item.ManifestPath);
                    deletedArchives++;
                }
                catch (Exception ex)
                {
                    errors.Add($"Archive: {ex.Message}");
                }
            }
        }

        return new RevertResult(restored, deletedArchives, errors);
    }

    private void ValidateVideoRecord(ReplacementRecord record, string root)
    {
        if (record.OriginalPath is null || record.BackupPath is null || record.GeneratedDirectory is null ||
            !IsInside(record.OriginalPath, root) ||
            !IsInside(record.GeneratedDirectory, root) || PathsEqual(record.GeneratedDirectory, root) ||
            !IsGeneratedDirectoryFor(record.GeneratedDirectory, record.OriginalPath) ||
            !IsInside(record.BackupPath, _backupRoot))
        {
            throw new InvalidOperationException("Replacement record contains an unsafe path.");
        }
    }

    private IEnumerable<StoredRecord> LoadRecords()
    {
        if (!Directory.Exists(_backupRoot)) yield break;
        foreach (var manifest in Directory.EnumerateFiles(_backupRoot, "*.json", SearchOption.TopDirectoryOnly))
        {
            ReplacementRecord? record = null;
            try
            {
                record = JsonSerializer.Deserialize<ReplacementRecord>(File.ReadAllText(manifest), _jsonOptions);
            }
            catch
            {
                // Invalid records are left untouched rather than risking deletion from corrupted metadata.
            }

            if (record is not null && !string.IsNullOrWhiteSpace(record.InputRoot))
                yield return new StoredRecord(record, manifest);
        }
    }

    private static bool FilesMatch(string first, string second)
    {
        if (new FileInfo(first).Length != new FileInfo(second).Length) return false;
        using var firstStream = File.OpenRead(first);
        using var secondStream = File.OpenRead(second);
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(firstStream), SHA256.HashData(secondStream));
    }

    private static bool IsArchiveBesideInput(string archive, string inputRoot)
    {
        var parent = Directory.GetParent(inputRoot)?.FullName;
        var expectedPrefix = Path.GetFileName(inputRoot) + "-converted-";
        return parent is not null &&
               PathsEqual(Path.GetDirectoryName(archive)!, parent) &&
               Path.GetFileName(archive).StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase) &&
               Path.GetExtension(archive).Equals(".zip", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsGeneratedDirectoryFor(string generatedDirectory, string originalVideo)
    {
        var expected = Path.GetFileNameWithoutExtension(originalVideo).Trim('.', ' ');
        var actual = Path.GetFileName(Normalize(generatedDirectory));
        if (actual.Equals(expected, StringComparison.OrdinalIgnoreCase)) return true;
        if (!actual.StartsWith(expected + "-", StringComparison.OrdinalIgnoreCase)) return false;
        return int.TryParse(actual[(expected.Length + 1)..], out var suffix) && suffix >= 2;
    }

    private static bool IsInside(string path, string root)
    {
        var relative = Path.GetRelativePath(Normalize(root), Path.GetFullPath(path));
        return !Path.IsPathRooted(relative) &&
               relative != ".." &&
               !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
               !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    private static bool PathsEqual(string first, string second) =>
        Normalize(first).Equals(Normalize(second), StringComparison.OrdinalIgnoreCase);

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }

    private sealed class ReplacementRecord
    {
        public string InputRoot { get; set; } = string.Empty;
        public string? OriginalPath { get; set; }
        public string? BackupPath { get; set; }
        public string? GeneratedDirectory { get; set; }
        public string? ArchivePath { get; set; }
        public DateTimeOffset CreatedUtc { get; set; }
    }

    private sealed record StoredRecord(ReplacementRecord Record, string ManifestPath);
}

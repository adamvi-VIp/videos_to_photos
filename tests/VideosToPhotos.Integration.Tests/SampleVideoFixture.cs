using System.Diagnostics;
using VideosToPhotos.Video;

namespace VideosToPhotos.Integration.Tests;

/// <summary>
/// Generates short synthetic test videos via FFmpeg and provides their paths.
/// Skips all tests if FFmpeg is unavailable.
/// </summary>
public sealed class SampleVideoFixture : IAsyncLifetime
{
    public string SamplesDirectory { get; } = Path.Combine(Path.GetTempPath(), "VideosToPhotos_IntTests");

    public string Static10s  { get; private set; } = string.Empty;
    public string HardCuts   { get; private set; } = string.Empty;
    public string FadeInOut  { get; private set; } = string.Empty;
    public string Short3s    { get; private set; } = string.Empty;

    public bool FfmpegAvailable { get; private set; }

    public async Task InitializeAsync()
    {
        FfmpegAvailable = FFmpegPaths.IsAvailable();
        if (!FfmpegAvailable) return;

        Directory.CreateDirectory(SamplesDirectory);

        Static10s = await GenerateAsync("static_10s", BuildStaticVideoArgs("static_10s.mp4", 10));
        HardCuts  = await GenerateAsync("hard_cuts",  BuildHardCutsArgs("hard_cuts.mp4"));
        FadeInOut = await GenerateAsync("fade_in_out",BuildFadeArgs("fade_in_out.mp4"));
        Short3s   = await GenerateAsync("short_3s",   BuildStaticVideoArgs("short_3s.mp4", 3));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<string> GenerateAsync(string name, string args)
    {
        var output = Path.Combine(SamplesDirectory, $"{name}.mp4");
        if (File.Exists(output)) return output;

        var (exitCode, _, err) = await FFmpegPaths.RunProcessAsync(FFmpegPaths.FFmpegExecutable, args);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"FFmpeg failed for {name}: {err}");
        }

        return output;
    }

    private string BuildStaticVideoArgs(string filename, int seconds)
    {
        var output = Path.Combine(SamplesDirectory, filename);
        // Static colour test card at 30fps
        return $"-y -f lavfi -i color=c=blue:size=640x360:rate=30 -t {seconds} -c:v libx264 -pix_fmt yuv420p \"{output}\"";
    }

    private string BuildHardCutsArgs(string filename)
    {
        var output = Path.Combine(SamplesDirectory, filename);
        // Alternating red/green/blue 2-second segments
        return $"-y -f lavfi -i " +
               $"\"color=c=red:size=640x360:rate=30[a];color=c=green:size=640x360:rate=30[b];color=c=blue:size=640x360:rate=30[c];[a][b][c]concat=n=3:v=1:a=0\" " +
               $"-t 6 -c:v libx264 -pix_fmt yuv420p \"{output}\"";
    }

    private string BuildFadeArgs(string filename)
    {
        var output = Path.Combine(SamplesDirectory, filename);
        // White video with fade-in and fade-out
        return $"-y -f lavfi -i \"color=c=white:size=640x360:rate=30,fade=t=in:st=0:d=1,fade=t=out:st=4:d=1\" " +
               $"-t 5 -c:v libx264 -pix_fmt yuv420p \"{output}\"";
    }
}

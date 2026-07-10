using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;
using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Output;

public sealed class FrameExporter
{
    public async Task<VideoProcessingResult> ExportAsync(
        VideoInfo video,
        IReadOnlyList<FrameCandidate> candidates,
        string outputRoot,
        ExtractionSettings settings,
        CancellationToken cancellationToken = default)
    {
        PathHelper.EnsureWritableDirectory(outputRoot);
        var folderName = PathHelper.SanitizeFolderName(video.FileName);
        var outputDirectory = PathHelper.EnsureUniqueDirectory(outputRoot, folderName);

        var exported = new List<ExportedFrame>();
        var sceneIndex = 1;
        var index = 1;

        foreach (var candidate in candidates.OrderBy(c => c.TimestampSeconds))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (candidate.ImageData is null || candidate.ImageData.Length == 0)
            {
                continue;
            }

            var fileName = candidate.Type == FrameType.SceneChange
                ? $"{index:0000}_scene_{sceneIndex++:000}.{GetExtension(settings.ImageFormat)}"
                : FrameFileNaming.BuildFileName(index, candidate.Type, settings.ImageFormat);

            var filePath = Path.Combine(outputDirectory, fileName);
            await SaveImageAsync(candidate.ImageData, filePath, settings, cancellationToken);

            exported.Add(new ExportedFrame
            {
                FilePath = filePath,
                FileName = fileName,
                Candidate = candidate
            });

            index++;
        }

        VideoManifest? manifest = null;
        if (settings.GenerateManifest)
        {
            manifest = ManifestWriter.BuildManifest(video, exported);
            await ManifestWriter.WriteAsync(outputDirectory, manifest, cancellationToken);
        }

        string? contactSheet = null;
        if (settings.GenerateContactSheets)
        {
            contactSheet = await ContactSheetBuilder.BuildAsync(outputDirectory, exported, cancellationToken);
        }

        return new VideoProcessingResult
        {
            Video = video,
            OutputDirectory = outputDirectory,
            Frames = exported,
            Manifest = manifest,
            ContactSheetPath = contactSheet
        };
    }

    private static async Task SaveImageAsync(
        byte[] imageData,
        string filePath,
        ExtractionSettings settings,
        CancellationToken cancellationToken)
    {
        using var image = Image.Load(imageData);
        if (image.Width > settings.MaxOutputWidth || image.Height > settings.MaxOutputHeight)
        {
            image.Mutate(ctx => ctx.Resize(new ResizeOptions
            {
                Mode = ResizeMode.Max,
                Size = new Size(settings.MaxOutputWidth, settings.MaxOutputHeight)
            }));
        }

        await using var stream = File.OpenWrite(filePath);
        switch (settings.ImageFormat)
        {
            case ImageOutputFormat.Png:
                await image.SaveAsPngAsync(stream, null, cancellationToken);
                break;
            case ImageOutputFormat.Webp:
                await image.SaveAsWebpAsync(stream, null, cancellationToken);
                break;
            default:
                await image.SaveAsJpegAsync(stream, new JpegEncoder { Quality = settings.JpegQuality }, cancellationToken);
                break;
        }
    }

    private static string GetExtension(ImageOutputFormat format) => format switch
    {
        ImageOutputFormat.Png => "png",
        ImageOutputFormat.Webp => "webp",
        _ => "jpg"
    };
}

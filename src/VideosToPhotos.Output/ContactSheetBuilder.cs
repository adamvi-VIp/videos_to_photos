using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Output;

public static class ContactSheetBuilder
{
    public static async Task<string?> BuildAsync(
        string outputDirectory,
        IReadOnlyList<ExportedFrame> frames,
        CancellationToken cancellationToken = default)
    {
        if (frames.Count == 0)
        {
            return null;
        }

        const int thumbWidth = 320;
        const int thumbHeight = 180;
        const int labelHeight = 36;
        const int padding = 8;
        const int columns = 4;

        var rows = (int)Math.Ceiling(frames.Count / (double)columns);
        var sheetWidth = columns * (thumbWidth + padding) + padding;
        var sheetHeight = rows * (thumbHeight + labelHeight + padding) + padding;

        using var sheet = new Image<Rgba32>(sheetWidth, sheetHeight, Color.White);
        var font = SystemFonts.CreateFont("Segoe UI", 14);

        for (var i = 0; i < frames.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var col = i % columns;
            var row = i / columns;
            var x = padding + col * (thumbWidth + padding);
            var y = padding + row * (thumbHeight + labelHeight + padding);

            using var frameImage = Image.Load<Rgba32>(frames[i].FilePath);
            frameImage.Mutate(ctx => ctx.Resize(new ResizeOptions
            {
                Size = new Size(thumbWidth, thumbHeight),
                Mode = ResizeMode.Pad
            }));

            sheet.Mutate(ctx => ctx.DrawImage(frameImage, new Point(x, y), 1f));

            var label = $"#{i + 1}  {frames[i].Candidate.TimestampSeconds:0.00}s  {FrameFileNaming.ToManifestType(frames[i].Candidate.Type)}";
            sheet.Mutate(ctx => ctx.DrawText(label, font, Color.Black, new PointF(x + 4, y + thumbHeight + 4)));
        }

        var outputPath = Path.Combine(outputDirectory, "contact-sheet.jpg");
        await sheet.SaveAsJpegAsync(outputPath, new JpegEncoder { Quality = 85 }, cancellationToken);
        return outputPath;
    }
}

using OpenCvSharp;
using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Analysis;

public sealed class FrameMetricsData
{
    public required double TimestampSeconds { get; init; }
    public double MeanLuminance { get; init; }
    public double Sharpness { get; init; }
    public double EdgeDensity { get; init; }
    public ulong PerceptualHash { get; init; }
    public float[] Histogram { get; init; } = [];
    public byte[]? ThumbnailData { get; init; }
    public Mat? ThumbnailMat { get; set; }
}

public static class FrameMetrics
{
    private const int ThumbnailWidth = 320;
    private const int ThumbnailHeight = 180;
    private const int HashSize = 8;

    public static FrameMetricsData Compute(byte[] imageData, double timestampSeconds)
    {
        using var mat = Mat.FromImageData(imageData, ImreadModes.Color);
        if (mat.Empty())
        {
            throw new InvalidOperationException("Unable to decode frame image.");
        }

        using var resized = new Mat();
        Cv2.Resize(mat, resized, new Size(ThumbnailWidth, ThumbnailHeight));

        using var gray = new Mat();
        Cv2.CvtColor(resized, gray, ColorConversionCodes.BGR2GRAY);

        var meanLuminance = Cv2.Mean(gray).Val0 / 255.0;
        var sharpness = ComputeSharpness(gray);
        var edgeDensity = ComputeEdgeDensity(gray);
        var histogram = ComputeNormalizedHistogram(gray);
        var hash = ComputePerceptualHash(gray);

        return new FrameMetricsData
        {
            TimestampSeconds = timestampSeconds,
            MeanLuminance = meanLuminance,
            Sharpness = sharpness,
            EdgeDensity = edgeDensity,
            PerceptualHash = hash,
            Histogram = histogram,
            ThumbnailMat = resized.Clone()
        };
    }

    public static double ComputeSsim(Mat a, Mat b)
    {
        using var ga = new Mat();
        using var gb = new Mat();
        Cv2.CvtColor(a, ga, ColorConversionCodes.BGR2GRAY);
        Cv2.CvtColor(b, gb, ColorConversionCodes.BGR2GRAY);
        return ComputeSsimGray(ga, gb);
    }

    public static double ComputeSsimFromBytes(byte[] a, byte[] b)
    {
        using var ma = Mat.FromImageData(a, ImreadModes.Color);
        using var mb = Mat.FromImageData(b, ImreadModes.Color);
        return ComputeSsim(ma, mb);
    }

    public static int HammingDistance(ulong a, ulong b)
    {
        var x = a ^ b;
        var count = 0;
        while (x != 0)
        {
            count++;
            x &= x - 1;
        }

        return count;
    }

    public static double HistogramDistance(float[] a, float[] b)
    {
        if (a.Length != b.Length || a.Length == 0)
        {
            return 1.0;
        }

        double sum = 0;
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i] > 0 || b[i] > 0)
            {
                var diff = a[i] - b[i];
                sum += (diff * diff) / (a[i] + b[i] + 1e-6);
            }
        }

        return sum * 0.5;
    }

    public static double ComputeQualityScore(FrameMetricsData metrics, bool enableBlurFiltering)
    {
        var score = 1.0;

        var sharpNorm = Math.Clamp(metrics.Sharpness / 500.0, 0, 1);
        score *= 0.4 + 0.6 * sharpNorm;

        if (metrics.MeanLuminance < 0.05 || metrics.MeanLuminance > 0.95)
        {
            score *= 0.5;
        }

        var peak = metrics.Histogram.Length > 0 ? metrics.Histogram.Max() : 0;
        if (peak > 0.9)
        {
            score *= 0.6;
        }

        if (enableBlurFiltering && metrics.Sharpness < 50)
        {
            score *= 0.7;
        }

        return Math.Clamp(score, 0.01, 1.0);
    }

    private static double ComputeSharpness(Mat gray)
    {
        using var laplacian = new Mat();
        Cv2.Laplacian(gray, laplacian, MatType.CV_64F);
        Cv2.MeanStdDev(laplacian, out _, out var stddev);
        return stddev.Val0 * stddev.Val0;
    }

    private static double ComputeEdgeDensity(Mat gray)
    {
        using var edges = new Mat();
        Cv2.Canny(gray, edges, 80, 160);
        return Cv2.CountNonZero(edges) / (double)(edges.Rows * edges.Cols);
    }

    private static float[] ComputeNormalizedHistogram(Mat gray)
    {
        var hist = new Mat();
        Cv2.CalcHist(new[] { gray }, new[] { 0 }, null, hist, 1, new[] { 64 }, new[] { new Rangef(0, 256) });
        var values = new float[64];
        var total = 0.0;
        for (var i = 0; i < 64; i++)
        {
            total += hist.At<float>(i);
        }

        for (var i = 0; i < 64; i++)
        {
            values[i] = total > 0 ? hist.At<float>(i) / (float)total : 0;
        }

        hist.Dispose();
        return values;
    }

    private static ulong ComputePerceptualHash(Mat gray)
    {
        using var small = new Mat();
        Cv2.Resize(gray, small, new Size(HashSize + 1, HashSize));

        var mean = Cv2.Mean(small).Val0;
        ulong hash = 0;
        var bit = 0;
        for (var y = 0; y < HashSize; y++)
        {
            for (var x = 0; x < HashSize; x++)
            {
                if (small.At<byte>(y, x) >= mean)
                {
                    hash |= 1UL << bit;
                }

                bit++;
            }
        }

        return hash;
    }

    private static double ComputeSsimGray(Mat a, Mat b)
    {
        if (a.Size() != b.Size())
        {
            using var resized = new Mat();
            Cv2.Resize(b, resized, a.Size());
            return ComputeSsimGray(a, resized);
        }

        var fa = new Mat();
        var fb = new Mat();
        a.ConvertTo(fa, MatType.CV_32F);
        b.ConvertTo(fb, MatType.CV_32F);

        var muA = Cv2.Mean(fa).Val0;
        var muB = Cv2.Mean(fb).Val0;
        var sigmaA = ComputeVariance(fa, muA);
        var sigmaB = ComputeVariance(fb, muB);
        var sigmaAB = ComputeCovariance(fa, fb, muA, muB);

        const double c1 = 6.5025;
        const double c2 = 58.5225;
        var num = (2 * muA * muB + c1) * (2 * sigmaAB + c2);
        var den = (muA * muA + muB * muB + c1) * (sigmaA + sigmaB + c2);
        fa.Dispose();
        fb.Dispose();
        return den <= 0 ? 0 : num / den;
    }

    private static double ComputeVariance(Mat m, double mean)
    {
        using var diff = new Mat();
        Cv2.Subtract(m, new Scalar(mean), diff);
        Cv2.Multiply(diff, diff, diff);
        return Cv2.Mean(diff).Val0;
    }

    private static double ComputeCovariance(Mat a, Mat b, double meanA, double meanB)
    {
        using var da = new Mat();
        using var db = new Mat();
        Cv2.Subtract(a, new Scalar(meanA), da);
        Cv2.Subtract(b, new Scalar(meanB), db);
        Cv2.Multiply(da, db, da);
        return Cv2.Mean(da).Val0;
    }
}

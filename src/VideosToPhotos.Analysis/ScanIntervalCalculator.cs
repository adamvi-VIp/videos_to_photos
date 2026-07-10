namespace VideosToPhotos.Analysis;

public static class ScanIntervalCalculator
{
    public static double GetScanInterval(double durationSeconds) => durationSeconds switch
    {
        < 5 => 0.5,
        < 15 => 1.0,
        < 60 => 2.0,
        < 300 => 5.0,
        _ => Math.Min(15.0, durationSeconds / 40.0)
    };

    public static int EstimateTargetFrameCount(double durationSeconds) => durationSeconds switch
    {
        < 5 => 4,
        < 15 => 6,
        < 60 => 12,
        < 300 => 22,
        _ => 30
    };
}

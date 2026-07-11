using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Analysis;

public static class FrameCapper
{
    public static List<FrameCandidate> ApplyCap(List<FrameCandidate> candidates, ExtractionSettings settings)
    {
        if (candidates.Count <= settings.MaxFramesPerVideo)
        {
            return EnsureMinimum(candidates.OrderBy(c => c.TimestampSeconds).ToList(), settings);
        }

        var protectedOnes = candidates.Where(c => c.IsProtected).ToList();
        var others = candidates.Where(c => !c.IsProtected)
            .OrderByDescending(c => c.Priority)
            .ThenByDescending(c => c.VisualDifferenceScore ?? 0)
            .ThenByDescending(c => c.QualityScore)
            .ToList();

        var result = new List<FrameCandidate>(protectedOnes);
        foreach (var candidate in others)
        {
            if (result.Count >= settings.MaxFramesPerVideo)
            {
                break;
            }

            result.Add(candidate);
        }

        return EnsureMinimum(result.OrderBy(c => c.TimestampSeconds).ToList(), settings);
    }

    private static List<FrameCandidate> EnsureMinimum(List<FrameCandidate> candidates, ExtractionSettings settings)
    {
        if (candidates.Count >= settings.MinFramesPerVideo)
        {
            return candidates;
        }

        return candidates;
    }
}

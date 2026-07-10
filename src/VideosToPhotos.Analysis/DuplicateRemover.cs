using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Analysis;

public static class DuplicateRemover
{
    public static List<FrameCandidate> RemoveDuplicates(
        List<FrameCandidate> candidates,
        ExtractionSettings settings)
    {
        if (candidates.Count <= 1)
        {
            return candidates;
        }

        var sorted = candidates.OrderBy(c => c.TimestampSeconds).ToList();
        var kept = new List<FrameCandidate>();

        foreach (var candidate in sorted)
        {
            var duplicateOf = kept.LastOrDefault(k =>
                Math.Abs(k.TimestampSeconds - candidate.TimestampSeconds) < settings.MinTimeBetweenFramesSeconds &&
                AreSimilar(k, candidate, settings));

            if (duplicateOf is null)
            {
                kept.Add(candidate);
                continue;
            }

            if (candidate.IsProtected && !duplicateOf.IsProtected)
            {
                kept.Remove(duplicateOf);
                kept.Add(candidate);
                continue;
            }

            if (duplicateOf.IsProtected && !candidate.IsProtected)
            {
                continue;
            }

            if (candidate.QualityScore > duplicateOf.QualityScore ||
                (Math.Abs(candidate.QualityScore - duplicateOf.QualityScore) < 0.01 && candidate.Priority > duplicateOf.Priority))
            {
                kept.Remove(duplicateOf);
                kept.Add(candidate);
            }
        }

        return kept.OrderBy(c => c.TimestampSeconds).ToList();
    }

    private static bool AreSimilar(FrameCandidate a, FrameCandidate b, ExtractionSettings settings)
    {
        var hashDist = FrameMetrics.HammingDistance(a.PerceptualHash, b.PerceptualHash);
        var hashSimilarity = 1.0 - hashDist / 64.0;
        return hashSimilarity >= settings.DuplicateSimilarityThreshold;
    }
}

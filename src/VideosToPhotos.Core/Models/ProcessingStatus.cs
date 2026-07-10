namespace VideosToPhotos.Core.Models;

public enum ProcessingStatus
{
    Pending,
    Probing,
    Analyzing,
    Exporting,
    Completed,
    Failed,
    Cancelled,
    Skipped
}

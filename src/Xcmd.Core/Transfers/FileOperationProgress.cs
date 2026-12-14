// @implements queue-operations
namespace Xcmd.Core.Transfers;

public static class FileOperationProgress
{
    public static double Fraction(FileOperationJob job)
    {
        if (job.State is FileOperationState.Queued or FileOperationState.Counting)
            return 0;
        if (job.TotalBytes > 0)
            return Math.Clamp((job.ProcessedBytes + (double)job.CurrentFileBytes) / job.TotalBytes, 0, 1);
        if (job.TotalFiles > 0)
            return Math.Clamp((double)job.ProcessedFiles / job.TotalFiles, 0, 1);
        return job.IsFinished ? 1 : 0;
    }

    public static TimeSpan? Remaining(FileOperationJob job, TimeSpan elapsed)
    {
        var fraction = Fraction(job);
        if (elapsed.TotalSeconds < 1 || fraction <= 0 || fraction >= 1 || !job.TotalsComplete)
            return null;
        var seconds = Math.Min(TimeSpan.MaxValue.TotalSeconds - 1, elapsed.TotalSeconds * (1 - fraction) / fraction);
        return TimeSpan.FromSeconds(seconds);
    }
}

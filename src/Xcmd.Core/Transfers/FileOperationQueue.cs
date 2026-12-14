// @implements queue-operations, recover-operations
namespace Xcmd.Core.Transfers;

public sealed class FileOperationQueue(FileOperationRunner runner)
{
    private readonly List<FileOperationJob> jobs = [];
    private bool draining;
    public IReadOnlyList<FileOperationJob> Jobs => jobs;
    public bool HasPendingWork => jobs.Any(job => !job.IsFinished);
    public bool IsWaitingForDecision => jobs.Any(job => job.State is FileOperationState.WaitingForConflict or FileOperationState.WaitingForError);
    public Task Completion { get; private set; } = Task.CompletedTask;
    public event Action? Changed;
    public event Action<FileOperationJob>? Finished;

    public FileOperationJob Enqueue(FileOperationRequest request)
    {
        var job = new FileOperationJob(jobs.Count == 0 ? 1 : jobs[^1].Id + 1, request with
        {
            Sources = request.Sources.Where(entry => !entry.IsParent).ToArray()
        });
        jobs.Add(job);
        Changed?.Invoke();
        if (!draining)
            Completion = DrainAsync();
        return job;
    }

    public void Cancel(FileOperationJob job)
    {
        if (job.IsFinished)
            return;
        var queued = job.State == FileOperationState.Queued;
        job.Cancel();
        if (queued)
        {
            job.Outcomes.AddRange(job.Request.Sources.Select(entry => new FileOutcome(entry.FullPath, null, FileOutcomeKind.NotStarted)));
            job.State = FileOperationState.Cancelled;
            job.DisposeCancellation();
        }
        Changed?.Invoke();
    }

    public void CancelAll()
    {
        foreach (var job in jobs.ToArray())
            Cancel(job);
    }

    private async Task DrainAsync()
    {
        draining = true;
        try
        {
            while (jobs.FirstOrDefault(job => job.State == FileOperationState.Queued) is { } job)
            {
                try
                {
                    await runner.RunAsync(job, () => Changed?.Invoke());
                }
                catch (Exception error)
                {
                    job.Outcomes.Add(new(job.CurrentPath ?? "", null, FileOutcomeKind.Failed, error.Message));
                    job.State = FileOperationState.Failed;
                }
                finally { job.DisposeCancellation(); }
                Changed?.Invoke();
                Finished?.Invoke(job);
            }
        }
        finally { draining = false; Changed?.Invoke(); }
    }
}

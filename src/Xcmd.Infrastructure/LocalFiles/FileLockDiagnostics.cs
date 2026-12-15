// @implements windows-file-actions
using System.ComponentModel;
using Xcmd.Core.Transfers;

namespace Xcmd.Infrastructure.LocalFiles;

/// <summary>Failures that make the diagnostics look for processes that use the paths. Sharing violations always do.</summary>
[Flags]
internal enum FileUserInspection
{
    SharingViolation = 0,
    AccessDenied = 1,
    AnyFileFailure = 2,
}

internal static class FileLockDiagnostics
{
    public static async Task RunAsync(Func<Task> action, string[] paths, CancellationToken token = default,
        FileUserInspection inspection = FileUserInspection.SharingViolation)
    {
        await RunAsync(async () => { await action().ConfigureAwait(false); return true; }, paths, token, inspection).ConfigureAwait(false);
    }

    public static async Task<T> RunAsync<T>(Func<Task<T>> action, string[] paths, CancellationToken token = default,
        FileUserInspection inspection = FileUserInspection.SharingViolation)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (Exception error) when (ShouldInspect(error, inspection))
        {
            var users = await WindowsFileUsers.FindAsync(paths, token).ConfigureAwait(false);
            if (users.Length == 0 && !IsSharingError(error))
                throw;
            var detail = users.Length == 0 ? "The process using this item could not be identified. " : "";
            throw new FileInUseException(detail + error.Message, users, error);
        }
    }

    private static bool ShouldInspect(Exception error, FileUserInspection inspection) =>
        IsSharingError(error) ||
        inspection.HasFlag(FileUserInspection.AccessDenied) && FileOperationError.IsAccessDenied(error) ||
        inspection.HasFlag(FileUserInspection.AnyFileFailure) && error is IOException or UnauthorizedAccessException;

    private static bool IsSharingError(Exception error) =>
        (error is Win32Exception native ? native.NativeErrorCode : error.HResult & 0xFFFF) is 32 or 33 ||
        error.InnerException is { } inner && IsSharingError(inner);
}

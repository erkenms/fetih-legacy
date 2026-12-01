namespace Fetih.Patch;

// Windows AV (Defender), Explorer, and closing processes briefly hold handles on newly written
// or renamed files. Every file mutation in the patcher/launcher goes through here so transient
// sharing/access violations are retried instead of aborting the update.
public static class FileOps
{
    public static TimeSpan DefaultRetryWindow { get; set; } = TimeSpan.FromSeconds(10);

    public static void MoveWithRetry(string source, string destination, bool overwrite, CancellationToken ct = default, TimeSpan? timeout = null)
    {
        var dir = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        Retry(() => File.Move(source, destination, overwrite), ct, timeout);
    }

    public static void DeleteWithRetry(string path, CancellationToken ct = default, TimeSpan? timeout = null)
    {
        if (!File.Exists(path))
            return;

        Retry(() =>
        {
            if (File.Exists(path))
                File.Delete(path);
        }, ct, timeout);
    }

    // Copies via a sibling temp file then renames into place so an interrupted copy never leaves
    // a half-written target on disk.
    public static void CopyAtomicWithRetry(string source, string destination, CancellationToken ct = default, TimeSpan? timeout = null)
    {
        var dir = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Retry(() => File.Copy(source, temp, overwrite: true), ct, timeout);
            MoveWithRetry(temp, destination, overwrite: true, ct, timeout);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    public static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Best-effort cleanup
        }
    }

    // Retries an action that may fail with transient Windows file-lock errors.
    public static void Retry(Action action, CancellationToken ct = default, TimeSpan? timeout = null)
    {
        var limit = timeout ?? DefaultRetryWindow;
        var deadline = Environment.TickCount64 + (long)limit.TotalMilliseconds;
        var delayMs = 50;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (IsTransientFileError(ex) && Environment.TickCount64 < deadline)
            {
                var remaining = (int)Math.Max(1, deadline - Environment.TickCount64);
                var wait = Math.Min(delayMs, remaining);
                if (ct.WaitHandle.WaitOne(wait))
                    ct.ThrowIfCancellationRequested();
                delayMs = Math.Min(delayMs * 2, 500);
            }
        }
    }

    public static bool IsTransientFileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException
        && ex is not FileNotFoundException
        && ex is not DirectoryNotFoundException
        && ex is not PathTooLongException;
}

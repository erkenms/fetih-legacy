namespace Fetih.Patch;

// Staging, atomic swap, rollback and cleanup for Fetih.exe self-updates.
// Staged as a non-.exe file under .launcher/ so Windows Defender doesn't scan it before the
// final rename, and the running exe is moved to a per-PID backup name so a locked Fetih.old.exe
// from an earlier run can never block an update or retry.
public static class SelfUpdate
{
    public static string StagedPath(string root) =>
        Path.Combine(root, LocalState.Folder, "launcher.next.tmp");

    public static string NextBackupPath(string root, int pid)
    {
        var basePath = Path.Combine(root, $"Fetih.old.{pid}.exe");
        if (!File.Exists(basePath))
            return basePath;
        return Path.Combine(root, $"Fetih.old.{pid}.{Guid.NewGuid():N}.exe");
    }

    // Reuses an already-downloaded verified staged file on retry instead of re-downloading
    public static bool HasValidStaged(string root, PatchFileEntry entry)
    {
        var staged = StagedPath(root);
        var info = new FileInfo(staged);
        if (!info.Exists || info.Length != entry.Size)
            return false;
        try
        {
            return string.Equals(SyncPlan.Sha256Of(staged), entry.Sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (FileOps.IsTransientFileError(ex))
        {
            return false;
        }
    }

    // Moves the running exe to backupPath, then moves stagedPath into selfPath.
    // Rolls back if placing the new exe fails so selfPath is never left missing.
    public static void Swap(string selfPath, string stagedPath, string backupPath, CancellationToken ct = default)
    {
        FileOps.MoveWithRetry(selfPath, backupPath, overwrite: false, ct);
        try
        {
            FileOps.MoveWithRetry(stagedPath, selfPath, overwrite: true, ct);
        }
        catch
        {
            try
            {
                if (!File.Exists(selfPath) && File.Exists(backupPath))
                    FileOps.MoveWithRetry(backupPath, selfPath, overwrite: false, CancellationToken.None);
            }
            catch
            {
                // Best-effort rollback; original exception is more informative
            }
            throw;
        }
    }

    // Best-effort rollback if starting the new exe failed after Swap succeeded.
    // Returns true if selfPath was restored to the original exe; false if the new exe remains at selfPath.
    public static bool TryRollbackAfterSwap(string selfPath, string stagedPath, string backupPath)
    {
        try
        {
            if (File.Exists(selfPath) && File.Exists(backupPath))
            {
                FileOps.MoveWithRetry(selfPath, stagedPath, overwrite: true, CancellationToken.None, TimeSpan.FromSeconds(3));
                FileOps.MoveWithRetry(backupPath, selfPath, overwrite: false, CancellationToken.None, TimeSpan.FromSeconds(3));
                return true;
            }
        }
        catch
        {
            // Leave new exe in place if rollback can't complete; caller handles that state
        }
        return false;
    }

    // Best-effort cleanup of old/new launcher leftovers from previous self-updates.
    public static void CleanupLeftovers(string root, bool waitForLocks, CancellationToken ct = default)
    {
        if (!Directory.Exists(root))
            return;

        var timeout = waitForLocks ? TimeSpan.FromSeconds(4) : TimeSpan.Zero;
        IEnumerable<string> candidates;
        try
        {
            candidates = Directory.EnumerateFiles(root, "Fetih.old*.exe")
                .Concat(Directory.EnumerateFiles(root, "Fetih.new*.exe"))
                .ToList();
        }
        catch
        {
            return;
        }

        foreach (var path in candidates)
        {
            try
            {
                if (waitForLocks)
                    FileOps.DeleteWithRetry(path, ct, timeout);
                else
                    FileOps.TryDelete(path);
            }
            catch
            {
                // Never block startup on a still-locked old copy; the next start will remove it
            }
        }
    }
}

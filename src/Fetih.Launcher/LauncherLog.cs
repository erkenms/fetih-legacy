using Fetih.Patch;

namespace Fetih.Launcher;

// Lightweight diagnostic log in .launcher/launcher.log so update failures have full context
// without cluttering the UI. Best-effort: logging must never throw.
sealed class LauncherLog
{
    const long MaxBytes = 512 * 1024;
    readonly Lock _gate = new();

    public string FilePath { get; }

    public LauncherLog(string root)
    {
        this.FilePath = Path.Combine(root, LocalState.Folder, "launcher.log");
    }

    public void Info(string message) => this.Write("INFO", message);

    public void Error(string message, Exception? ex = null)
    {
        var text = ex == null ? message : $"{message}\n{ex}";
        this.Write("ERROR", text);
    }

    void Write(string level, string message)
    {
        try
        {
            lock (_gate)
            {
                var dir = Path.GetDirectoryName(this.FilePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                var info = new FileInfo(this.FilePath);
                if (info.Exists && info.Length > MaxBytes)
                {
                    var prev = this.FilePath + ".1";
                    FileOps.TryDelete(prev);
                    File.Move(this.FilePath, prev, overwrite: true);
                }
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{Environment.ProcessId}] [{level}] {message}{Environment.NewLine}";
                File.AppendAllText(this.FilePath, line);
            }
        }
        catch
        {
            // Never fail the launcher because of logging
        }
    }
}

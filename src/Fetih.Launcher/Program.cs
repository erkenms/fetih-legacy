using System.Diagnostics;
using System.Text.Json;
using Fetih.Launcher;
using Fetih.Patch;
using static Fetih.Launcher.Native;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

// Fetih.exe [--after <pid>] [--repair] | --uninstall
var self = Environment.ProcessPath!;
var root = Path.GetDirectoryName(self)!;
var embedded = Art.Bytes(LauncherSettings.FileName);
try
{
    Install.Channel = embedded != null ? LauncherSettings.Parse(embedded).Channel : null;
}
catch (JsonException)
{
    // An unreadable baked-in launcher.json fails later with its own message
}

try
{
    if (args is ["--uninstall"])
    {
        Install.Uninstall();
        return 0;
    }

    // One launcher per user. Two at once fight over Fetih.exe and the game files, and players
    // click again when nothing seems to happen. After a self-update (--after) the new one waits
    // for the old one to close; any other start brings the open one forward.
    using var single = new Mutex(false, @"Local\" + Install.Id);
    int? previous = args is ["--after", var afterText, ..] && int.TryParse(afterText, out var parsedPid) ? parsedPid : null;
    if (previous != null)
        args = args[2..];
    bool owned;
    try
    {
        owned = single.WaitOne(previous != null ? TimeSpan.FromSeconds(30) : TimeSpan.Zero);
    }
    catch (AbandonedMutexException)
    {
        owned = true;
    }
    if (!owned)
    {
        var open = FindWindow(Install.Id, null);
        if (open != 0)
        {
            if (IsIconic(open) != 0)
                ShowWindow(open, SW_RESTORE);
            SetForegroundWindow(open);
        }
        return 0;
    }

    try
    {
        if (previous != null)
        {
            try
            {
                using var old = Process.GetProcessById(previous.Value);
                old.WaitForExit(10_000);
            }
            catch (Exception)
            {
                // Already gone or inaccessible
            }
        }

        // First start, from wherever the browser saved it
        if (!Install.IsInstalledCopy(self))
        {
            Install.Run(self, embedded);
            single.ReleaseMutex();
            owned = false;
            Restart(Install.Exe, args);
            return 0;
        }

        var log = new LauncherLog(root);
        log.Info($"Start: self={self}, after={previous?.ToString() ?? "none"}, args=[{string.Join(' ', args)}]");

        SelfUpdate.CleanupLeftovers(root, waitForLocks: previous != null);

        var settingsPath = Path.Combine(root, LauncherSettings.FileName);
        LauncherSettings settings;
        try
        {
            settings = LauncherSettings.Parse(File.Exists(settingsPath)
                ? File.ReadAllBytes(settingsPath)
                : embedded ?? throw new FileNotFoundException("launcher.json yok.", settingsPath));
        }
        catch (JsonException) when (embedded != null)
        {
            // An install older than the exe (no "patch" before the move to indir); the manifest
            // would fix it, but the manifest's address is what's missing
            settings = LauncherSettings.Parse(embedded);
            File.WriteAllBytes(settingsPath, embedded);
        }

        var repair = args.Contains("--repair");

        return LauncherWindow.Run(new Updater(root, self, settings, repair, previous != null, args, log));
    }
    finally
    {
        if (owned)
            single.ReleaseMutex();
    }
}
catch (Exception ex)
{
    new LauncherLog(root).Error("Fatal startup error", ex);
    MessageBox(0, ex.Message, Install.Name, MB_ICONERROR);
    return 1;
}

static void Restart(string exe, IEnumerable<string> args)
{
    var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
    foreach (var arg in args)
        start.ArgumentList.Add(arg);
    Process.Start(start);
}

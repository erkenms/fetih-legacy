using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.Win32;
using Fetih.Patch;
using static Fetih.Launcher.Native;

namespace Fetih.Launcher;

enum Phase { Checking, Updating, Ready, Failed, Closing }

// Every start: launcher.json, the manifest, self-update, the files, then the game
sealed class Updater(string root, string selfPath, LauncherSettings settings, bool repair, string[] args)
{
    readonly HttpClient _http = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Brotli | DecompressionMethods.Deflate,
        ConnectTimeout = TimeSpan.FromSeconds(15),
    })
    {
        Timeout = TimeSpan.FromSeconds(60),
    };

    readonly CancellationTokenSource _stop = new();
    Task? _work;
    PatchSync? _sync;
    PatchManifest? _manifest;

    public Action? Changed { get; set; }
    public nint Owner { get; set; }
    public volatile Phase Phase = Phase.Checking;
    public volatile string Status = "Sunucuya bağlanılıyor...";
    // Why it failed, under the status in small type
    public volatile string Detail = "";
    public long Total;
    public long Done => _sync?.DoneBytes ?? 0;

    public static string NewExe(string root) => Path.Combine(root, "Fetih.new.exe");

    public static string OldExe(string root) => Path.Combine(root, "Fetih.old.exe");

    string GameSetUpPath => SyncPlan.FullPath(root, GameSetUp.RelativePath);

    public void Start() => this.Begin(repair);

    public void Retry() => this.Begin(false);

    public void Repair() => this.Begin(true);

    public void Stop()
    {
        _stop.Cancel();
        try
        {
            _work?.Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException)
        {
        }
    }

    void Begin(bool checkAll)
    {
        if (_work is { IsCompleted: false })
            return;
        this.Set(Phase.Checking, checkAll ? "Dosyalar denetleniyor..." : "Sunucuya bağlanılıyor...");
        _work = Task.Run(() => this.SyncAsync(checkAll));
    }

    async Task SyncAsync(bool checkAll)
    {
        var ct = _stop.Token;
        try
        {
            var patchBase = settings.PatchBase;
            PatchManifest manifest;
            // A fresh network often fails its first lookups ("No such host is known"): try
            // quietly for about half a minute before asking
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    manifest = await PatchSync.FetchManifestAsync(_http, patchBase, ct);
                    break;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException && !ct.IsCancellationRequested)
                {
                    if (attempt < 6)
                    {
                        this.Set(Phase.Checking, $"Sunucuya bağlanılıyor... ({attempt + 1}. deneme)");
                        await Task.Delay(TimeSpan.FromSeconds(attempt * 2), ct);
                        continue;
                    }
                    attempt = 0;
                    var answer = MessageBox(this.Owner, $"Sunucuya ulaşılamadı.\n\n{patchBase}\n{ex.Message}", Install.Name, MB_RETRYCANCEL | MB_ICONWARNING);
                    if (answer != IDRETRY)
                    {
                        this.Set(Phase.Closing, "");
                        return;
                    }
                }
            }
            _manifest = manifest;
            var sync = new PatchSync(_http, patchBase, root);
            _sync = sync;

            foreach (var folder in manifest.Folders)
                Directory.CreateDirectory(SyncPlan.FullPath(root, folder));

            var state = LocalState.Load(root);
            if (!SyncPlan.LauncherIsCurrent(selfPath, manifest, state, out var self))
            {
                this.Set(Phase.Checking, "Başlatıcı güncelleniyor...");
                var next = NewExe(root);
                var old = OldExe(root);
                await sync.DownloadFileAsync(manifest.Launcher!, next, ct);
                // Windows lets a running exe be renamed, not overwritten: swap in place, so the
                // new one starts right away and the old file goes on its next start
                if (File.Exists(old))
                    File.Delete(old);
                File.Move(selfPath, old);
                try
                {
                    File.Move(next, selfPath);
                }
                catch
                {
                    File.Move(old, selfPath);
                    throw;
                }
                // Started while this window still shows; it waits for this one to close
                this.Set(Phase.Checking, "Başlatıcı yeniden açılıyor...");
                var start = new ProcessStartInfo(selfPath) { UseShellExecute = false, WorkingDirectory = root };
                start.ArgumentList.Add("--after");
                start.ArgumentList.Add(Environment.ProcessId.ToString());
                foreach (var arg in args)
                    start.ArgumentList.Add(arg);
                Process.Start(start);
                this.Set(Phase.Closing, "");
                return;
            }
            state = state with { Launcher = self };

            if (checkAll)
                this.Set(Phase.Checking, "Dosyalar denetleniyor...");
            var plan = SyncPlan.Create(root, manifest, state, checkAll);
            while (plan.HasWork && this.GameIsRunning())
            {
                var answer = MessageBox(this.Owner, "Oyun açık. Güncellemek için oyunu kapat.", Install.Name, MB_RETRYCANCEL | MB_ICONINFORMATION);
                if (answer != IDRETRY)
                {
                    this.Set(Phase.Failed, "Oyun açıkken güncellenemez. Tekrar denemek için Oyna'ya bas.");
                    return;
                }
            }

            if (plan.HasWork)
            {
                Interlocked.Exchange(ref this.Total, plan.DownloadBytes);
                this.Set(Phase.Updating, plan.Download.Count > 0 ? $"{plan.Download.Count} dosya indiriliyor..." : "Dosyalar güncelleniyor...");
            }
            state = await sync.ApplyAsync(manifest, plan, state, ct);

            if (!state.GameSetUp && File.Exists(this.GameSetUpPath))
            {
                GameSetUp.SetHighQuality(this.GameSetUpPath);
                state = state with { GameSetUp = true };
                state.Save(root);
            }

            this.Set(Phase.Ready, "Oyun hazır.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            this.Detail = ex.Message;
            this.Set(Phase.Failed, "Güncelleme yarıda kaldı. Tekrar denemek için Oyna'ya bas.");
        }
    }

    bool GameIsRunning()
    {
        var exe = _manifest == null ? null : SyncPlan.FullPath(root, _manifest.Start);
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe ?? "Conquer.exe")))
        {
            try
            {
                if (exe == null || string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch (Exception)
            {
                return true; // Can't see its path; better ask than break a running game
            }
        }
        return false;
    }

    public bool StartGame()
    {
        if (this.Phase != Phase.Ready || _manifest == null)
            return false;
        var exe = SyncPlan.FullPath(root, _manifest.Start);
        try
        {
            UnmarkDpiAware(exe);
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = root });
            return true;
        }
        catch (Exception ex)
        {
            MessageBox(this.Owner, $"Oyun başlatılamadı.\n\n{exe}\n{ex.Message}", Install.Name, MB_ICONERROR);
            return false;
        }
    }

    // Earlier launchers set Windows' "high DPI scaling: application" for the game, which left it
    // drawing tiny at the screen's real size
    static void UnmarkDpiAware(string exe)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers", writable: true);
        if (key?.GetValue(exe) is "~ HIGHDPIAWARE")
            key.DeleteValue(exe);
    }

    string FetihIniPath => SyncPlan.FullPath(root, FetihIni.RelativePath);

    public int Fps
    {
        get => FetihIni.ReadFps(this.FetihIniPath);
        set => FetihIni.WriteFps(this.FetihIniPath, value);
    }

    public bool Busy => _work is { IsCompleted: false };

    void Set(Phase phase, string status)
    {
        if (phase != Phase.Failed)
            this.Detail = "";
        this.Status = status;
        this.Phase = phase;
        this.Changed?.Invoke();
    }
}

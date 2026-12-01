using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using Microsoft.Win32;
using Fetih.Patch;
using static Fetih.Launcher.Native;

namespace Fetih.Launcher;

enum Phase { Checking, Updating, Ready, Failed, Closing }

// Every start: launcher.json, the manifest, self-update, the files, then the game
sealed class Updater(
    string root,
    string selfPath,
    LauncherSettings settings,
    bool repair,
    bool afterSelfUpdate,
    string[] args,
    LauncherLog log)
{
    readonly HttpClient _http = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Brotli | DecompressionMethods.Deflate,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        MaxConnectionsPerServer = 16,
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    readonly CancellationTokenSource _stop = new();
    Task? _work;
    PatchSync? _sync;
    PatchManifest? _manifest;
    bool _pendingRestart;

    public Action? Changed { get; set; }
    public nint Owner { get; set; }
    public volatile Phase Phase = Phase.Checking;
    public volatile string Status = "Sunucuya bağlanılıyor...";
    // Why it failed, under the status in small type
    public volatile string Detail = "";
    public long Total;
    public int TotalFiles;
    public long Done => _sync?.DoneBytes ?? 0;
    public int DoneFiles => _sync?.DoneFiles ?? 0;
    public double BytesPerSecond => _sync?.BytesPerSecond ?? 0;
    public string LogPath => log.FilePath;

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
        _http.Dispose();
        _stop.Dispose();
    }

    void Begin(bool checkAll)
    {
        if (_work is { IsCompleted: false })
            return;
        Interlocked.Exchange(ref this.Total, 0);
        Volatile.Write(ref this.TotalFiles, 0);
        _sync = null;
        this.Set(Phase.Checking, checkAll ? "Dosyalar denetleniyor..." : "Sunucuya bağlanılıyor...");
        _work = Task.Run(() => this.SyncAsync(checkAll));
    }

    async Task SyncAsync(bool checkAll)
    {
        var ct = _stop.Token;
        try
        {
            if (_pendingRestart)
            {
                log.Info("Retrying launch of already-swapped launcher");
                this.Set(Phase.Checking, "Başlatıcı yeniden açılıyor...");
                await this.StartUpdatedLauncherAsync(ct);
                _pendingRestart = false;
                this.Set(Phase.Closing, "");
                return;
            }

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
                    log.Error($"Manifest fetch attempt {attempt} failed ({patchBase})", ex);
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
            log.Info($"Manifest loaded: version={manifest.Version}, files={manifest.Files.Count}, launcher={manifest.Launcher?.Sha256[..8] ?? "none"}");

            var sync = new PatchSync(_http, patchBase, root) { Log = log.Info };
            _sync = sync;

            foreach (var folder in manifest.Folders)
                Directory.CreateDirectory(SyncPlan.FullPath(root, folder));

            var state = LocalState.Load(root);
            if (!SyncPlan.LauncherIsCurrent(selfPath, manifest, state, out var self))
            {
                if (afterSelfUpdate)
                    log.Info("Launcher still differs after --after restart; attempting update again");
                await this.SelfUpdateAsync(sync, manifest.Launcher!, ct);
                return;
            }
            FileOps.TryDelete(SelfUpdate.StagedPath(root));
            state = state with { Launcher = self };

            if (checkAll)
                this.Set(Phase.Checking, "Dosyalar denetleniyor...");
            var plan = SyncPlan.Create(root, manifest, state, checkAll);
            log.Info($"Sync plan: download={plan.Download.Count} ({plan.DownloadBytes} B), delete={plan.Delete.Count}, hashed={plan.Hashed}");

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
                Volatile.Write(ref this.TotalFiles, plan.Download.Count);
                this.Set(Phase.Updating, plan.Download.Count > 0 ? $"{plan.Download.Count} dosya indiriliyor..." : "Dosyalar güncelleniyor...");
            }
            state = await sync.ApplyAsync(manifest, plan, state, ct);

            if (!state.GameSetUp && File.Exists(this.GameSetUpPath))
            {
                GameSetUp.SetHighQuality(this.GameSetUpPath);
                state = state with { GameSetUp = true };
                state.Save(root);
            }

            log.Info("Sync complete; ready to play");
            this.Set(Phase.Ready, "Oyun hazır.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            log.Info("Sync cancelled");
        }
        catch (Exception ex)
        {
            log.Error("Sync failed", ex);
            this.Detail = FormatError(ex);
            this.Set(Phase.Failed, "Güncelleme yarıda kaldı. Tekrar denemek için Oyna'ya bas.");
        }
    }

    async Task SelfUpdateAsync(PatchSync sync, PatchFileEntry launcherEntry, CancellationToken ct)
    {
        var staged = SelfUpdate.StagedPath(root);
        if (SelfUpdate.HasValidStaged(root, launcherEntry))
        {
            log.Info($"Reusing verified staged launcher: {staged}");
        }
        else
        {
            log.Info($"Downloading launcher ({launcherEntry.CompressedSize} B compressed, sha256={launcherEntry.Sha256[..12]})");
            Interlocked.Exchange(ref this.Total, launcherEntry.CompressedSize);
            Volatile.Write(ref this.TotalFiles, 1);
            this.Set(Phase.Updating, "Başlatıcı güncelleniyor...");
            await sync.DownloadFileAsync(launcherEntry, staged, ct);
        }

        Interlocked.Exchange(ref this.Total, 0);
        Volatile.Write(ref this.TotalFiles, 0);
        this.Set(Phase.Checking, "Başlatıcı uygulanıyor...");

        var backup = SelfUpdate.NextBackupPath(root, Environment.ProcessId);
        log.Info($"Swapping launcher: self={selfPath}, backup={backup}");
        SelfUpdate.Swap(selfPath, staged, backup, ct);

        this.Set(Phase.Checking, "Başlatıcı yeniden açılıyor...");
        try
        {
            await this.StartUpdatedLauncherAsync(ct);
        }
        catch (Exception ex)
        {
            log.Error("Failed to start updated launcher; attempting rollback", ex);
            if (!SelfUpdate.TryRollbackAfterSwap(selfPath, staged, backup))
                _pendingRestart = true;
            throw;
        }

        log.Info("Updated launcher started; closing old instance");
        this.Set(Phase.Closing, "");
    }

    // Retries Process.Start briefly: Windows Defender often scans a freshly renamed unsigned .exe
    // for 1-3 seconds and causes CreateProcess to fail with ERROR_SHARING_VIOLATION / ACCESS_DENIED.
    async Task StartUpdatedLauncherAsync(CancellationToken ct)
    {
        var start = new ProcessStartInfo(selfPath) { UseShellExecute = false, WorkingDirectory = root };
        start.ArgumentList.Add("--after");
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        foreach (var arg in args)
            start.ArgumentList.Add(arg);

        var deadline = Environment.TickCount64 + 10_000;
        var delayMs = 150;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                Process.Start(start);
                return;
            }
            catch (Exception ex) when ((ex is Win32Exception or IOException or UnauthorizedAccessException) && Environment.TickCount64 < deadline)
            {
                log.Info($"Waiting to start updated launcher ({ex.GetType().Name}: {ex.Message})");
                await Task.Delay(delayMs, ct);
                delayMs = Math.Min(delayMs * 2, 1000);
            }
        }
    }

    bool GameIsRunning()
    {
        var exe = _manifest == null ? null : SyncPlan.FullPath(root, _manifest.Start);
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe ?? "Conquer.exe"));
        try
        {
            foreach (var process in processes)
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
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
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
            log.Info($"Started game: {exe}");
            return true;
        }
        catch (Exception ex)
        {
            log.Error($"Failed to start game: {exe}", ex);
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

    static string FormatError(Exception ex) => ex switch
    {
        HttpRequestException http when http.StatusCode is { } code => $"Sunucu hatası ({(int)code}).",
        HttpRequestException => "Bağlantı kesildi.",
        TimeoutException or TaskCanceledException => "Bağlantı zaman aşımına uğradı.",
        UnauthorizedAccessException => "Dosyaya erişilemedi (antivirüs veya başka bir program engelliyor olabilir).",
        Win32Exception => "Başlatıcı açılamadı (antivirüs engelliyor olabilir).",
        IOException io when (io.HResult & 0xFFFF) is 32 or 33 => "Dosya başka bir program tarafından kullanılıyor.",
        IOException io when (io.HResult & 0xFFFF) is 112 => "Diskte yeterli boş alan yok.",
        _ => ex.Message,
    };

    void Set(Phase phase, string status)
    {
        if (phase != Phase.Failed)
            this.Detail = "";
        this.Status = status;
        this.Phase = phase;
        this.Changed?.Invoke();
    }
}

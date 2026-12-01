using System.Net;
using System.Text;
using Fetih.Patch;
using Xunit;

namespace Fetih.Patch.Tests;

public sealed class SyncTests : IDisposable
{
    readonly string _temp = Path.Combine(Path.GetTempPath(), "fetih-sync-tests-" + Guid.NewGuid().ToString("N"));
    readonly string _client;
    readonly string _install;
    readonly FakeServer _server;

    public SyncTests()
    {
        _client = Path.Combine(_temp, "client");
        _install = Path.Combine(_temp, "install");
        Directory.CreateDirectory(_client);
        Directory.CreateDirectory(_install);
        _server = new FakeServer(Path.Combine(_temp, "patch"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_temp))
            Directory.Delete(_temp, recursive: true);
    }

    void Client(string path, string text)
    {
        var full = Path.Combine(_client, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    string Installed(string path) => File.ReadAllText(Path.Combine(_install, path));

    PatchManifest Publish() => PatchPublisher.Publish(new PatchPublishOptions
    {
        ClientDirectory = _client,
        PatchDirectory = Path.Combine(_temp, "patch"),
    }).Manifest;

    async Task<(LocalState State, SyncPlan Plan, PatchSync Sync)> Sync(LocalState state, bool repair = false)
    {
        var http = new HttpClient(_server);
        var baseUri = new Uri("http://fetih.test/");
        var manifest = await PatchSync.FetchManifestAsync(http, baseUri, CancellationToken.None);
        var plan = SyncPlan.Create(_install, manifest, state, repair);
        var sync = new PatchSync(http, baseUri, _install) { RetryDelay = TimeSpan.Zero };
        return (await sync.ApplyAsync(manifest, plan, state, CancellationToken.None), plan, sync);
    }

    [Fact]
    public async Task FirstSyncDownloadsEverythingAndASecondStartHashesNothing()
    {
        Client("Conquer.exe", "exe");
        Client("ini/Shop.dat", new string('s', 5000));
        Client("ini/GameSetUp.ini", "[ScreenMode]\r\n");
        Client("empty.txt", "");
        Publish();

        var (state, plan, sync) = await Sync(new LocalState());
        Assert.Equal(4, plan.Download.Count);
        Assert.Equal(plan.DownloadBytes, sync.DoneBytes);
        Assert.Equal("exe", Installed("Conquer.exe"));
        Assert.Equal(3, state.Files.Count);
        Assert.Equal("", Installed("empty.txt"));
        Assert.NotNull(state.Version);

        var again = SyncPlan.Create(_install, PatchManifestJson.LoadFile(Path.Combine(_temp, "patch", "manifest.json")), LocalState.Load(_install));
        Assert.False(again.HasWork);
        Assert.Equal(0, again.Hashed);
    }

    [Fact]
    public async Task OneChangedFileIsTheOnlyDownloadAndRemovedFilesGo()
    {
        Client("Conquer.exe", "exe");
        Client("a.dat", "a1");
        Client("old.dat", "old");
        Publish();
        var (state, _, _) = await Sync(new LocalState());
        File.WriteAllText(Path.Combine(_install, "mine.txt"), "not ours");

        Client("a.dat", "a2");
        File.Delete(Path.Combine(_client, "old.dat"));
        Publish();
        var (_, plan, _) = await Sync(state);

        Assert.Equal(["a.dat"], plan.Download.Select(e => e.Path));
        Assert.Equal(["old.dat"], plan.Delete);
        Assert.Equal("a2", Installed("a.dat"));
        Assert.False(File.Exists(Path.Combine(_install, "old.dat")));
        Assert.True(File.Exists(Path.Combine(_install, "mine.txt")));
    }

    [Fact]
    public async Task PlayerOwnedFilesAreKeptAndFetchedOnlyWhenMissing()
    {
        Client("ini/GameSetUp.ini", "server");
        Client("Log/0/Setup.ini", "server");
        Publish();
        var (state, _, _) = await Sync(new LocalState());
        File.WriteAllText(Path.Combine(_install, "ini/GameSetUp.ini"), "player");
        File.Delete(Path.Combine(_install, "Log/0/Setup.ini"));

        Client("ini/GameSetUp.ini", "server2");
        Publish();
        await Sync(state);

        Assert.Equal("player", Installed("ini/GameSetUp.ini"));
        Assert.Equal("server", Installed("Log/0/Setup.ini"));
    }

    [Fact]
    public async Task AFileChangedOnDiskIsHashedAndReplacedAndRepairChecksAll()
    {
        Client("a.dat", "aaaa");
        Client("b.dat", "bbbb");
        Publish();
        var (state, _, _) = await Sync(new LocalState());

        File.WriteAllText(Path.Combine(_install, "a.dat"), "xxxx");
        var (state2, plan, _) = await Sync(state);
        Assert.Equal(1, plan.Hashed);
        Assert.Equal(["a.dat"], plan.Download.Select(e => e.Path));
        Assert.Equal("aaaa", Installed("a.dat"));

        var (_, repair, _) = await Sync(state2, repair: true);
        Assert.Equal(2, repair.Hashed);
        Assert.False(repair.HasWork);
    }

    [Fact]
    public async Task ADroppedConnectionOrAnErrorStartsTheFileOver()
    {
        var big = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(100_000));
        Client("big.dat", big);
        Client("small.dat", "s");
        Publish();
        _server.CutAfter = 50_000;
        _server.FailFirst = 1;

        await Sync(new LocalState());

        Assert.Equal(big, Installed("big.dat"));
        Assert.Empty(Directory.GetFiles(_install, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task AnInterruptedSyncStillKnowsTheOldManifestsFiles()
    {
        Client("a.dat", "a");
        Client("old.dat", "old");
        Publish();
        var (state, _, _) = await Sync(new LocalState());

        File.Delete(Path.Combine(_client, "old.dat"));
        Client("a.dat", "a2");
        Publish();
        _server.FailAlways = true;
        await Assert.ThrowsAnyAsync<Exception>(() => Sync(state));
        _server.FailAlways = false;

        var (_, plan, _) = await Sync(LocalState.Load(_install));
        Assert.Equal(["old.dat"], plan.Delete);
    }

    [Fact]
    public void ManifestPathsCantLeaveTheFolder()
    {
        Assert.Throws<InvalidDataException>(() => SyncPlan.FullPath(_install, "../evil.exe"));
        Assert.Throws<InvalidDataException>(() => SyncPlan.FullPath(_install, "C:/Windows/evil.exe"));
        Assert.Throws<InvalidDataException>(() => SyncPlan.FullPath(_install, "a//b"));
        Assert.EndsWith("ini" + Path.DirectorySeparatorChar + "Shop.dat", SyncPlan.FullPath(_install, @"ini\Shop.dat"));
    }

    [Fact]
    public void LauncherIsCurrentByStateOrHash()
    {
        Client("Fetih.exe", "launcher-v1");
        var manifest = Publish();
        var exe = Path.Combine(_client, "Fetih.exe");

        Assert.True(SyncPlan.LauncherIsCurrent(exe, manifest, new LocalState(), out var local));
        Assert.True(SyncPlan.LauncherIsCurrent(exe, manifest, new LocalState { Launcher = local }, out _));

        Client("Fetih.exe", "launcher-v2");
        Assert.False(SyncPlan.LauncherIsCurrent(exe, manifest, new LocalState { Launcher = local }, out _));
    }

    [Fact]
    public void SelfUpdateStagingSwapRollbackAndCleanup()
    {
        Client("Fetih.exe", "launcher-v2");
        var manifest = Publish();
        var selfPath = Path.Combine(_install, "Fetih.exe");
        File.WriteAllText(selfPath, "launcher-v1");

        var staged = SelfUpdate.StagedPath(_install);
        Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
        File.WriteAllText(staged, "launcher-v2");

        Assert.True(SelfUpdate.HasValidStaged(_install, manifest.Launcher!));

        var backup1 = SelfUpdate.NextBackupPath(_install, 1234);
        Assert.EndsWith("Fetih.old.1234.exe", backup1);

        SelfUpdate.Swap(selfPath, staged, backup1);
        Assert.Equal("launcher-v2", File.ReadAllText(selfPath));
        Assert.Equal("launcher-v1", File.ReadAllText(backup1));
        Assert.False(File.Exists(staged));

        // Second backup for same PID picks a unique name instead of colliding with an existing old file
        var backup2 = SelfUpdate.NextBackupPath(_install, 1234);
        Assert.NotEqual(backup1, backup2);

        // Rollback after swap restores original exe and puts new exe back into staging
        Assert.True(SelfUpdate.TryRollbackAfterSwap(selfPath, staged, backup1));
        Assert.Equal("launcher-v1", File.ReadAllText(selfPath));
        Assert.Equal("launcher-v2", File.ReadAllText(staged));
        Assert.False(File.Exists(backup1));

        // Swap rolls back automatically if staged file is missing
        File.Delete(staged);
        var backup3 = SelfUpdate.NextBackupPath(_install, 5678);
        Assert.Throws<FileNotFoundException>(() => SelfUpdate.Swap(selfPath, staged, backup3));
        Assert.Equal("launcher-v1", File.ReadAllText(selfPath));
        Assert.False(File.Exists(backup3));

        // Cleanup removes old/new leftovers but leaves Fetih.exe alone
        File.WriteAllText(Path.Combine(_install, "Fetih.old.exe"), "old");
        File.WriteAllText(Path.Combine(_install, "Fetih.old.999.exe"), "old2");
        File.WriteAllText(Path.Combine(_install, "Fetih.new.exe"), "new");
        SelfUpdate.CleanupLeftovers(_install, waitForLocks: false);
        Assert.True(File.Exists(selfPath));
        Assert.False(File.Exists(Path.Combine(_install, "Fetih.old.exe")));
        Assert.False(File.Exists(Path.Combine(_install, "Fetih.old.999.exe")));
        Assert.False(File.Exists(Path.Combine(_install, "Fetih.new.exe")));
    }

    [Fact]
    public void FileOpsRetriesTransientLocks()
    {
        var attempts = 0;
        FileOps.Retry(() =>
        {
            attempts++;
            if (attempts == 1)
                throw new IOException("locked");
            if (attempts == 2)
                throw new UnauthorizedAccessException("av scan");
        }, timeout: TimeSpan.FromSeconds(2));
        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task StalledDownloadTimesOutAndRetriesCleanly()
    {
        Client("a.dat", new string('x', 20_000));
        Publish();
        _server.StallFirst = 1;

        var http = new HttpClient(_server);
        var baseUri = new Uri("http://fetih.test/");
        var manifest = await PatchSync.FetchManifestAsync(http, baseUri, CancellationToken.None);
        var plan = SyncPlan.Create(_install, manifest, new LocalState());
        var sync = new PatchSync(http, baseUri, _install)
        {
            RetryDelay = TimeSpan.Zero,
            ReadStallTimeout = TimeSpan.FromMilliseconds(150),
        };
        await sync.ApplyAsync(manifest, plan, new LocalState(), CancellationToken.None);

        Assert.Equal(1, sync.DoneFiles);
        Assert.Equal(new string('x', 20_000), Installed("a.dat"));
    }

    // Serves <root>/..., cut short, stalled, or failing on demand
    sealed class FakeServer(string root) : HttpMessageHandler
    {
        public long CutAfter { get; set; } = long.MaxValue;
        public int FailFirst { get; set; }
        public int StallFirst { get; set; }
        public bool FailAlways { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = Path.Combine(root, request.RequestUri!.AbsolutePath.TrimStart('/'));
            var isObject = request.RequestUri.AbsolutePath.Contains("/objects/");
            if (isObject && (FailAlways || FailFirst-- > 0))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));
            if (!File.Exists(path))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

            var body = File.ReadAllBytes(path);
            if (isObject && StallFirst-- > 0)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new StallingStream()),
                });
            }
            if (isObject && body.Length > CutAfter)
            {
                body = body[..(int)CutAfter];
                CutAfter = long.MaxValue;
            }
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(body),
            };
            return Task.FromResult(response);
        }

        sealed class StallingStream : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return 0;
            }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}

public sealed class GameSetUpTests : IDisposable
{
    readonly string _path = Path.Combine(Path.GetTempPath(), "fetih-ini-" + Guid.NewGuid().ToString("N") + ".ini");

    public void Dispose() => File.Delete(_path);

    const string Base5619 =
        "[ScreenMode]\r\nScreenModeRecord=2\r\nScrWidth=1024\r\nScrHeight=768\r\nFullScrType=1\r\n[Group]\r\nGroupRecord=0\r\n" +
        "[GameMode]\r\nLowTimes=0\r\nGameModeRecord=0\r\nHighTimes=0\r\nUserDataVer=1\r\nNormalTimes=1\r\n";

    [Fact]
    public void HighQualityIsWhatPlayExeWrote()
    {
        File.WriteAllText(_path, Base5619);
        GameSetUp.SetHighQuality(_path);
        Assert.Equal(Base5619.Replace("GameModeRecord=0", "GameModeRecord=1").Replace("HighTimes=0", "HighTimes=1"), File.ReadAllText(_path));
    }

    [Fact]
    public void MissingKeysGoIntoTheirSection()
    {
        File.WriteAllText(_path, "[GameMode]\nLowTimes=0\n\n[Group]\nGroupRecord=3\n");
        GameSetUp.SetHighQuality(_path);
        Assert.Equal("[GameMode]\nLowTimes=0\nHighTimes=1\nGameModeRecord=1\n\n[Group]\nGroupRecord=3\n", File.ReadAllText(_path));
    }

    [Fact]
    public void FpsDefaultsToTheDisplaysAndKeepsTheRest()
    {
        Assert.Equal(0, FetihIni.ReadFps(_path));
        File.WriteAllText(_path, "[Other]\r\nKey=1\r\n");
        FetihIni.WriteFps(_path, 144);
        Assert.Equal(144, FetihIni.ReadFps(_path));
        Assert.Equal("[Other]\r\nKey=1\r\n[Fetih]\r\nFps=144\r\n", File.ReadAllText(_path));
    }

    [Fact]
    public void FpsChoicesGoUpToTheDisplay()
    {
        Assert.Equal([0, 30, 60], FetihIni.FpsChoices(60));
        Assert.Equal([0, 30, 60, 75, 90, 100, 120, 144], FetihIni.FpsChoices(144));
        Assert.Equal([0, 30, 60], FetihIni.FpsChoices(0));
    }
}

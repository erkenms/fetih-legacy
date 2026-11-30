namespace Fetih.Game;

using System.Diagnostics;
using System.Runtime.InteropServices;
using Fetih.Core.Database;
using Fetih.Game.Database;
using Fetih.Game.Npcs;
using Fetih.Game.Pk;
using Fetih.Network.RPC;
using Fetih.Network.Security;
using Fetih.Network.Sockets;

internal static class Program
{
    private static async Task Main(string[] args)
    {
        Console.Title = "Fetih, Game Server";
        Console.WriteLine("\n  Fetih: Game Server\n  Spirited (C) All Rights Reserved\n  Patch 5619\n");

        var config = new ServerConfiguration(args);
        LogSetup.Configure("game", config.Logging);

        var shutdown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx => { ctx.Cancel = true; shutdown.TrySetResult(); });
        using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, ctx => { ctx.Cancel = true; shutdown.TrySetResult(); });

        PacketTrace.Configure(config.Logging?.PacketTrace);
        PacketTrace.SetDecoder(Network.Packets.PacketDecoder.For<Client>(PacketHandlers.Create));
        if (!config.Valid)
        {
            Log.Error("Invalid server configuration file");
            Log.CloseAndFlush();
            return;
        }

        if (!Step($"Unknown time zone {config.TimeZone}", () =>
            Clock.Zone = string.IsNullOrEmpty(config.TimeZone) ? TimeZoneInfo.Local : TimeZoneInfo.FindSystemTimeZoneById(config.TimeZone)))
            return;

        Log.Information("Initializing server in time zone {TimeZone}...", Clock.Zone.Id);
        DataFiles.Directory = config.Data.ResolveDirectory();
        MsgConnect.StrictAuthentication = config.Authentication.StrictAuthPass;
        ServerDbContext.Configuration = config.Database;
        AccountsRepository.Configuration = config.AccountDatabase;

        if (!await MigrateAsync(config.Database))
        {
            Log.CloseAndFlush();
            return;
        }
        if (!ServerDbContext.Ping())
        {
            Log.Error("Invalid database configuration");
            Log.CloseAndFlush();
            return;
        }

        string clientDir = config.Maps.ResolveClientDirectory();
        if (!LoadClientData(clientDir) ||
            !LoadGameData(config) ||
            !await LoadDatabaseStateAsync(config, () => shutdown.TrySetResult()))
            return;

        await Task.WhenAll(
            Kernel.Services.Randomness.StartAsync(CancellationToken.None),
            DiffieHellman.ProbablePrimes.StartAsync(CancellationToken.None));

        Log.Information("Launching server listeners...");
        var rpcServerTask = new RpcServerListener(new Remote()).StartAsync(config.RpcNetwork.Port, config.RpcNetwork.IPAddress);
        var server = new Server(config);
        var serverTask = server.StartAsync(config.GameNetwork.Port, config.GameNetwork.IPAddress);

        LogEvents.For(typeof(Program), LogEvents.ServerStart).Information(
            "Listening for new connections on {IPAddress}:{Port}",
            config.GameNetwork.IPAddress, config.GameNetwork.Port);

        await StartBackgroundLoopsAsync(config);

        var ended = await Task.WhenAny(shutdown.Task, rpcServerTask, serverTask);
        if (ended != shutdown.Task)
        {
            await ended;
            return;
        }

        await ShutdownAsync(server, TimeSpan.FromSeconds(Math.Max(1, config.Saving.ShutdownSeconds)));
    }

    private static bool LoadClientData(string dir) =>
        Step($"Can't read map data from {dir}", () =>
        {
            Kernel.Maps = new MapStore(dir);
            Kernel.World = new WorldMaps<Client>(Kernel.Maps);
            Kernel.Ground = new WorldMaps<GroundItem>(Kernel.Maps);
        }) &&
        Step($"Can't read client INI tables from {dir}", () =>
        {
            Kernel.HonorRewards = Arena.HonorRewards.Load(dir);
            Events.EventScheduler.Schedule = Events.EventSchedule.Load(dir).With(Tournaments.GuildPk.Events);
            CaptureTheFlag.Layout = WarFlagArena.Load(dir, CaptureTheFlag.MapID);
            Kernel.TutorTypes = TutorTypes.Load(dir);
            Kernel.SubClasses = SubClassTable.Load(dir);
            Kernel.Refineries = RefineryTable.Load(dir);
            Kernel.ArsenalConfig = ArsenalConfig.Load(dir);
            Kernel.Shops = ShopTable.Load(dir);
        }) &&
        Step($"Can't read ini/itemtype.dat or ini/itemadd.ini from {dir}", () =>
        {
            Kernel.ItemTypes = ItemTypeTable.Load(dir);
            Kernel.ItemAdditions = ItemAdditionTable.Load(dir);
            LogEvents.For(typeof(Program), LogEvents.ItemTypesLoaded).Information(
                "Loaded {ItemTypeCount} item types and {ItemAdditionCount} item additions",
                Kernel.ItemTypes.Count, Kernel.ItemAdditions.Count);
        }) &&
        Step($"Can't read magic tables from {dir}", () =>
        {
            Kernel.Magics = Magic.MagicTypeTable.Load(dir);
            Kernel.MagicOps = Magic.MagicTypeOpTable.Load(dir);
            Kernel.MagicEffects = Magic.MagicEffectTable.Load(dir);
            LogEvents.For(typeof(Program), LogEvents.MagicTypesLoaded).Information(
                "Loaded {MagicTypeCount} spell levels", Kernel.Magics.Count);
        });

    private static bool LoadGameData(ServerConfiguration config) =>
        Step("Can't read Data JSON files (portals, maps, npcs, teleporters, talkers)", () =>
        {
            Kernel.Portals = new PortalTable(PortalTable.Load(DataFiles.PathOf("portals.json")));
            Kernel.MapTypes = new MapTypes(MapTypes.Load(DataFiles.PathOf("maps.json")));
            var npcs = NpcTable.Load(DataFiles.PathOf("npcs.json"), DataFiles.PathOf("goals.json"));
            Kernel.Characters = new NpcCharacters(NpcCharacters.Load(DataFiles.PathOf("characters.json")));
            var twice = npcs.Select(n => n.NpcID).Where(id => Kernel.Characters.Find(id) != null).ToList();
            if (twice.Count > 0)
                throw new InvalidDataException($"NPCs in both npcs.json and characters.json: {string.Join(", ", twice)}");
            npcs.AddRange(Kernel.Characters.All.Select(Kernel.Characters.ToNpc));
            Kernel.Npcs = new NpcTable(npcs.Where(n => Kernel.Maps.Exists(n.MapID)).ToList());
            var teleporters = Teleporters.Load(DataFiles.PathOf("teleporters.json"));
            foreach (var (npcID, dest) in teleporters.SelectMany(t => t.Destinations.Select(d => (t.NpcID, d))).Where(x => !Kernel.Maps.Exists(x.d.MapID)))
                Log.Warning("Teleporter {NpcId} leads to missing map {MapId}", npcID, dest.MapID);
            Kernel.Teleporters = new Teleporters(teleporters);
            Kernel.Talkers = new Talkers(Talkers.Load(DataFiles.PathOf("talkers.json")));
        }) &&
        Step("Can't read Data/monsters.json, spawns, drops or bosses files", () =>
        {
            Kernel.MonsterTypes = new MonsterTypeTable(MonsterTypeTable.Load(DataFiles.PathOf("monsters.json")));
            var spawnsFile = Path.GetFullPath(config.Monsters.SpawnsFile, DataFiles.PathOf(""));
            var generators = Generator.Load(spawnsFile, Kernel.MonsterTypes);
            Kernel.Monsters = new WorldMaps<Monster>(Kernel.Maps);
            var (placed, skipped) = Monsters.Spawn(generators, Random.Shared);
            LogEvents.For(typeof(Program), LogEvents.MonstersLoaded).Information(
                "Loaded {MonsterTypeCount} monster types, placed {MonsterCount} monsters ({SkippedCount} skipped)",
                Kernel.MonsterTypes.Count, placed, skipped);

            var dropsFile = Path.GetFullPath(config.Monsters.DropsFile, DataFiles.PathOf(""));
            Kernel.Drops = new Combat.DropTable(Combat.DropTable.Load(dropsFile, Kernel.MonsterTypes, Kernel.ItemTypes));

            var bossesFile = Path.GetFullPath(config.Monsters.BossesFile, DataFiles.PathOf(""));
            Kernel.Bosses = new BossSchedule();
            Kernel.Bosses.Register(BossSpawn.Load(bossesFile, Kernel.MonsterTypes), DateTime.UtcNow);
        }) &&
        Step("Can't read Data/quests or characters.json", () =>
        {
            var npcIDs = Kernel.Npcs.All.Select(n => n.NpcID).ToHashSet();
            Kernel.Quests = new Quests.QuestTable(Quests.QuestTable.Load(DataFiles.PathOf("quests"), new Quests.QuestWorld(
                npcIDs.Contains, id => Kernel.MonsterTypes.TryGet(id, out _), Kernel.Maps.Exists, id => Kernel.ItemTypes.TryGet(id, out _))));
            Kernel.Characters.Check(id => Kernel.Quests.Find(id) != null);
            LogEvents.For(typeof(Program), LogEvents.QuestsLoaded).Information(
                "Loaded {QuestCount} quests and {CharacterCount} characters", Kernel.Quests.Count, Kernel.Characters.Count);
        });

    private static async Task<bool> LoadDatabaseStateAsync(ServerConfiguration config, Action requestShutdown)
    {
        try
        {
            await Guilds.LoadAsync();
            GuildWar.StartDay = config.GuildWar.StartDay;
            GuildWar.StartHour = config.GuildWar.StartHour;
            GuildWar.StartMinute = config.GuildWar.StartMinute;
            GuildWar.EndDay = config.GuildWar.EndDay;
            GuildWar.EndHour = config.GuildWar.EndHour;
            GuildWar.EndMinute = config.GuildWar.EndMinute;
            GuildWar.PoleMaxLife = Math.Max(1u, config.GuildWar.PoleLife);
            GuildWar.GateMaxLife = Math.Max(1u, config.GuildWar.GateLife);
            GuildWar.PrizeConquerPoints = config.GuildWar.PrizeConquerPoints;
            await GuildWar.LoadAsync();

            await Clans.LoadAsync();
            ClanWar.StartHour = config.ClanWar.StartHour;
            ClanWar.StartMinute = config.ClanWar.StartMinute;
            ClanWar.EndHour = config.ClanWar.EndHour;
            ClanWar.EndMinute = config.ClanWar.EndMinute;
            ClanWar.SignUpCloseHour = config.ClanWar.SignUpCloseHour;
            ClanWar.SignUpCloseMinute = config.ClanWar.SignUpCloseMinute;
            ClanWar.EntryTime = TimeSpan.FromMinutes(Math.Max(0, config.ClanWar.EntryMinutes));
            ClanWar.Fee = config.ClanWar.Fee;
            await ClanWar.LoadAsync();

            await Tournaments.ElitePk.LoadAsync();
            await Tournaments.TeamPk.LoadAllAsync();
            await Tournaments.GuildPk.LoadAsync();
            await GuildRewards.LoadAsync();
            await Arena.Qualifier.LoadAsync();
            await Nobility.Peerage.LoadAsync();
            await Flowers.FlowerRanking.LoadAsync();
            await MessageBoard.LoadAsync();
            await Mentors.LoadAsync();
            await Broadcasts.LoadAsync();
            await Admin.ServerControl.LoadAsync();
            Admin.ServerControl.RequestShutdown = _ => requestShutdown();
            return true;
        }
        catch (Exception e)
        {
            Log.Error(e, "Can't load persistent world state from the database");
            Log.CloseAndFlush();
            return false;
        }
    }

    private static async Task StartBackgroundLoopsAsync(ServerConfiguration config)
    {
        var oneSec = TimeSpan.FromSeconds(1);

        Ground.Lifetime = TimeSpan.FromSeconds(Math.Max(1, config.Ground.ExpireSeconds));
        Combat.Death.ReviveDelay = TimeSpan.FromSeconds(Math.Max(0, config.Death.ReviveSeconds));
        Training.GodExp.OnlineInterval = TimeSpan.FromSeconds(Math.Max(1, config.Training.OnlineSeconds));
        Combat.Attacks.PlayerInterval = TimeSpan.FromMilliseconds(Math.Max(0, config.Combat.PlayerAttackMilliseconds));
        MonsterAI.WanderChance = Math.Clamp(config.Monsters.WanderChance, 0, 100);
        MonsterAI.Configure(config.Monsters);
        MonsterAI.AttackInterval = TimeSpan.FromMilliseconds(Math.Max(0, config.Combat.MonsterAttackMilliseconds));

        int lost = await ItemsRepository.DeleteGroundAsync((byte)ItemPosition.Ground);
        if (lost > 0)
            Log.Information("Deleted {Count} items left on the ground by the last run", lost);

        Pking.FlashTime = TimeSpan.FromSeconds(Math.Max(1, config.Pk.FlashSeconds));
        Pking.DecayInterval = TimeSpan.FromSeconds(Math.Max(1, config.Pk.DecaySeconds));
        Magic.Recovery.XpInterval = TimeSpan.FromMilliseconds(Math.Max(100, config.Magic.XpMilliseconds));
        Magic.Recovery.XpFullTime = TimeSpan.FromSeconds(Math.Max(1, config.Magic.XpFullSeconds));
        Magic.Casting.MinimumDelay = TimeSpan.FromMilliseconds(Math.Max(0, config.Magic.MinimumCastMilliseconds));

        Arena.Qualifier.InviteTime = TimeSpan.FromSeconds(Math.Max(1, config.Arena.InviteSeconds));
        Arena.Qualifier.CountdownTime = TimeSpan.FromSeconds(Math.Max(0, config.Arena.CountdownSeconds));
        Arena.Qualifier.MatchTime = TimeSpan.FromSeconds(Math.Max(1, config.Arena.MatchSeconds));
        Arena.Qualifier.EndTime = TimeSpan.FromSeconds(Math.Max(0, config.Arena.EndSeconds));

        Tournaments.ElitePk.KnockoutTime = TimeSpan.FromSeconds(Math.Max(1, config.ElitePk.KnockoutSeconds));
        Tournaments.ElitePk.FinalTime = TimeSpan.FromSeconds(Math.Max(1, config.ElitePk.FinalSeconds));
        Tournaments.ElitePk.CountdownTime = TimeSpan.FromSeconds(Math.Max(0, config.ElitePk.CountdownSeconds));
        Tournaments.ElitePk.RoundBreak = TimeSpan.FromSeconds(Math.Max(0, config.ElitePk.RoundBreakSeconds));
        Tournaments.ElitePk.LeaveDelay = TimeSpan.FromSeconds(Math.Max(0, config.ElitePk.LeaveSeconds));
        Tournaments.ElitePk.Subscribe();

        CaptureTheFlag.FlagTime = TimeSpan.FromSeconds(Math.Max(1, config.CaptureTheFlag.FlagSeconds));
        CaptureTheFlag.FlagCount = Math.Max(1, config.CaptureTheFlag.Flags);
        CaptureTheFlag.DoubleInterval = TimeSpan.FromSeconds(Math.Max(1, config.CaptureTheFlag.DoubleSeconds));
        CaptureTheFlag.Subscribe();

        Tournaments.TeamPk.KnockoutTime = TimeSpan.FromSeconds(Math.Max(1, config.TeamPk.KnockoutSeconds));
        Tournaments.TeamPk.FinalTime = TimeSpan.FromSeconds(Math.Max(1, config.TeamPk.FinalSeconds));
        Tournaments.TeamPk.CountdownTime = TimeSpan.FromSeconds(Math.Max(0, config.TeamPk.CountdownSeconds));
        Tournaments.TeamPk.RoundBreak = TimeSpan.FromSeconds(Math.Max(0, config.TeamPk.RoundBreakSeconds));
        Tournaments.TeamPk.LeaveDelay = TimeSpan.FromSeconds(Math.Max(0, config.TeamPk.LeaveSeconds));
        Tournaments.TeamPk.SubscribeAll();

        Tournaments.GuildPk.FlagLife = Math.Max(1u, config.GuildPk.FlagLife);
        Tournaments.GuildPk.MinGuildDays = Math.Max(0, config.GuildPk.MinGuildDays);
        Tournaments.GuildPk.ContestPrizes = config.GuildPk.ContestPrizeConquerPoints ?? Tournaments.GuildPk.ContestPrizes;
        Tournaments.GuildPk.TournamentPrizes = config.GuildPk.TournamentPrizeConquerPoints ?? Tournaments.GuildPk.TournamentPrizes;
        Tournaments.GuildPk.Subscribe();

        Broadcasts.Interval = TimeSpan.FromSeconds(Math.Max(1, config.Broadcast.IntervalSeconds));

        _ = Ground.RunExpiryAsync(oneSec, CancellationToken.None);
        _ = MonsterAI.RunAsync(TimeSpan.FromMilliseconds(100), CancellationToken.None);
        _ = Pking.RunAsync(oneSec, CancellationToken.None);
        _ = Magic.Recovery.RunAsync(oneSec, CancellationToken.None);
        _ = Arena.Qualifier.RunAsync(oneSec, CancellationToken.None);
        _ = GuildWar.RunAsync(oneSec, CancellationToken.None);
        _ = ClanWar.RunAsync(oneSec, CancellationToken.None);
        _ = CaptureTheFlag.RunAsync(oneSec, CancellationToken.None);
        _ = Tournaments.ElitePk.RunAsync(oneSec, CancellationToken.None);
        _ = Tournaments.TeamPk.RunAsync(oneSec, CancellationToken.None);
        _ = Tournaments.GuildPk.RunAsync(oneSec, CancellationToken.None);
        _ = Events.EventScheduler.RunAsync(oneSec, CancellationToken.None);
        _ = Broadcasts.RunAsync(oneSec, CancellationToken.None);
        _ = SaveLoop.RunAsync(TimeSpan.FromSeconds(Math.Max(1, config.Saving.IntervalSeconds)), CancellationToken.None);
        _ = ActivityTracker.RunAsync(TimeSpan.FromSeconds(60), CancellationToken.None);
    }

    private static bool Step(string error, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e)
        {
            Log.Error(e, "{Error}", error);
            Log.CloseAndFlush();
            return false;
        }
    }

    private static async Task<bool> MigrateAsync(ServerConfiguration.DatabaseConfiguration db)
    {
        try
        {
            await SchemaMigrator.ApplyAsync(db.Path,
                SchemaMigrator.Load(typeof(Program).Assembly));
            return true;
        }
        catch (MigrationException e)
        {
            Log.Error("Schema migration failed: {Message}", e.Message);
            return false;
        }
    }

    private static async Task ShutdownAsync(Server server, TimeSpan timeout)
    {
        int online = Kernel.Players.Count;
        LogEvents.For(typeof(Program), LogEvents.ServerShutdown).Information(
            "Shutting down: logging out {Online} online characters", online);
        var watch = Stopwatch.StartNew();
        server.Stop();

        while ((Kernel.Clients.Count > 0 || !Kernel.Logouts.IsEmpty) && watch.Elapsed < timeout)
            await Task.Delay(100);

        if (Kernel.Clients.Count > 0 || !Kernel.Logouts.IsEmpty)
            LogEvents.For(typeof(Program), LogEvents.ServerShutdown).Error(
                "Shutdown gave up after {DurationMs} ms with {Clients} clients still connected and {Saving} logouts still saving",
                watch.ElapsedMilliseconds, Kernel.Clients.Count, Kernel.Logouts.Count);
        else
            LogEvents.For(typeof(Program), LogEvents.ServerShutdown).Information(
                "Logged out {Online} characters in {DurationMs} ms", online, watch.ElapsedMilliseconds);
        ActivityTracker.Flush();
        Log.CloseAndFlush();
    }
}

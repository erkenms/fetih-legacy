namespace Fetih.Game;

using System.Diagnostics;
using Fetih.Game.Admin;
using Fetih.Network.Sockets;
using Fetih.Shared.Models.Admin;

public partial class Remote
{
    public Task<ServerState> ServerStatus()
    {
        var started = Process.GetCurrentProcess().StartTime.ToUniversalTime();
        var monsters = World.Monsters.All;
        return Task.FromResult(new ServerState
        {
            StartedAt = started,
            UptimeSeconds = Math.Round((DateTime.UtcNow - started).TotalSeconds),
            Connections = Kernel.Clients.Count,
            Players = Kernel.Players.Count,
            MapsLoaded = Kernel.World?.Loaded.Count() ?? 0,
            Monsters = monsters.Count,
            MonstersAlive = monsters.Count(m => m.Alive),
            GroundItems = Kernel.Ground?.Loaded.Sum(m => m.Count) ?? 0,
            Booths = Kernel.Players.Values.Count(p => p.Booth != null),
            BroadcastQueue = Broadcasts.Count,
            MonsterTickMilliseconds = World.MonsterAI.LastTick.TotalMilliseconds,
            SlowestMonsterTickMilliseconds = World.MonsterAI.SlowestTick.TotalMilliseconds,
            WorkingSetBytes = Environment.WorkingSet,
        });
    }

    public Task<List<OnlinePlayer>> OnlinePlayers() => Task.FromResult(
        Kernel.Players.Values
            .Where(p => p.Character != null)
            .Select(p => new OnlinePlayer
            {
                CharacterID = p.Character.CharacterID,
                AccountID = p.Character.AccountID,
                Name = p.Character.Name,
                Level = p.Character.Level,
                Class = p.Character.CurrentClass,
                Rebirths = p.Character.Rebirths,
                MapID = p.Character.MapID,
                X = p.Character.X,
                Y = p.Character.Y,
                PkPoints = p.Character.KillPoints,
                Authority = (ushort)p.Authority,
                IPAddress = p.IPAddress,
                LoggedInAt = p.LoggedInAt,
            })
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList());

    public async Task<AdminResult> Kick(KickArgs args)
    {
        if (Kernel.Players.TryGet(args.CharacterID, out var player) && player.Character != null)
        {
            if (!string.IsNullOrWhiteSpace(args.Reason))
                await Talk.NoticeAsync(player, "You have been kicked: " + args.Reason.Trim());
            player.Disconnect(DisconnectReasons.Kicked);
            return AdminResult.Done(true);
        }
        return AdminResult.Fail(AdminErrors.Offline);
    }

    public async Task<AdminResult> Broadcast(BroadcastArgs args)
    {
        var channel = args.Channel switch
        {
            BroadcastChannel.System => MsgTalk.TalkChannel.System,
            BroadcastChannel.TopLeft => MsgTalk.TalkChannel.TopLeft,
            _ => MsgTalk.TalkChannel.Center,
        };
        if (string.IsNullOrWhiteSpace(args.Text))
            return AdminResult.Fail(AdminErrors.Invalid);
        await GmActions.BroadcastAsync(channel, args.Text.Trim());
        return AdminResult.Done(true);
    }

    public Task<GuildWarState> GuildWarStatus()
    {
        var (pole, left, right, leftOpen, rightOpen) = Social.GuildWar.Structures();
        return Task.FromResult(new GuildWarState
        {
            Active = Social.GuildWar.Active,
            HolderGuildID = Social.GuildWar.HolderGuildID,
            WinnerGuildID = Social.GuildWar.WinnerGuildID,
            RewardClaimed = Social.GuildWar.RewardClaimed,
            WonAt = Social.GuildWar.WonAt is DateTime w ? DateTime.SpecifyKind(w, DateTimeKind.Utc) : null,
            Schedule = Social.GuildWar.ScheduleText,
            PoleLife = pole,
            PoleMaxLife = Social.GuildWar.PoleMaxLife,
            LeftGateLife = left,
            RightGateLife = right,
            GateMaxLife = Social.GuildWar.GateMaxLife,
            LeftGateOpen = leftOpen,
            RightGateOpen = rightOpen,
            Scores = Social.GuildWar.TopScores(10).Select(s => new GuildWarScore { GuildID = s.GuildID, Name = s.Name, Score = s.Score }).ToList(),
        });
    }

    public async Task<AdminResult> StartGuildWar(AdminArgs args) =>
        await Social.GuildWar.StartAsync(DateTime.UtcNow, manual: true) ? AdminResult.Done(false) : AdminResult.Fail(AdminErrors.Invalid);

    public async Task<AdminResult> EndGuildWar(AdminArgs args) =>
        await Social.GuildWar.EndAsync(DateTime.UtcNow, manual: true) ? AdminResult.Done(false) : AdminResult.Fail(AdminErrors.Invalid);

    public async Task<AdminResult> DisbandGuild(GuildArgs args) =>
        await Social.Guilds.DisbandAsync(args.GuildID, $"admin account {args.ActorAccountID}") ? AdminResult.Done(false) : AdminResult.Fail(AdminErrors.NotFound);

    public async Task<AdminResult> DeleteBoardPost(BoardPostArgs args)
    {
        var ch = (MsgTalk.TalkChannel)args.Channel;
        return !MessageBoard.IsBoardChannel(ch) ? AdminResult.Fail(AdminErrors.Invalid)
            : await MessageBoard.RemoveAsync(ch, args.CharacterID) ? AdminResult.Done(false) : AdminResult.Fail(AdminErrors.NotFound);
    }

    private static string ResultText(AdminResult result) =>
        result.Ok ? (result.Online ? "online" : "offline") : result.Error;
}

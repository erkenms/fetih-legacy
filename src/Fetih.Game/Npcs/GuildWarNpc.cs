namespace Fetih.Game.Npcs;

using System.Globalization;

// Guild War NPCs: the Twin City GuildController (380), the arena gates (6701, 6702),
// the four Guild Conductors (101611..101617), the BeastGuard (101633) and the Flame Stone
// chain (4454..4462) on map 1038.
public static class GuildWarNpc
{
    public const uint ControllerID = 380;
    public const uint BeastGuardID = 101633;
    public const uint FlagEnvoyID = 700000;

    // Where a gate's Enter sends the ruling guild's members
    public static readonly (ushort X, ushort Y) LeftGateInside = (162, 199), RightGateInside = (209, 177);

    private const byte ControllerFace = 123;
    private const byte GateFace = 7;
    private const byte ConductorFace = 130;
    private const byte FlameStoneFace = 67;

    private const byte EnterOption = 1, ClaimPrizeOption = 2, StatusOption = 3, CaptureTheFlagOption = 4;
    private const byte GateEnterOption = 1, GateToggleOption = 2;
    private const byte ConductorTeleportOption = 1;
    private const uint ConductorFare = 1000;

    // Guild Conductors on map 1038: free for members of the ruling guild, 1,000 silver for others
    public static readonly Dictionary<uint, (string City, uint MapID, ushort X, ushort Y)> Conductors =
        new Dictionary<uint, (string, uint, ushort, ushort)>
        {
            [101611] = ("Anka Kalesi", 1011, 193, 266),
            [101613] = ("Maymun Şehri", 1020, 571, 585),
            [101615] = ("Çöl Şehri", 1000, 492, 669),
            [101617] = ("Kuş Adası", 1015, 744, 630),
        };

    // Flame Stones on map 1038: each exchanges the previous stone for the next
    public static readonly Dictionary<uint, (uint NeedItem, uint GiveItem)> FlameStones =
        new Dictionary<uint, (uint, uint)>
        {
            [4454] = (729961, 729962),
            [4455] = (729962, 729963),
            [4456] = (729963, 729964),
            [4457] = (729964, 729965),
            [4458] = (729965, 729966),
            [4459] = (729966, 729967),
            [4460] = (729967, 729968),
            [4462] = (729969, 729970),
        };

    public static async Task ControllerAsync(NpcTalk talk)
    {
        var client = talk.Client;
        switch (talk.Option)
        {
            case 0:
                var menu = talk
                    .Text("Senin için ne yapabilirim? Lonca Savaşı her hafta yapılır (" + GuildWar.ScheduleText + ").")
                    .Choice("Lonca alanına gir.", EnterOption)
                    .Choice("Lonca Savaşı ödülünü al.", ClaimPrizeOption)
                    .Choice("Lonca Savaşı durumuna bak.", StatusOption);
                if (CaptureTheFlag.Running)
                    menu = menu.Choice("Bayrak Kapma arenasına gir.", CaptureTheFlagOption);
                await menu
                    .Choice("Sadece geçiyordum.", MsgTaskDialog.NoOption)
                    .Face(ControllerFace)
                    .ShowAsync();
                return;

            case CaptureTheFlagOption:
                var refusedEntry = await CaptureTheFlag.EnterAsync(client);
                if (refusedEntry != null)
                    await SayAsync(talk, ControllerFace, refusedEntry switch
                    {
                        "not_running" => "Bayrak Kapma Cumartesi 21:00 ile 22:00 arasında yapılır.",
                        "no_guild" => "Bayrak Kapma arenasına yalnızca lonca üyeleri girebilir.",
                        "busy" => "Başka bir yarışmaya yazılmışsın.",
                        _ => "Şu an arenaya giremezsin.",
                    });
                return;

            case EnterOption:
                await Movement.TeleportAsync(client, GuildWar.MapID, 350, 339);
                return;

            case ClaimPrizeOption:
                var prizeText = GuildWar.PrizeConquerPoints.ToString("N0", CultureInfo.InvariantCulture);
                var refused = await GuildWar.ClaimPrizeAsync(client);
                await SayAsync(talk, ControllerFace, refused switch
                {
                    null => $"Tebrikler! {prizeText} FP'lik Lonca Savaşı ödülünü aldın.",
                    "war_active" => "Lonca Savaşı hâlâ sürüyor. Ödülü almak için bittikten sonra gel.",
                    "already_claimed" => "Lonca Savaşı ödülü zaten alındı.",
                    "cps_overflow" => "Daha fazla FP taşıyamazsın.",
                    _ => "Ödülü yalnızca son Lonca Savaşı'nı kazanan loncanın lideri alabilir.",
                });
                return;

            case StatusOption:
                var holder = GuildWar.HolderGuildName;
                var winner = GuildWar.WinnerGuildName;
                string summary = GuildWar.Active
                    ? holder != null
                        ? $"Lonca Savaşı sürüyor! Lonca Direği şu an {holder} loncasında."
                        : "Lonca Savaşı sürüyor! Lonca Direği henüz kimsede değil."
                    : winner != null
                        ? $"Lonca Savaşı şu an yapılmıyor ({GuildWar.ScheduleText}). Son Lonca Savaşı'nı {winner} kazandı."
                        : $"Lonca Savaşı şu an yapılmıyor ({GuildWar.ScheduleText}). Lonca Arenası henüz kimsede değil.";
                await SayAsync(talk, ControllerFace, summary);
                return;
        }
    }

    public static Task LeftGateAsync(NpcTalk talk) => GateAsync(talk, GuildWar.LeftGateID, LeftGateInside.X, LeftGateInside.Y);

    public static Task RightGateAsync(NpcTalk talk) => GateAsync(talk, GuildWar.RightGateID, RightGateInside.X, RightGateInside.Y);

    private static async Task GateAsync(NpcTalk talk, uint gateID, ushort insideX, ushort insideY)
    {
        var client = talk.Client;
        uint ruling = GuildWar.RulingGuildID;
        bool isMember = ruling != 0 && Guilds.Of(client.ID)?.Guild.ID == ruling;
        if (!isMember)
        {
            await SayAsync(talk, GateFace, "Bu kapıdan yalnızca direği tutan loncanın üyeleri geçebilir ya da kapıyı kullanabilir.");
            return;
        }

        bool open = GuildWar.IsGateOpen(gateID);
        switch (talk.Option)
        {
            case 0:
                await talk
                    .Text("Loncan şu an Muzaffer. İstersen seni içeri alabilirim!")
                    .Choice("Beni içeri al.", GateEnterOption)
                    .Choice(open ? "Kapıyı kapat." : "Kapıyı aç.", GateToggleOption)
                    .Choice("Hayır, sağ ol.", MsgTaskDialog.NoOption)
                    .Face(GateFace)
                    .ShowAsync();
                return;

            case GateEnterOption:
                await Movement.TeleportAsync(client, GuildWar.MapID, insideX, insideY);
                return;

            case GateToggleOption:
                bool nowOpen = await GuildWar.ToggleGateAsync(gateID, client.Character.Name);
                await SayAsync(talk, GateFace, nowOpen ? "Kapı artık açık." : "Kapı artık kapalı.");
                return;
        }
    }

    public static async Task ConductorAsync(NpcTalk talk)
    {
        if (!Conductors.TryGetValue(talk.Npc.NpcID, out var dest))
            return;
        var client = talk.Client;
        uint ruling = GuildWar.RulingGuildID;
        bool free = ruling != 0 && Guilds.Of(client.ID)?.Guild.ID == ruling;

        if (talk.Option != ConductorTeleportOption)
        {
            await talk
                .Text($"{dest.City} yoluna mı çıkıyorsun? Üyelerimize bedava, diğerlerine 1.000 gümüş.")
                .Choice("Lütfen beni oraya ışınla.", ConductorTeleportOption)
                .Choice("Sadece geçiyordum.", MsgTaskDialog.NoOption)
                .Face(ConductorFace)
                .ShowAsync();
            return;
        }

        if (!free && client.Character.Silver < ConductorFare)
        {
            await SayAsync(talk, ConductorFace, "Kusura bakma, yeterli gümüşün yok.");
            return;
        }
        if (!await Movement.TeleportAsync(client, dest.MapID, dest.X, dest.Y))
            return;
        if (!free)
            await Progress.ChangeSilverAsync(client, -ConductorFare, "guild_conductor");
    }

    // In the Capture the Flag safe zone: sends players back where they entered from
    public static async Task FlagEnvoyAsync(NpcTalk talk)
    {
        if (talk.Option == 1)
        {
            await CaptureTheFlag.ExitAsync(talk.Client);
            return;
        }
        await talk
            .Text("Burası Bayrak Kapma arenası. Bir bayrak üssünü ele geçir, sonra loncan için bayrakları oraya taşı!")
            .Choice("Beni İkiz Şehir'e geri götür.", 1)
            .Choice("Kalacağım.", MsgTaskDialog.NoOption)
            .Face(ControllerFace)
            .ShowAsync();
    }

    public static async Task BeastGuardAsync(NpcTalk talk)
    {
        var client = talk.Client;
        if (talk.Option == 1)
        {
            await Movement.TeleportAsync(client, 1002, 430, 380);
            return;
        }
        var holder = GuildWar.HolderGuildName ?? GuildWar.WinnerGuildName;
        var line = holder != null
            ? $"Lonca Arenası'nı ben korurum. Bu topraklar şu an {holder} loncasının."
            : "Lonca Arenası'nı ben korurum. Bu topraklar henüz hiçbir loncanın değil.";
        await talk
            .Text(line)
            .Choice("Beni İkiz Şehir'e geri gönder.", 1)
            .Choice("Kalacağım.", MsgTaskDialog.NoOption)
            .Face(GateFace)
            .ShowAsync();
    }

    public static async Task FlameStoneAsync(NpcTalk talk)
    {
        if (!FlameStones.TryGetValue(talk.Npc.NpcID, out var pair))
            return;
        var client = talk.Client;
        if (!client.Inventory.Items.Any(i => i.TypeID == pair.NeedItem))
        {
            await SayAsync(talk, FlameStoneFace, "Gereken Alev Taşı sende yok.");
            return;
        }
        if (!Kernel.ItemTypes.TryGet(pair.GiveItem, out var next))
        {
            await SayAsync(talk, FlameStoneFace, "Alev Taşı sessiz.");
            return;
        }
        if (!await ItemActions.TakeAsync(client, pair.NeedItem, 1, "flame_stone"))
            return;
        if (await ItemActions.GiveAsync(client, next, "flame_stone") == null)
        {
            if (Kernel.ItemTypes.TryGet(pair.NeedItem, out var back))
                await ItemActions.GiveAsync(client, back, "flame_stone_refund");
            await SayAsync(talk, FlameStoneFace, "Envanterin dolu.");
            return;
        }
        await SayAsync(talk, FlameStoneFace, "Alev Taşı parlıyor ve sana bir sonraki taşı veriyor.");
    }

    private static Task SayAsync(NpcTalk talk, byte face, string text) => talk
        .Text(text)
        .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
        .Face(face)
        .ShowAsync();
}

namespace Fetih.Game.Chat;

using Fetih.Game.Database.Models;
using Fetih.Game.Database.Repositories;
using Fetih.Game.Magic;

public static partial class Commands
{
    private const string LoadUsage = "/load <trojan|warrior|archer|ninja|monk|pirate|water|fire>";

    private sealed record Loadout(
        byte Class,
        uint RightWeapon,
        uint LeftWeapon,
        uint[] ExtraWeapons,
        ushort[] ExtraSkills,
        bool Mount = false,
        int ExtraArrows = 0);

    private static readonly Dictionary<string, Loadout> Loadouts = new Dictionary<string, Loadout>(StringComparer.OrdinalIgnoreCase)
    {
        ["trojan"] = new Loadout(15, 410, 420,
            new uint[] { 480, 450, 490, 460, 481, 430, 440 },
            new ushort[] { 3050, 10315 }),
        ["warrior"] = new Loadout(25, 410, 900,
            new uint[] { 420, 510, 560, 561, 580, 530, 540, 511 },
            new ushort[] { 10470, 11160, 11170, 11180, 11190 },
            Mount: true),
        ["archer"] = new Loadout(45, 500, 1050,
            Array.Empty<uint>(),
            new ushort[] { 10313 },
            ExtraArrows: 3),
        ["ninja"] = new Loadout(55, 601, 601,
            new uint[] { 511 },
            Array.Empty<ushort>()),
        ["monk"] = new Loadout(65, 610, 610,
            Array.Empty<uint>(),
            Array.Empty<ushort>()),
        ["pirate"] = new Loadout(75, 611, 612,
            Array.Empty<uint>(),
            Array.Empty<ushort>()),
        ["water"] = new Loadout(135, 421, 0,
            Array.Empty<uint>(),
            new ushort[] { 3080, 3090, 30000, 1270 }),
        ["fire"] = new Loadout(145, 421, 0,
            Array.Empty<uint>(),
            new ushort[] { 3080, 3090, 30000, 1270 }),
    };

    private static async Task<bool> UnloadAsync(Client client, string[] args, string rest)
    {
        await UnloadCharacterAsync(client);
        await Talk.NoticeAsync(client, "Cleared all items and skills.");
        return true;
    }

    private static async Task UnloadCharacterAsync(Client client)
    {
        Combat.Attacks.Stop(client);
        await Casting.DropAuraAsync(client);
        await Riding.DismountAsync(client, "unload");
        client.CounterKill = false;

        if (client.Equipment != null)
        {
            var worn = client.Equipment.Items.ToList();
            foreach (var item in worn)
            {
                var pos = (ItemPosition)item.Position;
                client.Equipment.Clear(pos);
                await ItemsRepository.DeleteAsync(item.ItemID);
                await client.SendAsync(MsgItem.Unequipped(item.ItemID, pos));
                await client.SendAsync(MsgItem.Removed(item.ItemID));
            }
            if (worn.Count > 0)
            {
                await Equipping.ShowLookAsync(client);
                await Equipping.FollowMaximumsAsync(client);
            }
        }

        if (client.Inventory != null)
        {
            foreach (var item in client.Inventory.Items.ToList())
            {
                client.Inventory.Remove(item);
                await ItemsRepository.DeleteAsync(item.ItemID);
                await client.SendAsync(MsgItem.Removed(item.ItemID));
            }
        }

        foreach (var (type, _) in client.Skills.AllSpells().ToList())
            await Casting.ForgetAsync(client, type, "unload");
    }

    private static async Task<bool> LoadAsync(Client client, string[] args, string rest)
    {
        if (args.Length != 1 || !Loadouts.TryGetValue(args[0], out var loadout))
            return await UsageAsync(client, LoadUsage);

        await UnloadCharacterAsync(client);
        await Progress.SetClassAsync(client, loadout.Class);

        var character = client.Character;
        var allWeapons = new HashSet<uint>();
        if (loadout.RightWeapon != 0) allWeapons.Add(loadout.RightWeapon);
        if (loadout.LeftWeapon != 0 && loadout.LeftWeapon != 900 && loadout.LeftWeapon != 1050)
            allWeapons.Add(loadout.LeftWeapon);
        foreach (var w in loadout.ExtraWeapons)
            allWeapons.Add(w);

        foreach (var w in allWeapons)
        {
            client.Skills.TryGetProficiency((ushort)w, out var current);
            await Magic.Proficiency.SetAsync(client, (ushort)w,
                new SkillLevel((ushort)Kernel.Proficiencies.MaxLevel, 0), current?.Level ?? 0, "load");
        }

        // Equip armor & accessories
        foreach (var slot in new[] {
            ItemPosition.Headwear, ItemPosition.Necklace, ItemPosition.Armor,
            ItemPosition.Ring, ItemPosition.Boots })
        {
            if (BestForSlot(character, client.Skills, slot) is { } gear)
                await GiveAndEquipAsync(client, gear, slot);
        }

        // Equip primary right & left hand
        if (loadout.RightWeapon != 0 && BestWeapon(character, client.Skills, loadout.RightWeapon) is { } right)
            await GiveAndEquipAsync(client, right, ItemPosition.RightHand);
        if (loadout.LeftWeapon == 1050 && BestArrow(character, client.Skills) is { } arrow)
            await GiveAndEquipAsync(client, arrow, ItemPosition.LeftHand);
        else if (loadout.LeftWeapon != 0 && BestWeapon(character, client.Skills, loadout.LeftWeapon) is { } left)
            await GiveAndEquipAsync(client, left, ItemPosition.LeftHand);

        if (loadout.Mount)
        {
            if (Kernel.ItemTypes.TryGet(SteedType, out var steed))
                await GiveAndEquipAsync(client, steed, ItemPosition.Steed, plus: 6);
            if (BestForSlot(character, client.Skills, ItemPosition.Crop) is { } crop)
                await GiveAndEquipAsync(client, crop, ItemPosition.Crop);
        }

        // Put extra class weapons & arrows in inventory
        foreach (var subtype in loadout.ExtraWeapons)
            if (BestWeapon(character, client.Skills, subtype) is { } extra)
                await ItemActions.GiveAsync(client, extra, "load");
        if (loadout.ExtraArrows > 0 && BestArrow(character, client.Skills) is { } extraArrow)
            for (int i = 0; i < loadout.ExtraArrows; i++)
                await ItemActions.GiveAsync(client, extraArrow, "load");
        if (loadout.LeftWeapon == 1050)
            foreach (uint special in new uint[] { 1050023, 1050033, 1050043, 1050052 })
                if (Kernel.ItemTypes.TryGet(special, out var specialArrow))
                    await ItemActions.GiveAsync(client, specialArrow, "load");

        // Teach class skills, extra/rebirth skills, and weapon skills for this class's weapons
        var spells = Learning.AllForClass(loadout.Class)
            .Concat(loadout.ExtraSkills)
            .Concat(Learning.WeaponSkillsFor(Kernel.Magics, allWeapons))
            .Concat(loadout.Mount ? new ushort[] { 7001 } : Array.Empty<ushort>())
            .Distinct()
            .ToList();
        int learned = 0;
        foreach (var spell in spells)
        {
            if (!Kernel.Magics.Exists(spell))
                continue;
            if (await Casting.LearnAsync(client, spell, Kernel.Magics.MaxLevel(spell), "load"))
                learned++;
        }

        await RestoreAsync(client, Array.Empty<string>(), string.Empty);
        await Recovery.AddXpAsync(client, Energy.MaxXp, DateTime.UtcNow);
        await Talk.NoticeAsync(client, $"Loaded {args[0].ToLowerInvariant()} (class {loadout.Class}, {learned} skills).");
        return true;
    }

    private static async Task GiveAndEquipAsync(Client client, ItemType type, ItemPosition slot, byte plus = 0)
    {
        var item = await ItemActions.GiveAsync(client, type, "load", plus);
        if (item != null)
            await Equipping.EquipAsync(client, item.ItemID, slot);
    }

    private static ItemType BestForSlot(DbCharacter character, Skills skills, ItemPosition slot) =>
        Kernel.ItemTypes.All
            .Where(t => ItemSlots.Fits(t.ID, slot) && Requirements.Unmet(character, t, skills) == null)
            .OrderByDescending(t => t.ID % 10 == 9)
            .ThenByDescending(t => t.RequiredLevel)
            .ThenByDescending(t => t.ID)
            .FirstOrDefault();

    private static ItemType BestWeapon(DbCharacter character, Skills skills, uint subtype) =>
        Kernel.ItemTypes.All
            .Where(t => t.ID / 1000 == subtype && Requirements.Unmet(character, t, skills) == null)
            .OrderByDescending(t => t.ID % 10 == 9)
            .ThenByDescending(t => t.RequiredLevel)
            .ThenByDescending(t => t.ID)
            .FirstOrDefault();

    private static ItemType BestArrow(DbCharacter character, Skills skills) =>
        Kernel.ItemTypes.All
            .Where(t => ItemSlots.IsArrow(t.ID) && Requirements.Unmet(character, t, skills) == null)
            .OrderByDescending(t => t.RequiredLevel)
            .ThenByDescending(t => t.ID)
            .FirstOrDefault();
}

namespace Fetih.Web.Pages.Shared.Game;

using Fetih.Web.Features.Catalogs;
using Fetih.Web.Features.Characters;
using Fetih.Web.Pages.Admin.Players;

// A character drawn in the client's own windows: the status and attribute windows, then the
// inventory and a page per warehouse. CanManage turns clicks on values and slots into the admin
// player page's dialogs; the player's own page only shows.
public sealed record GameSheet(CharacterDetailResponse Character, bool CanManage, WarehouseView[] Depots,
    CharacterItemEntry[] OtherWorn)
{
    // Every warehouseman's warehouse, with or without items, then any other the items name
    public static GameSheet For(CharacterDetailResponse ch, bool canManage, CatalogStore catalogs)
    {
        var stored = ch.Warehouses.ToDictionary(w => w.PackageId, w => w.Items);
        var depots = catalogs.Warehouses
            .Select(w => new WarehouseView(w.NpcId, w.MapName ?? $"#{w.NpcId}",
                stored.GetValueOrDefault(w.NpcId) ?? [], ch.StoredSilver, canManage))
            .ToList();
        foreach (var w in ch.Warehouses.Where(w => depots.All(d => d.NpcId != w.PackageId)))
            depots.Add(new WarehouseView(w.PackageId, $"#{w.PackageId}", w.Items, ch.StoredSilver, canManage));
        var shown = PlayerText.EquipmentSlots.Select(s => s.Position).ToHashSet();
        return new GameSheet(ch, canManage, [.. depots], ch.Equipment.Where(i => !shown.Contains(i.Position)).ToArray());
    }
}

// A row of the status window's skill or proficiency page; Page is the button below it. Magic
// icons fill only the top left 50×50 of their 64×64 picture. Need is the experience for the
// next level, 0 at the top.
public record SkillRow(ushort Type, string Name, string? Icon, bool Magic, ushort Level, ushort MaxLevel,
    uint Experience, uint Need, char Page);

// Pages are the three buttons under the rows; Dialog edits a row, null when the user can't
public record SkillPage(SkillRow[] Rows, char[] Pages, string? Dialog);

// Item slots of a window; Warehouse is the NPC an empty slot gives into, 0 the inventory
public record SlotGrid(CharacterItemEntry[] Items, int Slots, uint Warehouse, bool CanManage);

public record WarehouseView(uint NpcId, string Name, CharacterItemEntry[] Items, uint StoredSilver, bool CanManage);

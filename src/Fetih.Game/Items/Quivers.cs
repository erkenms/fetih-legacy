namespace Fetih.Game.Items;

// Arrows: a quiver's amount is the arrows left in it. Runs on the player's own queue.
public static class Quivers
{
    // Takes arrows from the quiver in the left hand; an empty quiver is replaced from the
    // inventory when possible so slot 5 never goes empty (which deselects Scatter on the client)
    public static async Task UseAsync(Client client, Database.Models.DbItem quiver, ushort count)
    {
        quiver.Amount = (ushort)(quiver.Amount > count ? quiver.Amount - count : 0);
        if (quiver.Amount > 0)
        {
            await ItemsRepository.SetAmountAsync(quiver.ItemID, quiver.Amount);
            await client.SendAsync(new MsgItemInfo(quiver, MsgItemInfo.ItemAction.Update));
            return;
        }

        var next = NextQuiver(client, quiver.TypeID);
        if (next != null && client.Inventory.Remove(next))
        {
            next.Position = (byte)ItemPosition.LeftHand;
            client.Equipment.Set(ItemPosition.LeftHand, next);
            await ItemsRepository.DeleteAsync(quiver.ItemID);
            await ItemsRepository.SetPositionsAsync(new[] { (next.ItemID, next.Position) });
            await client.SendAsync(MsgItem.Equipped(next.ItemID, ItemPosition.LeftHand));
            await client.SendAsync(MsgItem.DisplayGears(client.ID, client.Equipment));
            await Movement.SendToViewAsync(client, new MsgPlayer(client));
            return;
        }

        client.Equipment.Clear(ItemPosition.LeftHand);
        await ItemsRepository.DeleteAsync(quiver.ItemID);
        await client.SendAsync(MsgItem.Unequipped(quiver.ItemID, ItemPosition.LeftHand));
        await client.SendAsync(MsgItem.Removed(quiver.ItemID));
        await client.SendAsync(MsgItem.DisplayGears(client.ID, client.Equipment));
        await Movement.SendToViewAsync(client, new MsgPlayer(client));
    }

    // Prefers another pack of the same arrow type, then any usable arrow pack, smallest stack first
    public static Database.Models.DbItem NextQuiver(Client client, uint preferredTypeID) =>
        NextQuiver(client.Inventory, client.Character, client.Skills, preferredTypeID);

    public static Database.Models.DbItem NextQuiver(Inventory inventory, Database.Models.DbCharacter character,
        Magic.Skills skills, uint preferredTypeID)
    {
        if (inventory == null || character == null)
            return null;
        return inventory.Items
            .Where(i => ItemSlots.IsArrow(i.TypeID) && i.Amount > 0 &&
                Kernel.ItemTypes.TryGet(i.TypeID, out var type) &&
                Requirements.Unmet(character, type, skills) == null)
            .OrderBy(i => i.TypeID == preferredTypeID ? 0 : 1)
            .ThenBy(i => i.Amount)
            .FirstOrDefault();
    }
}

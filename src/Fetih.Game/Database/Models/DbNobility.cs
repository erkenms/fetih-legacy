namespace Fetih.Game.Database.Models;

[Table("nobility")]
public class DbNobility
{
    public uint CharacterID { get; set; }
    public ulong Donation { get; set; }
}

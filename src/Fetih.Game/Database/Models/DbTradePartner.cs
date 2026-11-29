namespace Fetih.Game.Database.Models;

// One row each way: a partnership is two rows
[Table("trade_partner")]
public class DbTradePartner
{
    public uint CharacterID { get; set; }
    public uint PartnerID { get; set; }
    public DateTime Since { get; set; }
}

namespace Fetih.Game.Database.Models;

[Table("elite_pk_reward")]
public class DbElitePkReward
{
    public uint CharacterID { get; set; }
    public byte Group { get; set; }
    public byte Rank { get; set; }
    public string Name { get; set; }
    public bool Claimed { get; set; }
}

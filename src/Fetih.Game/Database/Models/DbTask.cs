namespace Fetih.Game.Database.Models;

[Table("task")]
public class DbTask
{
    public const int Counters = 7;

    public uint CharacterID { get; set; }
    public uint TaskID { get; set; }
    public byte Status { get; set; }
    public int Counter1 { get; set; }
    public int Counter2 { get; set; }
    public int Counter3 { get; set; }
    public int Counter4 { get; set; }
    public int Counter5 { get; set; }
    public int Counter6 { get; set; }
    public int Counter7 { get; set; }
    public DateTime AcceptedAt { get; set; }
    public DateTime? EndsAt { get; set; }

    // Counter index 1..7
    public int Counter(int index) => index switch
    {
        1 => this.Counter1, 2 => this.Counter2, 3 => this.Counter3, 4 => this.Counter4,
        5 => this.Counter5, 6 => this.Counter6, 7 => this.Counter7,
        _ => throw new ArgumentOutOfRangeException(nameof(index)),
    };

    public void SetCounter(int index, int value)
    {
        switch (index)
        {
            case 1: this.Counter1 = value; break;
            case 2: this.Counter2 = value; break;
            case 3: this.Counter3 = value; break;
            case 4: this.Counter4 = value; break;
            case 5: this.Counter5 = value; break;
            case 6: this.Counter6 = value; break;
            case 7: this.Counter7 = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(index));
        }
    }

    public int[] AllCounters() => Enumerable.Range(1, Counters).Select(this.Counter).ToArray();
}

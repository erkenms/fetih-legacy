namespace Fetih.Web.Pages.Studio.Characters;

using Fetih.Game.DataEditing;
using Fetih.Game.Npcs;
using Fetih.Web.Audit;
using Fetih.Web.Auth;
using Fetih.Web.Features.DataEdit;
using Fetih.Web.Features.Looks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

// characters.json: one card per character. Greetings are one line each; small talk is one
// line each as "question | answer | after | until", the last two optional quest IDs.
[Requires(Permission.Studio)]
[RequestFormLimits(ValueCountLimit = 20000)]
public class IndexModel(WebConfiguration config, DataEditService dataEdit, LookStore looks, AuditLog audit) : PageModel
{
    public bool StudioReadOnly => config.Web.StudioReadOnly;

    [BindProperty]
    public string Hash { get; set; } = "";

    [BindProperty]
    public List<RowInput> Rows { get; set; } = [];

    public DataProblemDto[] Problems { get; private set; } = [];
    public List<string> InputErrors { get; } = [];
    public string? ConflictError { get; private set; }

    public void OnGet()
    {
        var data = dataEdit.ReadCharacters();
        this.Hash = data.Hash;
        this.Rows = data.Entries.Select(RowInput.From).ToList();
        this.Problems = data.Problems;
    }

    [Requires(Permission.Studio, StudioWrite = true)]
    public async Task<IActionResult> OnPostSaveAsync(CancellationToken ct)
    {
        var kept = this.Rows.Where(r => !r.Delete).ToList();
        var entries = new List<NpcCharacter>();
        for (int i = 0; i < kept.Count; i++)
        {
            var (talk, error) = ParseTalk(kept[i].Talk);
            if (error != null)
                this.InputErrors.Add($"{kept[i].Name} ({kept[i].Id}): {error}");
            entries.Add(kept[i].ToCharacter(talk));
        }
        if (this.InputErrors.Count > 0)
        {
            this.Rows = kept;
            return this.Page();
        }

        try
        {
            var result = await dataEdit.SaveCharactersAsync(this.Hash, entries, audit, ct);
            if (!result.Saved)
            {
                this.Rows = kept;
                this.Hash = result.Hash;
                this.Problems = result.Problems;
                return this.Page();
            }

            this.Flash(result.Added + result.Updated + result.Removed == 0
                ? "Değişiklik yok."
                : $"characters.json kaydedildi (+{result.Added} ~{result.Updated} -{result.Removed}). İstemciyi yeniden derle.");
            return this.RedirectToPage();
        }
        catch (DataFileConflictException)
        {
            this.Rows = kept;
            this.ConflictError = "Dosya başka biri tarafından değiştirildi. Sayfayı yenileyip tekrar dene.";
            return this.Page();
        }
    }

    // The rendered picture of the client look, facing the preview direction when there is one
    public string? LookImage(ushort look)
    {
        var all = looks.Looks;
        var sprite = all.Npc.FirstOrDefault(n => n.Lookface == look * 10u + (uint)all.PreviewDirection)
            ?? all.Npc.FirstOrDefault(n => n.Lookface / 10 == look);
        return sprite?.Image;
    }

    public string? LookName(ushort look) =>
        looks.Looks.Npc.FirstOrDefault(n => n.Lookface / 10 == look)?.Name;

    public IEnumerable<DataProblemDto> ProblemsOf(uint id) =>
        this.Problems.Where(p => p.Message.Contains($"Character {id}:") || p.Message.Contains($"Character {id} ")
            || p.Message.Contains($"NPC ID {id} "));

    public static string TalkText(IEnumerable<SmallTalk> talk) => string.Join("\n", talk.Select(t =>
        t.After == 0 && t.Until == 0 ? $"{t.Ask} | {t.Answer}" : $"{t.Ask} | {t.Answer} | {Id(t.After)} | {Id(t.Until)}"));

    private static string Id(uint id) => id == 0 ? "" : id.ToString();

    private static (List<SmallTalk> Talk, string? Error) ParseTalk(string? text)
    {
        var talk = new List<SmallTalk>();
        foreach (var raw in Lines(text))
        {
            var parts = raw.Split('|').Select(p => p.Trim()).ToArray();
            if (parts.Length is < 2 or > 4)
                return (talk, $"\"{raw}\" isn't \"soru | cevap | sonra | kadar\"");
            uint after = 0, until = 0;
            if (parts.Length > 2 && parts[2].Length > 0 && !uint.TryParse(parts[2], out after) ||
                parts.Length > 3 && parts[3].Length > 0 && !uint.TryParse(parts[3], out until))
                return (talk, $"\"{raw}\": sonra and kadar are quest IDs");
            talk.Add(new SmallTalk { Ask = parts[0], Answer = parts[1], After = after, Until = until });
        }
        return (talk, null);
    }

    public static List<string> Lines(string? text) =>
        (text ?? "").Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    public sealed class RowInput
    {
        public uint Id { get; set; }
        public string? Name { get; set; }
        public ushort Look { get; set; }
        public uint Map { get; set; }
        public ushort X { get; set; }
        public ushort Y { get; set; }
        public byte Facing { get; set; }
        public byte Role { get; set; } = 2;
        public byte Face { get; set; }
        public string? First { get; set; }
        public string? Offer { get; set; }
        public string? Open { get; set; }
        public string? Idle { get; set; }
        public string? Talk { get; set; }
        public bool Delete { get; set; }

        public static RowInput From(NpcCharacter c) => new()
        {
            Id = c.NpcID,
            Name = c.Name,
            Look = c.Look,
            Map = c.MapID,
            X = c.X,
            Y = c.Y,
            Facing = c.Facing,
            Role = c.Role,
            Face = c.Face,
            First = string.Join("\n", c.Greetings?.First ?? []),
            Offer = string.Join("\n", c.Greetings?.Offer ?? []),
            Open = string.Join("\n", c.Greetings?.Open ?? []),
            Idle = string.Join("\n", c.Greetings?.Idle ?? []),
            Talk = TalkText(c.Talk ?? []),
        };

        public NpcCharacter ToCharacter(List<SmallTalk> talk) => new()
        {
            NpcID = this.Id,
            Name = this.Name?.Trim() ?? "",
            Look = this.Look,
            MapID = this.Map,
            X = this.X,
            Y = this.Y,
            Facing = this.Facing,
            Role = this.Role,
            Face = this.Face,
            Greetings = new Greetings
            {
                First = Lines(this.First),
                Offer = Lines(this.Offer),
                Open = Lines(this.Open),
                Idle = Lines(this.Idle),
            },
            Talk = talk,
        };
    }
}

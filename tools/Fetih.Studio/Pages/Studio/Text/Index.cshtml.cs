namespace Fetih.Web.Pages.Studio.Text;

using Fetih.Web.Auth;
using Fetih.Web.Features.ClientText;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

[Requires(Permission.Studio)]
[RequestFormLimits(ValueCountLimit = 20000)]
public class IndexModel(WebConfiguration config, ClientTextStore store) : PageModel
{
    private const int PageSize = 100;

    public bool StudioReadOnly => config.Web.StudioReadOnly;

    [BindProperty(SupportsGet = true, Name = "dosya")]
    public string? File { get; set; }

    // "" all, "Claude", "EN", "fo" (no note)
    [BindProperty(SupportsGet = true, Name = "goster")]
    public string Show { get; set; } = "";

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Query { get; set; }

    [BindProperty(SupportsGet = true, Name = "sayfa")]
    public int PageNo { get; set; } = 1;

    [BindProperty]
    public string Hash { get; set; } = "";

    [BindProperty]
    public List<RowInput> Rows { get; set; } = [];

    public IReadOnlyList<(string Name, int Claude, int English)> FileList { get; private set; } = [];
    public IReadOnlyDictionary<(string Section, string Key), string> Originals { get; private set; } = new Dictionary<(string, string), string>();
    public int Total { get; private set; }
    public int Pages => Math.Max(1, (this.Total + PageSize - 1) / PageSize);
    public string? Error { get; private set; }

    public void OnGet() => this.Load();

    [Requires(Permission.Studio, StudioWrite = true)]
    public async Task<IActionResult> OnPostSaveAsync(CancellationToken ct)
    {
        if (this.File == null)
            return this.RedirectToPage();
        var edits = this.Rows
            .Where(r => r.Reviewed || (r.Value ?? "") != (r.Was ?? ""))
            .Select(r => new ClientTextStore.Edit(r.Section ?? "", r.Key, r.Value ?? "", r.Reviewed))
            .ToList();
        var error = edits.Count == 0 ? null : await store.SaveAsync(this.File, this.Hash, edits, ct);
        if (error != null)
        {
            this.Error = error;
            var typed = this.Rows;
            this.Load();
            this.Rows = typed;
            return this.Page();
        }
        this.Flash(edits.Count == 0 ? "Değişiklik yok." : $"client/text/{this.File} kaydedildi ({edits.Count} satır).");
        return this.RedirectToPage(new { dosya = this.File, goster = this.Show, q = this.Query, sayfa = this.PageNo });
    }

    private void Load()
    {
        this.FileList = store.Files().Select(name =>
        {
            var f = store.Read(name);
            return (name, f.Count(ClientTextStore.Claude), f.Count(ClientTextStore.English));
        }).ToList();
        if (this.File == null || !this.FileList.Any(f => f.Name == this.File))
            this.File = this.FileList.OrderByDescending(f => f.Claude).Select(f => f.Name).FirstOrDefault();
        if (this.File == null)
            return;

        var file = store.Read(this.File);
        this.Originals = store.Originals(this.File);
        IEnumerable<ClientTextStore.Line> lines = file.Lines;
        lines = this.Show switch
        {
            ClientTextStore.Claude or ClientTextStore.English => lines.Where(l => l.Note == this.Show),
            "fo" => lines.Where(l => l.Note == null),
            _ => lines,
        };
        if (!string.IsNullOrWhiteSpace(this.Query))
        {
            var q = this.Query.Trim();
            lines = lines.Where(l => l.Key.Contains(q, StringComparison.OrdinalIgnoreCase)
                || l.Section.Contains(q, StringComparison.OrdinalIgnoreCase)
                || l.Value.Contains(q, StringComparison.OrdinalIgnoreCase)
                || (this.Originals.TryGetValue((l.Section, l.Key), out var en) && en.Contains(q, StringComparison.OrdinalIgnoreCase)));
        }
        var matched = lines.ToList();
        this.Total = matched.Count;
        this.PageNo = Math.Clamp(this.PageNo, 1, this.Pages);
        this.Hash = file.Hash;
        this.Rows = matched.Skip((this.PageNo - 1) * PageSize).Take(PageSize).Select(l => new RowInput
        {
            Section = l.Section,
            Key = l.Key,
            Value = l.Value,
            Was = l.Value,
            Note = l.Note,
        }).ToList();
        ModelState.Clear();
    }

    public sealed class RowInput
    {
        public string? Section { get; set; }
        public string Key { get; set; } = "";
        public string? Value { get; set; }
        public string? Was { get; set; }
        public string? Note { get; set; }
        public bool Reviewed { get; set; }
    }
}

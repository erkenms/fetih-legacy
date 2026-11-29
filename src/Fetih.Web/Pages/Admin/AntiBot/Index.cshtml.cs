namespace Fetih.Web.Pages.Admin.AntiBot;

using System.Text;
using Fetih.Web.Auth;
using Fetih.Web.Features.Analytics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

[Requires(Permission.Moderate)]
public class IndexModel(AdminAnalyticsService analytics) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Days { get; set; } = 7;

    public BotCandidate[] Candidates { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct) =>
        this.Candidates = await analytics.GetAntiBotScoresAsync(Math.Clamp(this.Days, 1, 30), ct);

    public async Task<IActionResult> OnGetExportAsync(uint characterId, int days = 7, CancellationToken ct = default)
    {
        string json = await analytics.ExportCharacterForLlmAsync(characterId, Math.Clamp(days, 1, 30), ct);
        return this.File(Encoding.UTF8.GetBytes(json), "application/json", $"antibot-{characterId}.json");
    }
}

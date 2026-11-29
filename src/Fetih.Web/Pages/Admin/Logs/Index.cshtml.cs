namespace Fetih.Web.Pages.Admin.Logs;

using Fetih.Web.Auth;
using Fetih.Web.Features.Analytics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

[Requires(Permission.AdminArea)]
public class IndexModel(AdminAnalyticsService analytics) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Server { get; set; }
    [BindProperty(SupportsGet = true)] public string? Level { get; set; }
    [BindProperty(SupportsGet = true)] public string? Event { get; set; }
    [BindProperty(SupportsGet = true)] public uint? AccountId { get; set; }
    [BindProperty(SupportsGet = true)] public uint? CharacterId { get; set; }
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }

    public LogEntry[] Entries { get; private set; } = [];
    public string DbPath => analytics.LogDbPath;

    public void OnGet() =>
        this.Entries = analytics.QueryLogs(this.Server, this.Level, this.Event, this.AccountId, this.CharacterId, this.Q);
}

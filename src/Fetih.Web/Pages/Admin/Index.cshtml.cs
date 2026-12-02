namespace Fetih.Web.Pages.Admin;

using Fetih.Web.Auth;
using Fetih.Web.Features.Analytics;
using Microsoft.AspNetCore.Mvc.RazorPages;

[Requires(Permission.AdminArea)]
public class IndexModel(AdminAnalyticsService analytics) : PageModel
{
    public AdminStats Stats { get; private set; } =
        new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, [], []);

    public async Task OnGetAsync(CancellationToken ct) => this.Stats = await analytics.GetStatsAsync(ct);
}

namespace Fetih.Web.Pages.Admin;

using Fetih.Web.Auth;
using Fetih.Web.Features.Analytics;
using Fetih.Web.Features.Server;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

[Requires(Permission.AdminArea)]
public class IndexModel(ServerControlService server, AdminAnalyticsService analytics) : PageModel
{
    public ServerControlResponse Status { get; private set; } =
        new(false, false, "", "", false, null, null, "", 0, 0, null);

    public AdminStats Stats { get; private set; } =
        new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, [], []);

    public async Task OnGetAsync(CancellationToken ct)
    {
        this.Status = await server.StatusAsync();
        this.Stats = await analytics.GetStatsAsync(ct);
    }

    public async Task<IActionResult> OnGetStatusAsync() =>
        this.Partial("/Pages/Admin/Server/_Status.cshtml", await server.StatusAsync());
}

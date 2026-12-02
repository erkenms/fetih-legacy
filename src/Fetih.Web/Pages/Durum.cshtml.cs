namespace Fetih.Web.Pages;

using Fetih.Web.Features.PublicSite;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

// The public layout's server box alone, for htmx to swap in every 30 seconds
[AllowAnonymous]
public class DurumModel(PublicSiteService site) : PageModel
{
    public PublicHomeResponse Home { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct) => this.Home = await site.GetHomeAsync(ct);
}

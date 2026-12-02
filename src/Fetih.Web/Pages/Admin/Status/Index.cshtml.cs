namespace Fetih.Web.Pages.Admin.Status;

using Fetih.Web.Auth;
using Fetih.Web.Features.Server;
using Microsoft.AspNetCore.Mvc.RazorPages;

// The right column of the admin layout alone, for htmx to swap in every few seconds
[Requires(Permission.AdminArea)]
public class IndexModel(ServerControlService server) : PageModel
{
    public ServerSideView Side { get; private set; } = null!;

    public async Task OnGetAsync() => this.Side = await server.SideAsync();
}

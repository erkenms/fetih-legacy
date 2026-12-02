namespace Fetih.Web.Pages;

using Fetih.Web.Features.PublicSite;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

[AllowAnonymous]
public class IndexModel(PublicSiteService site) : PageModel
{
    public static readonly (string Slug, string Title)[] BestTabs =
    [
        ("seviye", "Seviye"),
        ("soyluluk", "Soyluluk"),
        ("lonca", "Loncalar"),
        ("arena", "Arena"),
    ];

    public PublicHomeResponse Home { get; private set; } = null!;

    public string BestTab { get; private set; } = "seviye";

    public int BestCount => this.BestTab switch
    {
        "soyluluk" => this.Home.TopNobility.Length,
        "lonca" => this.Home.TopGuilds.Length,
        "arena" => this.Home.TopArena.Length,
        _ => this.Home.TopPlayers.Length,
    };

    public async Task OnGetAsync(string? eniyi, CancellationToken ct) => await this.LoadAsync(eniyi, ct);

    // The "En İyiler" box alone, for its tabs
    public async Task<IActionResult> OnGetBestAsync(string? eniyi, CancellationToken ct)
    {
        await this.LoadAsync(eniyi, ct);
        return this.Partial("_Best", this);
    }

    private async Task LoadAsync(string? eniyi, CancellationToken ct)
    {
        this.BestTab = BestTabs.Any(t => t.Slug == eniyi) ? eniyi! : "seviye";
        this.Home = await site.GetHomeAsync(ct);
    }
}

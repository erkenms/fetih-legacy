namespace Fetih.Web.Pages.Admin.Players;

using Fetih.Web.Auth;
using Fetih.Web.Features.Players;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

[Requires(Permission.AdminArea)]
public class IndexModel(PlayerService players) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public bool Online { get; set; }
    [BindProperty(SupportsGet = true, Name = "sayfa")] public int PageNumber { get; set; } = 1;

    public PlayerListResponse Result { get; private set; } = new([], 0, 1, 50, false);

    public async Task OnGetAsync(CancellationToken ct) =>
        this.Result = await players.ListAsync(this.Q, this.Online, this.PageNumber, 50, ct);

    [Requires(Permission.Moderate)]
    public async Task<IActionResult> OnPostBanAsync(uint accountId)
    {
        if (await players.SetBanAsync(accountId, true, this.User) is { } err) this.FlashError(err);
        else this.Flash("Hesap yasaklandı.");
        return this.RedirectToPage(new { q = this.Q, online = this.Online, sayfa = this.PageNumber });
    }

    [Requires(Permission.Moderate)]
    public async Task<IActionResult> OnPostUnbanAsync(uint accountId)
    {
        if (await players.SetBanAsync(accountId, false, this.User) is { } err) this.FlashError(err);
        else this.Flash("Yasak kaldırıldı.");
        return this.RedirectToPage(new { q = this.Q, online = this.Online, sayfa = this.PageNumber });
    }

    [Requires(Permission.Moderate)]
    public async Task<IActionResult> OnPostKickAsync(uint characterId)
    {
        if (await players.KickAsync(characterId, this.User) is { } err) this.FlashError(err);
        else this.Flash("Oyuncu oyundan çıkarıldı.");
        return this.RedirectToPage(new { q = this.Q, online = this.Online, sayfa = this.PageNumber });
    }
}

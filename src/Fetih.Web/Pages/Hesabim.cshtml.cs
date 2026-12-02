namespace Fetih.Web.Pages;

using Fetih.Web.Auth;
using Fetih.Web.Features.Catalogs;
using Fetih.Web.Features.Players;
using Fetih.Web.Features.PublicAccount;
using Fetih.Web.Pages.Shared.Game;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

[Requires]
public class HesabimModel(PublicAccountService accounts, PlayerService players, CatalogStore catalogs) : PageModel
{
    private const int LoginsPerPage = 10;

    [BindProperty(SupportsGet = true)]
    public int Giris { get; set; } = 1;

    public MyAccountResponse Profile { get; private set; } = null!;

    public PublicAccountConfigResponse Config { get; private set; } = null!;

    public string? PasswordError { get; private set; }

    // The account's character in the game's windows, only to look at
    public GameSheet? Sheet { get; private set; }

    public int LoginPages => Math.Max(1, (this.Profile.Logins.Length + LoginsPerPage - 1) / LoginsPerPage);

    public IEnumerable<LoginHistoryEntry> LoginPage =>
        this.Profile.Logins.Skip((Math.Clamp(this.Giris, 1, this.LoginPages) - 1) * LoginsPerPage).Take(LoginsPerPage);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await this.LoadAsync(ct))
            return this.NotFound();
        return this.Page();
    }

    [Requires]
    public async Task<IActionResult> OnPostPasswordAsync(
        string? mevcutSifre, string? yeniSifre, string? yeniSifreTekrar, CancellationToken ct)
    {
        this.Config = accounts.GetConfig();

        string? error = null;
        if (string.IsNullOrEmpty(mevcutSifre))
            error = "Mevcut şifre gerekli.";
        else if (string.IsNullOrEmpty(yeniSifre))
            error = "Yeni şifre gerekli.";
        else if (yeniSifre != yeniSifreTekrar)
            error = "Yeni şifreler eşleşmiyor.";
        else
        {
            string? result = await accounts.ChangePasswordAsync(this.User.AccountId(), mevcutSifre, yeniSifre);
            error = result switch
            {
                null => null,
                "wrong_password" => "Mevcut şifre hatalı.",
                "invalid_password" => $"Şifre {this.Config.MinPasswordLength}–{this.Config.MaxPasswordLength} ASCII karakter olmalıdır.",
                "too_many_attempts" => "Çok fazla deneme; bir dakika sonra tekrar dene.",
                "unauthorized" => "Oturumun geçersiz. Lütfen yeniden giriş yap.",
                _ => "Şifre güncellenemedi.",
            };
        }

        if (error != null)
        {
            this.PasswordError = error;
            if (!await this.LoadAsync(ct))
                return this.NotFound();
            return this.Page();
        }

        this.Flash("Şifren güncellendi.");
        return this.RedirectToPage();
    }

    private async Task<bool> LoadAsync(CancellationToken ct)
    {
        this.Config = accounts.GetConfig();
        var profile = await accounts.GetProfileAsync(this.User.AccountId(), ct);
        if (profile == null)
            return false;
        this.Profile = profile;
        if (profile.Characters.Length > 0 &&
            await players.GetCharacterAsync(profile.Characters[0].CharacterId, ct) is { } ch)
            this.Sheet = GameSheet.For(ch, canManage: false, catalogs);
        return true;
    }
}

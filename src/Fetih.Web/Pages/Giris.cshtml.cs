namespace Fetih.Web.Pages;

using Fetih.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

// Only the posts of the sign-in panel in _PublicLayout; there is no page.
[AllowAnonymous]
public class GirisModel(SignIn signIn) : PageModel
{
    [BindProperty]
    public string? Donus { get; set; }

    [BindProperty]
    public string? Kullanici { get; set; }

    [BindProperty]
    public string? Sifre { get; set; }

    public IActionResult OnGet() => this.Redirect("/");

    public async Task<IActionResult> OnPostAsync()
    {
        string? refusal = await signIn.TryAsync(this.HttpContext, this.Kullanici, this.Sifre);
        if (refusal != null)
        {
            this.FlashError(refusal switch
            {
                "too_many_attempts" => "Çok fazla hatalı deneme. Bir dakika sonra tekrar dene.",
                "banned" => "Bu hesap yasaklı.",
                "locked" => "Bu hesap kilitli.",
                "staff_only" => "Bu sunucuya yalnızca yetkililer girebilir.",
                _ => "Hesap adı ya da şifre yanlış.",
            });
        }

        return this.Url.IsLocalUrl(this.Donus) ? this.LocalRedirect(this.Donus) : this.Redirect("/");
    }

    public async Task<IActionResult> OnPostCikisAsync()
    {
        await Auth.SignIn.SignOutAsync(this.HttpContext);
        return this.Redirect("/");
    }
}

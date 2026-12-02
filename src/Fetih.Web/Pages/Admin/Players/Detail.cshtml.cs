namespace Fetih.Web.Pages.Admin.Players;

using Fetih.Account.Database.Models;
using Fetih.Game.States;
using Fetih.Web.Auth;
using Fetih.Web.Features.Accounts;
using Fetih.Web.Features.Characters;
using Fetih.Web.Features.Players;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

[Requires(Permission.AdminArea)]
public class DetailModel(PlayerService players) : PageModel
{
    [BindProperty(SupportsGet = true)] public uint Id { get; set; }

    public AccountDetailResponse Account { get; private set; } = null!;
    public CharacterDetailResponse? Character { get; private set; }
    public string? OpenDialog { get; private set; }
    public string? DialogError { get; private set; }

    public bool IsBanned => this.Account.StatusId == (ushort)AccountStatus.Banned;

    public bool IsMuted => this.Character?.MutedUntil is { } until && until > DateTime.UtcNow;

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await this.LoadAsync(ct))
            return this.NotFound();
        return this.Page();
    }

    // Account actions

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostBanAsync(string? reason, CancellationToken ct) =>
        this.HandleAsync(() => players.BanAsync(this.Id, reason, this.User),
            "Hesap yasaklandı.", "dlg-ban", ct);

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostUnbanAsync(string? reason, CancellationToken ct) =>
        this.HandleAsync(() => players.UnbanAsync(this.Id, reason, this.User),
            "Hesabın yasağı kaldırıldı.", "dlg-unban", ct);

    [Requires(Permission.ManageAccounts)]
    public Task<IActionResult> OnPostStatusAsync(ushort statusId, string? reason, CancellationToken ct) =>
        this.HandleAsync(() => players.SetStatusAsync(this.Id, statusId, reason, this.User, ct),
            "Hesap durumu güncellendi.", "dlg-status", ct);

    [Requires(Permission.ManageAccounts)]
    public Task<IActionResult> OnPostAuthorityAsync(ushort authorityId, CancellationToken ct) =>
        this.HandleAsync(() => players.SetAuthorityAsync(this.Id, authorityId, this.User, ct),
            "Hesap yetkisi güncellendi.", "dlg-authority", ct);

    [Requires(Permission.ManageAccounts)]
    public Task<IActionResult> OnPostResetPasswordAsync(string? newPassword, CancellationToken ct) =>
        this.HandleAsync(() => players.ResetPasswordAsync(this.Id, newPassword, ct),
            "Şifre güncellendi.", "dlg-password", ct);

    [Requires(Permission.ManageAccounts)]
    public Task<IActionResult> OnPostPacketTraceAsync(bool enabled, CancellationToken ct) =>
        this.HandleAsync(() => players.SetPacketTraceAsync(this.Id, enabled, this.User, ct),
            enabled ? "Paket izleme açıldı." : "Paket izleme kapatıldı.", null, ct);

    // Character actions

    [Requires(Permission.Moderate)]
    public Task<IActionResult> OnPostKickAsync(uint characterId, string? reason, CancellationToken ct) =>
        this.HandleAsync(() => players.KickAsync(characterId, reason, this.User),
            "Karakter oyundan atıldı.", "dlg-kick", ct);

    [Requires(Permission.Moderate)]
    public Task<IActionResult> OnPostMuteAsync(uint characterId, int minutes, CancellationToken ct) =>
        this.HandleAsync(() => players.MuteAsync(characterId, minutes, this.User),
            minutes > 0 ? $"Karakter {minutes} dakika susturuldu." : "Susturma kaldırıldı.", "dlg-mute", ct);

    [Requires(Permission.Moderate)]
    public Task<IActionResult> OnPostJailAsync(uint characterId, CancellationToken ct) =>
        this.HandleAsync(() => players.JailAsync(characterId, this.User),
            "Karakter hapse gönderildi.", null, ct);

    [Requires(Permission.Moderate)]
    public Task<IActionResult> OnPostReleaseAsync(uint characterId, CancellationToken ct) =>
        this.HandleAsync(() => players.ReleaseFromJailAsync(characterId, this.User, ct),
            "Karakter hapishaneden tahliye edildi.", null, ct);

    [Requires(Permission.Moderate)]
    public Task<IActionResult> OnPostMessageAsync(uint characterId, string? text, CancellationToken ct) =>
        this.HandleAsync(() => players.MessageAsync(characterId, text, this.User),
            "Özel mesaj gönderildi.", "dlg-message", ct);

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostGiveItemAsync(uint characterId, uint typeId, int count, byte plus, byte bless,
        byte? gem1, byte? gem2, uint warehouse, CancellationToken ct) =>
        this.HandleAsync(() => players.GiveItemAsync(characterId,
                new GiveItemRequest(typeId, Math.Clamp(count, 1, 40), plus, bless, gem1, gem2, warehouse), this.User),
            warehouse != 0 ? "Eşya depoya kondu." : "Eşya verildi.", "dlg-give-item", ct);

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostTakeItemAsync(uint characterId, uint itemId, CancellationToken ct) =>
        this.HandleAsync(() => players.TakeItemAsync(characterId, itemId, this.User),
            "Eşya alındı.", null, ct);

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostRenameAsync(uint characterId, string? name, CancellationToken ct) =>
        this.HandleAsync(() => players.RenameAsync(characterId, name, this.User),
            "İsim değişti.", "dlg-rename", ct);

    // One dialog per field of the stats page: the ones sent change, the rest stay
    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostEditAsync(uint characterId, EditCharacterRequest edit, string dialog, CancellationToken ct) =>
        this.HandleAsync(() => players.EditCharacterAsync(characterId, edit, this.User),
            "Karakter güncellendi.", dialog is "dlg-class" or "dlg-pk" or "dlg-attributes" ? dialog : null, ct);

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostMagicAsync(uint characterId, SkillRequest skill, CancellationToken ct) =>
        this.HandleAsync(() => players.SetMagicAsync(characterId, skill, this.User),
            skill.Remove ? "Yetenek silindi." : "Yetenek güncellendi.", "dlg-magic", ct);

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostProficiencyAsync(uint characterId, SkillRequest skill, CancellationToken ct) =>
        this.HandleAsync(() => players.SetProficiencyAsync(characterId, skill, this.User),
            "Silah ustalığı güncellendi.", "dlg-proficiency", ct);

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostSilverAsync(uint characterId, long amount, int sign, CancellationToken ct) =>
        this.HandleAsync(() => players.AdjustSilverAsync(characterId, Signed(amount, sign), this.User),
            sign < 0 ? "Gümüş alındı." : "Gümüş verildi.", "dlg-silver", ct);

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostStoredSilverAsync(uint characterId, long amount, int sign, CancellationToken ct) =>
        this.HandleAsync(() => players.AdjustStoredSilverAsync(characterId, Signed(amount, sign), this.User),
            sign < 0 ? "Depodan gümüş alındı." : "Depoya gümüş kondu.", "dlg-stored-silver", ct);

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostConquerPointsAsync(uint characterId, long amount, int sign, CancellationToken ct) =>
        this.HandleAsync(() => players.AdjustConquerPointsAsync(characterId, Signed(amount, sign), this.User),
            sign < 0 ? "Fetih Puanı alındı." : "Fetih Puanı verildi.", "dlg-cp", ct);

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostLevelAsync(uint characterId, byte level, CancellationToken ct) =>
        this.HandleAsync(() => players.SetLevelAsync(characterId, level, this.User),
            "Seviye güncellendi.", "dlg-level", ct);

    [Requires(Permission.ManageCharacters)]
    public Task<IActionResult> OnPostTeleportAsync(uint characterId, uint mapId, ushort x, ushort y, CancellationToken ct) =>
        this.HandleAsync(() => players.TeleportAsync(characterId, mapId, x, y, this.User),
            "Karakter ışınlandı.", "dlg-teleport", ct);

    // The dialogs' Ekle/Al buttons give the sign; the amount is typed without one
    private static long Signed(long amount, int sign) => sign < 0 ? -Math.Abs(amount) : Math.Abs(amount);

    private async Task<IActionResult> HandleAsync(
        Func<Task<string?>> action, string successMessage, string? dialogId, CancellationToken ct)
    {
        string? error = await action();
        if (error == null)
        {
            this.Flash(successMessage);
            return this.RedirectToPage(new { id = this.Id });
        }

        if (error == "not_found")
            return this.NotFound();
        if (error == "outranked")
            return this.Forbid();

        if (dialogId != null && await this.LoadAsync(ct))
        {
            this.OpenDialog = dialogId;
            this.DialogError = PlayerText.Error(error);
            return this.Page();
        }

        this.FlashError(PlayerText.Error(error));
        return this.RedirectToPage(new { id = this.Id });
    }

    private async Task<bool> LoadAsync(CancellationToken ct)
    {
        if (this.Id == 0)
            return false;

        var account = await players.GetAccountAsync(this.Id, ct);
        if (account == null)
            return false;
        this.Account = account;

        if (account.Characters.Length > 0)
            this.Character = await players.GetCharacterAsync(account.Characters[0].CharacterId, ct);
        return true;
    }
}

namespace Fetih.Web.Pages.Shared;

using Fetih.Web.Auth;

// The admin menu, one line per page.
public static class AdminMenu
{
    public sealed record Link(string Text, string Url, Permission Permission);

    public sealed record Section(string Title, Link[] Links);

    public static readonly Section[] Sections =
    [
        new("Dünya",
        [
            new("Duyurular", "/admin/broadcasts", Permission.Moderate),
            new("Sunucu", "/admin/server", Permission.ServerControl),
            new("İlan panosu", "/admin/board", Permission.Moderate),
        ]),
        new("Oyuncular",
        [
            new("Oyuncular", "/admin/players", Permission.AdminArea),
            new("Anti-Bot", "/admin/antibot", Permission.Moderate),
            new("Loglar", "/admin/logs", Permission.AdminArea),
        ]),
    ];

    public static IEnumerable<Section> For(System.Security.Claims.ClaimsPrincipal user) =>
        Sections.Select(s => s with { Links = s.Links.Where(l => user.Has(l.Permission)).ToArray() })
            .Where(s => s.Links.Length > 0);
}

namespace Fetih.Web.Auth;

using Fetih.Game.States;

// What a web user may do. Endpoints require a permission, never an authority level.
public enum Permission
{
    AdminArea,
    Moderate,
    ManageCharacters,
    ManageAccounts,
    ServerControl,
}

public static class Permissions
{
    public static Authority Minimum(Permission permission) => permission switch
    {
        Permission.AdminArea => Authority.Moderator,
        Permission.Moderate => Authority.Moderator,
        Permission.ManageCharacters => Authority.GameMaster,
        Permission.ManageAccounts => Authority.Administrator,
        Permission.ServerControl => Authority.Administrator,
        _ => Authority.Administrator,
    };

    public static IEnumerable<Permission> Granted(Authority authority) =>
        Enum.GetValues<Permission>().Where(p => authority >= Minimum(p));

    public static string Policy(Permission permission) => "permission:" + permission;
}

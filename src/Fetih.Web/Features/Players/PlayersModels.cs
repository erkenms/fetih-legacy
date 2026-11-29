namespace Fetih.Web.Features.Players;

public record PlayerListItem(
    uint AccountId,
    string Username,
    ushort AuthorityId,
    ushort StatusId,
    string? IpAddress,
    uint? CharacterId,
    string? Name,
    byte Level,
    uint MapId,
    bool Online);

public record PlayerListResponse(PlayerListItem[] Items, int Total, int Page, int PageSize, bool GameConnected);

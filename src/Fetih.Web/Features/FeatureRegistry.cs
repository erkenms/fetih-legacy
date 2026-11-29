namespace Fetih.Web.Features;

public static class FeatureRegistry
{
    public static readonly IFeature[] All =
    [
        new Health.HealthFeature(),
        new PublicAccount.PublicAccountFeature(),
        new PublicSite.PublicSiteFeature(),
        new Broadcasts.BroadcastsFeature(),
        new Players.PlayersFeature(),
        new Server.ServerFeature(),
    ];
}

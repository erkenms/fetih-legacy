namespace Fetih.Web.Features.PublicSite;

public class PublicSiteFeature : IFeature
{
    public void AddServices(IServiceCollection services, WebConfiguration config)
    {
        services.AddMemoryCache();
        services.AddHttpClient("news", c => c.Timeout = TimeSpan.FromSeconds(5));
        services.AddSingleton<GitNewsService>();
        services.AddSingleton<PublicSiteService>();
    }
}

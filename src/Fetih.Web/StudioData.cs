namespace Fetih.Web;

internal static class StudioData
{
    public static string ResolveDataDirectory(WebConfiguration config)
    {
        string? configured = WebConfiguration.PathsSection.Resolve(config.Paths.DataDirectory);
        return configured ?? Path.GetFullPath("Data", AppContext.BaseDirectory);
    }
}

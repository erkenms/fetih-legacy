namespace Fetih.Web;

public class WebConfiguration
{
    public WebSection Web { get; set; } = new();
    public GameRpcSection GameRpc { get; set; } = new();
    public PathsSection Paths { get; set; } = new();

    public class WebSection
    {
        public string Urls { get; set; } = "http://127.0.0.1:5830";
        public bool StudioReadOnly { get; set; } = false;
    }

    public class GameRpcSection
    {
        public string Hostname { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 5817;
    }

    public class PathsSection
    {
        public string? DataDirectory { get; set; }
        public string? AssetsDirectory { get; set; }
        public string? ClientDirectory { get; set; }
        public string? BaseClientDirectory { get; set; }
        public string? TileCacheDirectory { get; set; }
        public long TileCacheMaxBytes { get; set; } = 1024L * 1024 * 1024;

        public static string? Resolve(string? path) =>
            string.IsNullOrEmpty(path) ? null : Path.GetFullPath(path, AppContext.BaseDirectory);
    }
}

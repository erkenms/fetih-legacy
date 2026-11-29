namespace Fetih.Web.Auth
{
    public enum Permission { AdminArea, ViewCatalogs, ViewLive, Moderate, ManageCharacters, Studio, ManageAccounts, ServerControl }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class RequiresAttribute : Attribute
    {
        public RequiresAttribute() { }
        public RequiresAttribute(Permission permission) => this.Permission = permission;
        public Permission? Permission { get; }
        public bool StudioWrite { get; init; }
    }

    public static class StudioUserExtensions
    {
        // Local-only workstation tool: full access to every Studio action.
        public static bool Has(this System.Security.Claims.ClaimsPrincipal _, Permission __) => true;
    }
}

namespace Fetih.Web.Audit
{
    public sealed class AuditLog
    {
        public Task WriteAsync(string action, string? targetType, string? targetId,
            object? before = null, object? after = null, string? summary = null) => Task.CompletedTask;
    }
}

namespace Fetih.Web.Game
{
    public sealed class GameOfflineException(string message) : Exception(message);

    public sealed class GameRpc
    {
        public bool Connected => false;
        public Task<T> CallAsync<T>(string method, params object[] args) =>
            throw new GameOfflineException("Local Studio edits files on disk; restart Fetih.Game to pick up changes.");
    }
}

namespace Fetih.Shared.Models
{
    public class DataReloadResult
    {
        public string File { get; set; } = "";
        public bool Applied { get; set; }
        public string? Summary { get; set; }
        public List<string> Errors { get; set; } = [];
    }
}

namespace Fetih.Game
{
    public static class DataReload
    {
        public static readonly string[] Files = [];
        public static bool CanReload(string _) => false;
    }
}

namespace Fetih.Web
{
    using Fetih.Shared.Models;
    using Fetih.Web.Audit;
    using Fetih.Web.Game;

    internal static class StudioData
    {
        public static string ResolveDataDirectory(WebConfiguration config)
        {
            string? configured = WebConfiguration.PathsSection.Resolve(config.Paths.DataDirectory);
            return configured ?? Path.GetFullPath("Data", AppContext.BaseDirectory);
        }

        public static Task<DataReloadResult> ReloadFileAsync(
            string file, GameRpc _, AuditLog __) =>
            Task.FromResult(new DataReloadResult
            {
                File = file,
                Applied = false,
                Errors = ["Değişiklikler diske kaydedildi; uygulamak için Fetih.Game'i yeniden başlat."],
            });
    }
}

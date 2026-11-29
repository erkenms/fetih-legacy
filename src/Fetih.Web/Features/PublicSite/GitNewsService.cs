namespace Fetih.Web.Features.PublicSite;

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

// News is the commit log: from the checkout when there is one (local), else from GitHub
// (the server runs from the Nix store). GitHub allows 60 anonymous calls an hour.
public sealed class GitNewsService(IMemoryCache cache, WebConfiguration config, IHttpClientFactory http)
{
    private const string CacheKey = "public:news";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    private const int MaxCommits = 100;
    private const string CommitsUrl = "https://api.github.com/repos/erkenms/fetih/commits?sha=main&per_page=100";

    public async Task<NewsEntry[]> GetNewsAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(CacheKey, out NewsEntry[]? cached) && cached != null)
            return cached;

        var entries = await ReadGitLogAsync(ct);
        cache.Set(CacheKey, entries, CacheDuration);
        return entries;
    }

    private async Task<NewsEntry[]> ReadGitLogAsync(CancellationToken ct)
    {
        string? repoRoot = FindRepoRoot();
        if (repoRoot == null)
            return await ReadGitHubAsync(ct);

        var (ok, output) = await GitProcess.RunAsync(
            repoRoot,
            ["log", "-n", MaxCommits.ToString(CultureInfo.InvariantCulture), "--format=%H%x1f%h%x1f%aI%x1f%s%x1f%b%x1e"],
            timeout: TimeSpan.FromSeconds(5),
            ct: ct);
        return ok ? ParseRecords(output) : [];
    }

    private async Task<NewsEntry[]> ReadGitHubAsync(CancellationToken ct)
    {
        try
        {
            var client = http.CreateClient("news");
            using var request = new HttpRequestMessage(HttpMethod.Get, CommitsUrl);
            request.Headers.UserAgent.ParseAdd("fetih-web");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return [];
            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var entries = new List<NewsEntry>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                string sha = item.GetProperty("sha").GetString() ?? "";
                var commit = item.GetProperty("commit");
                string message = commit.GetProperty("message").GetString() ?? "";
                DateTime date = commit.GetProperty("author").GetProperty("date").GetDateTime().ToUniversalTime();
                int newline = message.IndexOf('\n');
                string subject = newline < 0 ? message : message[..newline];
                string? body = newline < 0 ? null : message[(newline + 1)..].Trim();
                entries.Add(new NewsEntry(sha, sha[..Math.Min(7, sha.Length)], date, subject,
                    string.IsNullOrEmpty(body) ? null : body));
            }
            return [.. entries];
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException
            or InvalidOperationException or KeyNotFoundException)
        {
            return [];
        }
    }

    private static NewsEntry[] ParseRecords(string output)
    {
        var entries = new List<NewsEntry>();
        foreach (var raw in output.Split('\x1e', StringSplitOptions.RemoveEmptyEntries))
        {
            var record = raw.TrimStart('\r', '\n');
            if (string.IsNullOrEmpty(record))
                continue;
            var parts = record.Split('\x1f');
            if (parts.Length < 4)
                continue;
            if (!DateTimeOffset.TryParse(parts[2], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto))
                continue;
            string? body = parts.Length > 4 ? parts[4].Trim() : null;
            if (string.IsNullOrEmpty(body))
                body = null;
            entries.Add(new NewsEntry(parts[0], parts[1], dto.UtcDateTime, parts[3], body));
        }
        return [.. entries];
    }

    private string? FindRepoRoot()
    {
        string?[] starts =
        [
            WebConfiguration.PathsSection.Resolve(config.Paths.DataDirectory),
            Directory.GetCurrentDirectory(),
            AppContext.BaseDirectory,
        ];

        foreach (var start in starts)
        {
            if (string.IsNullOrEmpty(start))
                continue;
            string? dir = File.Exists(start) ? Path.GetDirectoryName(start) : start;
            while (!string.IsNullOrEmpty(dir))
            {
                string gitPath = Path.Combine(dir, ".git");
                if (Directory.Exists(gitPath) || File.Exists(gitPath))
                    return dir;
                dir = Path.GetDirectoryName(dir);
            }
        }
        return null;
    }
}

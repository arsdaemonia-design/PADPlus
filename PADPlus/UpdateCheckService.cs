using System;
using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace PADPlus {
    public record UpdateInfo(string LatestTag, string ReleaseUrl, Version LatestVersion, Version CurrentVersion);

    public static class UpdateCheckService {
        private const string LatestReleaseApiUrl = "https://api.github.com/repos/arsdaemonia-design/PADPlus/releases/latest";
        public const string ReleasesPageUrl = "https://github.com/arsdaemonia-design/PADPlus/releases/latest";

        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient() {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("PADPlus-Updater/1.1");
            return client;
        }

        public static Version GetCurrentVersion() {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v != null ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(1, 1, 0);
        }

        public static async Task<UpdateInfo> CheckForUpdateAsync() {
            try {
                string json = await Http.GetStringAsync(LatestReleaseApiUrl);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("draft", out var draftProp) && draftProp.GetBoolean()) return null;
                if (root.TryGetProperty("prerelease", out var preProp) && preProp.GetBoolean()) return null;

                string tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
                string url = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : ReleasesPageUrl;
                if (string.IsNullOrWhiteSpace(tag)) return null;

                string cleanTag = tag.Trim().TrimStart('v', 'V');
                int dashIdx = cleanTag.IndexOf('-');
                if (dashIdx > 0) cleanTag = cleanTag.Substring(0, dashIdx);

                if (!Version.TryParse(cleanTag, out var latest)) return null;
                Version normalizedLatest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
                Version current = GetCurrentVersion();

                if (normalizedLatest > current) {
                    return new UpdateInfo(tag.Trim(), string.IsNullOrWhiteSpace(url) ? ReleasesPageUrl : url, normalizedLatest, current);
                }
            } catch {
                // Silent failure when offline or rate-limited
            }
            return null;
        }

        public static void OpenReleasePage(string url = null) {
            try {
                Process.Start(new ProcessStartInfo(string.IsNullOrWhiteSpace(url) ? ReleasesPageUrl : url) {
                    UseShellExecute = true
                });
            } catch { }
        }
    }
}

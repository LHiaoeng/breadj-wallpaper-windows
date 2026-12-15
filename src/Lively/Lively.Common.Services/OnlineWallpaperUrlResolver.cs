using System;
using System.Text.RegularExpressions;

namespace Lively.Common.Services
{
    public static class OnlineWallpaperUrlResolver
    {
        public const string CommunityDragonDomain = "https://communitydragon.breadj.com";
        public const string CommunityDragonResourcePath = "plugins/rcp-be-lol-game-data";
        public const string DefaultOssDomain = "https://oss.breadj.com";

        private static readonly string[] CommunityDragonVersions = new[] { "latest", "pbe" };
        private static readonly Regex UrlProtocolRegex = new Regex(@"^[a-z][a-z\d+\-.]*:", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static string ResolveResourceUrl(string url)
        {
            var rawUrl = url?.Trim();
            if (string.IsNullOrEmpty(rawUrl))
            {
                return null;
            }

            if (rawUrl.StartsWith("//", StringComparison.Ordinal))
            {
                return "https:" + rawUrl;
            }

            var normalized = rawUrl.Replace('\\', '/');
            if (UrlProtocolRegex.IsMatch(rawUrl) ||
                normalized.StartsWith("./", StringComparison.Ordinal) ||
                normalized.StartsWith("../", StringComparison.Ordinal))
            {
                return rawUrl;
            }

            var resourcePath = normalized.TrimStart('/');
            if (string.IsNullOrEmpty(resourcePath))
            {
                return null;
            }

            if (resourcePath.IndexOf(CommunityDragonResourcePath, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var slashIndex = resourcePath.IndexOf('/');
                var version = slashIndex >= 0 ? resourcePath.Substring(0, slashIndex) : resourcePath;
                var hasVersion = false;
                for (var i = 0; i < CommunityDragonVersions.Length; i++)
                {
                    if (string.Equals(version, CommunityDragonVersions[i], StringComparison.OrdinalIgnoreCase))
                    {
                        hasVersion = true;
                        break;
                    }
                }

                var versionedPath = hasVersion ? resourcePath : "latest/" + resourcePath;
                return JoinUrl(CommunityDragonDomain, versionedPath);
            }

            return JoinUrl(DefaultOssDomain, resourcePath);
        }

        public static Uri ResolveResourceUri(string url)
        {
            var resolved = ResolveResourceUrl(url);
            return TryCreateSafeHttpUri(resolved);
        }

        public static Uri ResolveExternalHttpUri(string url)
        {
            var rawUrl = url?.Trim();
            if (string.IsNullOrEmpty(rawUrl))
            {
                return null;
            }

            if (rawUrl.StartsWith("//", StringComparison.Ordinal))
            {
                rawUrl = "https:" + rawUrl;
            }

            return TryCreateSafeHttpUri(rawUrl);
        }

        private static string JoinUrl(string domain, string path)
        {
            return domain.TrimEnd('/') + "/" + path.TrimStart('/');
        }

        private static Uri TryCreateSafeHttpUri(string value)
        {
            return !string.IsNullOrEmpty(value) &&
                Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                string.IsNullOrEmpty(uri.UserInfo)
                ? uri
                : null;
        }
    }
}

using System;
using System.Linq;
using System.Web;

namespace Lively.Common.Helpers
{
    public enum EcosystemLinkPlacement
    {
        Toolbar,
        About,
        Help
    }

    public static class EcosystemLinks
    {
        public static string MainSiteDisplayUrl => Constants.ApplicationType.MainSiteUrl;
        public static string WebsiteDisplayUrl => Constants.ApplicationType.WebsiteUrl;
        public static string MiniProgramSearchName => Constants.ApplicationType.MiniProgramName;

        public static string GetMainSiteUrl(EcosystemLinkPlacement placement) => AppendUtmParameters(MainSiteDisplayUrl, placement);
        public static string GetWebsiteUrl(EcosystemLinkPlacement placement) => AppendUtmParameters(WebsiteDisplayUrl, placement);

        public static string AppendUtmParameters(string baseUrl, EcosystemLinkPlacement placement)
        {
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                throw new ArgumentException("Expected an absolute HTTPS URL.", nameof(baseUrl));

            var content = placement switch
            {
                EcosystemLinkPlacement.Toolbar => "toolbar",
                EcosystemLinkPlacement.About => "about",
                EcosystemLinkPlacement.Help => "help",
                _ => throw new ArgumentOutOfRangeException(nameof(placement))
            };

            var existingQuery = uri.GetComponents(UriComponents.Query, UriFormat.UriEscaped);
            var query = existingQuery.Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(parameter => !IsAttributionParameter(parameter));
            var attribution = $"utm_source={Constants.ApplicationType.UtmSource}&utm_medium={Constants.ApplicationType.UtmMedium}&utm_content={content}";
            return new UriBuilder(uri) { Query = string.Join("&", query.Append(attribution)) }.Uri.AbsoluteUri;
        }

        private static bool IsAttributionParameter(string parameter)
        {
            var key = HttpUtility.UrlDecode(parameter.Split(new[] { '=' }, 2)[0]);
            return string.Equals(key, "utm_source", StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, "utm_medium", StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, "utm_content", StringComparison.OrdinalIgnoreCase);
        }
    }
}

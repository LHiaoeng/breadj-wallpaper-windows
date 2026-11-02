using System;

namespace Lively.Common.Services
{
    public sealed class ClientApiEnvironment
    {
        public const string EnvironmentVariableName = "LIGHT_SHADOW_WALLPAPER_API_BASE_URL";
        private const string ProductionApiBaseAddress = "https://api.breadj.com/";
        private const string LocalApiBaseAddress = "http://127.0.0.1:9527/";

        public Uri BaseAddress { get; }

        private ClientApiEnvironment(Uri baseAddress)
        {
            BaseAddress = baseAddress;
        }

        public static ClientApiEnvironment Create()
        {
#if DEBUG
            var value = Environment.GetEnvironmentVariable(EnvironmentVariableName);
            if (string.IsNullOrEmpty(value))
                return new ClientApiEnvironment(new Uri(LocalApiBaseAddress, UriKind.Absolute));

            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                (!string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(uri.Host, "127.0.0.1", StringComparison.Ordinal)) ||
                !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Query) ||
                !string.IsNullOrEmpty(uri.Fragment))
            {
                throw new InvalidOperationException(
                    EnvironmentVariableName + " must be an absolute HTTP(S) API base URL using localhost or 127.0.0.1, without user info, query, or fragment.");
            }

            var baseAddress = uri.AbsoluteUri.EndsWith("/", StringComparison.Ordinal)
                ? uri.AbsoluteUri
                : uri.AbsoluteUri + "/";
            return new ClientApiEnvironment(new Uri(baseAddress, UriKind.Absolute));
#else
            return new ClientApiEnvironment(new Uri(ProductionApiBaseAddress, UriKind.Absolute));
#endif
        }
    }
}

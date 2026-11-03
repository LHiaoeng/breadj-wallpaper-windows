using Lively.Models.OnlineWallpaper;
using Newtonsoft.Json;
using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Services
{
    public sealed class WallpaperCatalogService
    {
        public const string SourceId = "light-shadow-wallpaper";
        private const int PageSize = 20;
        private readonly HttpClient httpClient;
        private readonly Uri apiBaseAddress;

        public WallpaperCatalogService(IHttpClientFactory httpClientFactory, ClientApiEnvironment apiEnvironment)
        {
            httpClient = httpClientFactory.CreateClient();
            httpClient.Timeout = TimeSpan.FromSeconds(15);
            apiBaseAddress = apiEnvironment.BaseAddress;
        }

        public async Task<WallpaperCatalogPage> GetPageAsync(int current, string title, int? type, CancellationToken cancellationToken, int? source = null)
        {
            var path = $"rest/wallpaper/page?page={current.ToString(CultureInfo.InvariantCulture)}&size={PageSize}";
            if (!string.IsNullOrWhiteSpace(title))
                path += $"&title={Uri.EscapeDataString(title)}";
            if (type.HasValue)
                path += $"&type={type.Value.ToString(CultureInfo.InvariantCulture)}";
            if (source.HasValue)
                path += $"&source={source.Value.ToString(CultureInfo.InvariantCulture)}";

            var page = await GetDataAsync<WallpaperCatalogPage>(path, cancellationToken);
            if (page.Records == null || !page.Total.HasValue || page.Total.Value < 0)
                throw new FormatException("The wallpaper page response is incomplete.");
            return page;
        }

        public Task<WallpaperCatalogRecord> GetAvailableWallpaperAsync(long id, CancellationToken cancellationToken)
        {
            return GetDataAsync<WallpaperCatalogRecord>(
                $"rest/wallpaper/{id.ToString(CultureInfo.InvariantCulture)}", cancellationToken, true);
        }

        private async Task<T> GetDataAsync<T>(string path, CancellationToken cancellationToken, bool notFoundIsNull = false)
            where T : class
        {
            var uri = new Uri(apiBaseAddress, path);
            using (var response = await httpClient.GetAsync(uri, cancellationToken))
            {
                if (notFoundIsNull && response.StatusCode == HttpStatusCode.NotFound)
                    return null;
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");

                var content = await response.Content.ReadAsStringAsync();
                var result = JsonConvert.DeserializeObject<WallpaperCatalogResponse<T>>(content);
                if (result == null || !result.Code.HasValue)
                    throw new FormatException("The wallpaper API response is incomplete.");
                if (result.Code.Value != 200)
                    throw new InvalidOperationException($"Wallpaper API error {result.Code}: {result.Message}");
                if (result.Data == null)
                    throw new FormatException("The wallpaper API response has no data.");
                return result.Data;
            }
        }

        private sealed class WallpaperCatalogResponse<T>
        {
            public int? Code { get; set; }
            public string Message { get; set; }
            public T Data { get; set; }
        }
    }
}

using Lively.Common;
using Lively.Common.Services;
using Newtonsoft.Json;
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Lively.UI.Shared.Services
{
    public sealed class ClientAnalyticsService
    {
        private const string ClientId = "breadj_windows";
        private const string PageViewEndpoint = "analytics/events";
        private readonly HttpClient httpClient;
        private readonly Uri endpoint;
        private readonly string instanceId;

        public ClientAnalyticsService(IHttpClientFactory httpClientFactory, ClientApiEnvironment apiEnvironment)
        {
            httpClient = httpClientFactory.CreateClient("ClientAnalytics");
            httpClient.Timeout = TimeSpan.FromSeconds(3);
            endpoint = new Uri(apiEnvironment.BaseAddress, PageViewEndpoint);
            instanceId = LoadOrCreateInstanceId(Constants.CommonPaths.AppDataDir);
        }

        public async Task TrackPageViewAsync(string pageId)
        {
            if (!string.Equals(pageId, "online_wallpapers", StringComparison.Ordinal))
                return;

            var payload = new PageViewEvent
            {
                EventId = Guid.NewGuid().ToString("D"),
                ClientId = ClientId,
                PageId = pageId,
                InstanceId = instanceId
            };

            try
            {
                using var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
                using var response = await httpClient.PostAsync(endpoint, content).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    Debug.WriteLine($"Analytics collection failed with HTTP {(int)response.StatusCode}.");
            }
            catch (HttpRequestException ex)
            {
                Debug.WriteLine($"Analytics collection failed: {ex.Message}");
            }
            catch (TaskCanceledException ex)
            {
                Debug.WriteLine($"Analytics collection timed out: {ex.Message}");
            }
        }

        private static string LoadOrCreateInstanceId(string dataDirectory)
        {
            var path = Path.Combine(dataDirectory, "ClientAnalytics.InstanceId");
            try
            {
                if (Guid.TryParseExact(File.ReadAllText(path).Trim(), "D", out var existing))
                    return existing.ToString("D");
            }
            catch (FileNotFoundException)
            {
            }
            catch (DirectoryNotFoundException)
            {
            }
            catch (IOException ex)
            {
                Debug.WriteLine($"Analytics instance id could not be read: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.WriteLine($"Analytics instance id could not be read: {ex.Message}");
            }

            var instanceId = Guid.NewGuid().ToString("D");
            try
            {
                Directory.CreateDirectory(dataDirectory);
                File.WriteAllText(path, instanceId, Encoding.UTF8);
            }
            catch (IOException ex)
            {
                Debug.WriteLine($"Analytics instance id could not be saved: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.WriteLine($"Analytics instance id could not be saved: {ex.Message}");
            }
            return instanceId;
        }

        private sealed class PageViewEvent
        {
            [JsonProperty("eventId")]
            public string EventId { get; set; }

            [JsonProperty("clientId")]
            public string ClientId { get; set; }

            [JsonProperty("pageId")]
            public string PageId { get; set; }

            [JsonProperty("instanceId")]
            public string InstanceId { get; set; }
        }
    }
}

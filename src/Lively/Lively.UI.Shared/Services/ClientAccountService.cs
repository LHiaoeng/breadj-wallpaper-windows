using Lively.Common.Services;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.UI.Shared.Services
{
    public sealed class ClientAccountService
    {
        private const string ClientId = "breadj_windows";
        private const string CallbackPath = "/oauth/callback";
        private readonly HttpClient httpClient;
        private readonly SemaphoreSlim operationGate = new SemaphoreSlim(1, 1);
        private string accessToken;
        private string refreshToken;

        public ClientAccountService(IHttpClientFactory httpClientFactory)
        {
            httpClient = httpClientFactory.CreateClient("ClientAccount");
            httpClient.Timeout = TimeSpan.FromSeconds(15);
        }

        public string Username { get; private set; }

        public bool PasswordChangeRequired { get; private set; }

        public bool IsSignedIn => !string.IsNullOrEmpty(accessToken);

        public async Task SignInAsync(CancellationToken cancellationToken)
        {
            await operationGate.WaitAsync(cancellationToken);
            try
            {
                var verifier = RandomUrlToken(32);
                var state = RandomUrlToken(32);
                var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
                using var callback = LoopbackCallback.Start();
                var callbackUri = callback.CallbackUri;
                var authorizeUri = BuildAuthorizeUri(callbackUri, state, challenge);
                Process.Start(new ProcessStartInfo(authorizeUri.AbsoluteUri) { UseShellExecute = true });

                var code = await callback.WaitForCodeAsync(state, cancellationToken);
                var tokens = await ExchangeCodeAsync(code, verifier, callbackUri, cancellationToken);
                accessToken = tokens.AccessToken;
                refreshToken = tokens.RefreshToken;
                try
                {
                    var account = await GetAccountAsync(cancellationToken);
                    Username = account.Username;
                    PasswordChangeRequired = account.PasswordChangeRequired;
                }
                catch
                {
                    ClearTokens();
                    throw;
                }
            }
            finally
            {
                operationGate.Release();
            }
        }

        public async Task ChangePasswordAsync(string newPassword, CancellationToken cancellationToken)
        {
            await operationGate.WaitAsync(cancellationToken);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Put, new Uri(WallpaperCatalogService.GetApiBaseAddress(), "client/v1/me/password"));
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
                request.Content = new StringContent("{\"newPassword\":" + Newtonsoft.Json.JsonConvert.ToString(newPassword) + "}", Encoding.UTF8, "application/json");
                using var response = await httpClient.SendAsync(request, cancellationToken);
                await EnsureBusinessSuccessAsync(response, cancellationToken);
                ClearTokens();
            }
            finally
            {
                operationGate.Release();
            }
        }

        public async Task<bool> SignOutAsync(CancellationToken cancellationToken)
        {
            await operationGate.WaitAsync(cancellationToken);
            try
            {
                var token = refreshToken;
                ClearTokens();
                if (string.IsNullOrEmpty(token))
                    return true;

                try
                {
                    using var form = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["client_id"] = ClientId,
                        ["token"] = token,
                        ["token_type_hint"] = "refresh_token"
                    });
                    using var response = await httpClient.PostAsync(new Uri(WallpaperCatalogService.GetApiBaseAddress(), "oauth2/revoke"), form, cancellationToken);
                    return response.IsSuccessStatusCode;
                }
                catch
                {
                    return false;
                }
            }
            finally
            {
                operationGate.Release();
            }
        }

        private Uri BuildAuthorizeUri(Uri callbackUri, string state, string challenge)
        {
            var values = new Dictionary<string, string>
            {
                ["response_type"] = "code",
                ["client_id"] = ClientId,
                ["redirect_uri"] = callbackUri.AbsoluteUri,
                ["scope"] = "profile",
                ["state"] = state,
                ["code_challenge"] = challenge,
                ["code_challenge_method"] = "S256"
            };
            var endpoint = new Uri(WallpaperCatalogService.GetApiBaseAddress(), "oauth2/authorize");
            var query = string.Join("&", values.Select(item => Uri.EscapeDataString(item.Key) + "=" + Uri.EscapeDataString(item.Value)));
            return new UriBuilder(endpoint) { Query = query }.Uri;
        }

        private async Task<TokenResponse> ExchangeCodeAsync(string code, string verifier, Uri callbackUri, CancellationToken cancellationToken)
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = ClientId,
                ["redirect_uri"] = callbackUri.AbsoluteUri,
                ["code"] = code,
                ["code_verifier"] = verifier
            });
            using var response = await httpClient.PostAsync(new Uri(WallpaperCatalogService.GetApiBaseAddress(), "oauth2/token"), form, cancellationToken);
            response.EnsureSuccessStatusCode();
            var json = JObject.Parse(await response.Content.ReadAsStringAsync());
            var access = json.Value<string>("access_token");
            var refresh = json.Value<string>("refresh_token");
            if (string.IsNullOrWhiteSpace(access) || string.IsNullOrWhiteSpace(refresh))
                throw new FormatException("The authorization response is incomplete.");
            return new TokenResponse(access, refresh);
        }

        private async Task<AccountResponse> GetAccountAsync(CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(WallpaperCatalogService.GetApiBaseAddress(), "client/v1/me/account"));
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var data = await EnsureBusinessSuccessAsync(response, cancellationToken);
            var username = data?.Value<string>("username");
            var required = data?.Value<bool?>("passwordChangeRequired");
            if (string.IsNullOrWhiteSpace(username) || !required.HasValue)
                throw new FormatException("The account response is incomplete.");
            return new AccountResponse(username, required.Value);
        }

        private async Task<JObject> EnsureBusinessSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            response.EnsureSuccessStatusCode();
            var json = JObject.Parse(await response.Content.ReadAsStringAsync());
            if (json.Value<int?>("code") != 200)
                throw new InvalidOperationException(json.Value<string>("message") ?? "The account request failed.");
            return json["data"] as JObject;
        }

        private void ClearTokens()
        {
            accessToken = null;
            refreshToken = null;
            Username = null;
            PasswordChangeRequired = false;
        }

        private static string RandomUrlToken(int size)
        {
            var bytes = RandomNumberGenerator.GetBytes(size);
            return Base64Url(bytes);
        }

        private static string Base64Url(byte[] value)
        {
            return Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private sealed class TokenResponse
        {
            public TokenResponse(string accessToken, string refreshToken)
            {
                AccessToken = accessToken;
                RefreshToken = refreshToken;
            }

            public string AccessToken { get; }

            public string RefreshToken { get; }
        }

        private sealed class AccountResponse
        {
            public AccountResponse(string username, bool passwordChangeRequired)
            {
                Username = username;
                PasswordChangeRequired = passwordChangeRequired;
            }

            public string Username { get; }

            public bool PasswordChangeRequired { get; }
        }

        private sealed class LoopbackCallback : IDisposable
        {
            private readonly HttpListener listener;

            private LoopbackCallback(HttpListener listener, Uri callbackUri)
            {
                this.listener = listener;
                CallbackUri = callbackUri;
            }

            public Uri CallbackUri { get; }

            public static LoopbackCallback Start()
            {
                for (var attempt = 0; attempt < 5; attempt++)
                {
                    int port;
                    using (var socket = new TcpListener(IPAddress.Loopback, 0))
                    {
                        socket.Start();
                        port = ((IPEndPoint)socket.LocalEndpoint).Port;
                    }

                    var listener = new HttpListener();
                    var prefix = $"http://127.0.0.1:{port}/";
                    listener.Prefixes.Add(prefix);
                    try
                    {
                        listener.Start();
                        return new LoopbackCallback(listener, new Uri($"http://127.0.0.1:{port}{CallbackPath}"));
                    }
                    catch (HttpListenerException) when (attempt < 4)
                    {
                        listener.Close();
                    }
                }
                throw new InvalidOperationException("A local authorization callback could not be started.");
            }

            public async Task<string> WaitForCodeAsync(string expectedState, CancellationToken cancellationToken)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
                try
                {
                    var context = await listener.GetContextAsync().WaitAsync(linked.Token);
                    var request = context.Request;
                    var validEndpoint = request.Url != null && request.HttpMethod == "GET" && request.Url.IsLoopback
                        && string.Equals(request.Url.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                        && request.Url.Port == CallbackUri.Port && request.Url.AbsolutePath == CallbackPath
                        && request.QueryString.Count == 2;
                    var stateValues = request.QueryString.GetValues("state");
                    var codeValues = request.QueryString.GetValues("code");
                    var validState = stateValues?.Length == 1 && FixedTimeEquals(stateValues[0], expectedState);
                    var validCode = codeValues?.Length == 1 && !string.IsNullOrWhiteSpace(codeValues[0]) && codeValues[0].Length <= 4096;
                    await RespondAsync(context.Response, validEndpoint && validState && validCode);
                    if (!validEndpoint || !validState || !validCode)
                        throw new InvalidOperationException("The authorization callback was invalid.");
                    return codeValues[0];
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
                {
                    throw new TimeoutException("The browser login timed out.");
                }
                finally
                {
                    listener.Close();
                }
            }

            private static bool FixedTimeEquals(string left, string right)
            {
                if (left == null || right == null)
                    return false;
                return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
            }

            private static async Task RespondAsync(HttpListenerResponse response, bool accepted)
            {
                var title = accepted ? "授权已完成" : "登录未完成";
                var message = accepted
                    ? "可以关闭此标签页并返回 Lively。"
                    : "请关闭此标签页并返回 Lively 重试。";
                var body = $"<!doctype html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>{title} - Lively</title></head><body><main><h1>{title}</h1><p>{message}</p></main></body></html>";
                var bytes = Encoding.UTF8.GetBytes(body);
                response.StatusCode = accepted ? 200 : 400;
                response.ContentType = "text/html; charset=utf-8";
                response.ContentLength64 = bytes.Length;
                response.Headers[HttpResponseHeader.CacheControl] = "no-store";
                await response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                response.Close();
            }

            public void Dispose()
            {
                listener.Close();
            }
        }
    }
}

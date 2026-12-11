using Lively.Common.Services;
using Lively.Common;
using Lively.Common.Helpers;
using Lively.Common.Helpers.Storage;
using Lively.Models.OnlineWallpaper;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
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
    public sealed class ClientAccountApiException : HttpRequestException
    {
        public ClientAccountApiException(HttpStatusCode statusCode, int? businessCode, string serverMessage, string message)
            : base(message, null, statusCode)
        {
            BusinessCode = businessCode;
            ServerMessage = serverMessage;
        }

        public int? BusinessCode { get; }

        public string ServerMessage { get; }
    }

    public enum ClientAccountAuthIntent
    {
        SignIn,
        Register
    }

    public enum ClientAccountSignOutResult
    {
        Completed,
        RevokeUnconfirmed,
        LocalCredentialCleanupFailed,
        LocalCleanupAndRevokeUnconfirmed
    }

    public sealed class ClientAccountService
    {
        private const string ClientId = "breadj_windows";
        private const string CallbackPath = "/oauth/callback";
        private readonly HttpClient httpClient;
        private readonly Uri apiBaseAddress;
        private readonly string credentialsPath;
        private readonly Func<ClientAccountAuthIntent, string, string, CancellationToken, Task<(string Code, Uri CallbackUri)>> authorizeInBrowser;
        private readonly SemaphoreSlim operationGate = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim refreshGate = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim restoreGate = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim favoriteWriteGate = new SemaphoreSlim(1, 1);
        private readonly object tokenSync = new object();
        private string accessToken;
        private string refreshToken;
        private string username;
        private bool passwordChangeRequired;
        private long credentialVersion;
        private bool restored;

        public ClientAccountService(IHttpClientFactory httpClientFactory, ClientApiEnvironment apiEnvironment)
            : this(httpClientFactory, apiEnvironment, Constants.CommonPaths.AppDataDir)
        {
        }

        internal ClientAccountService(IHttpClientFactory httpClientFactory, ClientApiEnvironment apiEnvironment, string dataDirectory,
            Func<ClientAccountAuthIntent, string, string, CancellationToken, Task<(string Code, Uri CallbackUri)>> authorizeInBrowser = null)
        {
            httpClient = httpClientFactory.CreateClient("ClientAccount");
            httpClient.Timeout = TimeSpan.FromSeconds(15);
            apiBaseAddress = apiEnvironment.BaseAddress;
            this.authorizeInBrowser = authorizeInBrowser ?? AuthorizeInBrowserAsync;
            var environmentHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apiBaseAddress.AbsoluteUri)));
            credentialsPath = Path.Combine(dataDirectory, "ClientAccountTokens." + environmentHash + ".dat");
            LoadCredentials();
        }

        public event EventHandler StateChanged;
        internal event Action<long, long, WallpaperCatalogRecord> FavoriteChanged;

        public string Username
        {
            get { lock (tokenSync) return username; }
        }

        public bool PasswordChangeRequired
        {
            get { lock (tokenSync) return passwordChangeRequired; }
        }

        public bool IsSignedIn
        {
            get { lock (tokenSync) return !string.IsNullOrEmpty(accessToken); }
        }

        public long SessionGeneration
        {
            get { lock (tokenSync) return credentialVersion; }
        }

        public async Task SignInAsync(CancellationToken cancellationToken, ClientAccountAuthIntent intent = ClientAccountAuthIntent.SignIn)
        {
            await operationGate.WaitAsync(cancellationToken);
            try
            {
                var previous = Snapshot();
                if (!ClearTokens())
                    throw new IOException("The saved account credentials could not be cleared.");
                if (!string.IsNullOrEmpty(previous.RefreshToken) && !await RevokeAsync(previous.RefreshToken, cancellationToken))
                    throw new InvalidOperationException("The previous device authorization could not be revoked.");
                var signInVersion = Snapshot().Version;
                var verifier = RandomUrlToken(32);
                var state = RandomUrlToken(32);
                var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
                var (code, callbackUri) = await authorizeInBrowser(intent, state, challenge, cancellationToken);
                var tokens = await ExchangeCodeAsync(code, verifier, callbackUri, cancellationToken);
                if (!SetTokens(tokens, signInVersion))
                {
                    await RevokeAsync(tokens.RefreshToken, CancellationToken.None);
                    throw new OperationCanceledException("The account changed while authorization was completing.");
                }
                try
                {
                    var account = await GetAccountAsync(cancellationToken);
                    if (!SetAccount(account, signInVersion))
                        throw new OperationCanceledException("The account changed while authorization was completing.");
                }
                catch
                {
                    ClearTokensIfVersion(signInVersion);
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
                await ConfirmActiveUseAsync(cancellationToken);
                using var response = await SendAuthorizedAsync(() => new HttpRequestMessage(HttpMethod.Put,
                    new Uri(apiBaseAddress, "client/v1/me/password"))
                {
                    Content = new StringContent("{\"newPassword\":" + JsonConvert.ToString(newPassword) + "}", Encoding.UTF8, "application/json")
                }, cancellationToken);
                await EnsureBusinessSuccessAsync(response, cancellationToken);
                ClearTokens();
            }
            finally
            {
                operationGate.Release();
            }
        }

        public async Task<ClientAccountSignOutResult> SignOutAsync(CancellationToken cancellationToken)
        {
            var snapshot = Snapshot();
            var localCleared = ClearTokens();
            await operationGate.WaitAsync(cancellationToken);
            try
            {
                var remoteRevoked = string.IsNullOrEmpty(snapshot.RefreshToken)
                    || await RevokeAsync(snapshot.RefreshToken, cancellationToken);
                if (localCleared)
                    return remoteRevoked ? ClientAccountSignOutResult.Completed : ClientAccountSignOutResult.RevokeUnconfirmed;
                return remoteRevoked ? ClientAccountSignOutResult.LocalCredentialCleanupFailed
                    : ClientAccountSignOutResult.LocalCleanupAndRevokeUnconfirmed;
            }
            finally
            {
                operationGate.Release();
            }
        }

        public async Task RestoreAsync(CancellationToken cancellationToken)
        {
            await restoreGate.WaitAsync(cancellationToken);
            try
            {
                var snapshot = Snapshot();
                bool isRestored;
                lock (tokenSync)
                    isRestored = restored;
                if (isRestored || string.IsNullOrEmpty(snapshot.AccessToken))
                {
                    lock (tokenSync)
                        restored = true;
                    return;
                }

                try
                {
                    var account = await GetAccountAsync(cancellationToken);
                    SetAccount(account, snapshot.Version);
                    lock (tokenSync)
                        restored = true;
                }
                catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
                {
                    ClearTokensIfVersion(snapshot.Version);
                    lock (tokenSync)
                        restored = true;
                }
            }
            finally
            {
                restoreGate.Release();
            }
        }

        public async Task ConfirmActiveUseAsync(CancellationToken cancellationToken,
            long? expectedSessionGeneration = null)
        {
            try
            {
                EnsureSessionGeneration(expectedSessionGeneration);
                await RestoreAsync(cancellationToken);
                var snapshot = Snapshot();
                EnsureSessionGeneration(expectedSessionGeneration, snapshot.Version);
                if (string.IsNullOrEmpty(snapshot.AccessToken))
                    return;

                using var response = await SendAuthorizedAsync(() => new HttpRequestMessage(HttpMethod.Post,
                    new Uri(apiBaseAddress, "client/v1/me/authorization/activity")), cancellationToken,
                    expectedSessionGeneration);
                if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                    return;
                await EnsureBusinessSuccessAsync(response, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException
                || ex is TaskCanceledException && !cancellationToken.IsCancellationRequested
                || ex is InvalidOperationException
                || ex is IOException
                || ex is UnauthorizedAccessException
                || ex is System.Security.Cryptography.CryptographicException
                || ex is Newtonsoft.Json.JsonException
                || ex is FormatException)
            {
            }
        }

        public async Task<WallpaperFavoritePage> GetFavoritesPageAsync(int page, CancellationToken cancellationToken,
            bool confirmActiveUse = true)
        {
            if (page < 1)
                throw new ArgumentOutOfRangeException(nameof(page));
            if (confirmActiveUse)
                await ConfirmActiveUseAsync(cancellationToken);
            using var response = await SendAuthorizedAsync(() => new HttpRequestMessage(HttpMethod.Get,
                new Uri(apiBaseAddress,
                    "client/v1/me/favorites?page=" + page.ToString(CultureInfo.InvariantCulture) + "&size=20")),
                cancellationToken);
            var data = await EnsureBusinessSuccessAsync(response, cancellationToken);
            var result = data?.ToObject<WallpaperFavoritePage>();
            if (result?.Records == null || !result.Total.HasValue || result.Total.Value < 0)
                throw new FormatException("The favorites response is incomplete.");

            // Publish any overlapping write before the caller accepts this page.
            await favoriteWriteGate.WaitAsync(cancellationToken);
            favoriteWriteGate.Release();
            return result;
        }

        public async Task<HashSet<long>> GetFavoriteStatusesAsync(IEnumerable<long> wallpaperIds,
            CancellationToken cancellationToken)
        {
            var ids = wallpaperIds?.ToList() ?? new List<long>();
            if (ids.Any(id => id <= 0))
                throw new ArgumentOutOfRangeException(nameof(wallpaperIds));
            ids = ids.Distinct().ToList();
            if (ids.Count == 0)
                return new HashSet<long>();
            if (ids.Count > 100)
                throw new ArgumentOutOfRangeException(nameof(wallpaperIds), "At most 100 wallpaper IDs can be checked at once.");

            var content = JsonConvert.SerializeObject(new { wallpaperIds = ids });
            using var response = await SendAuthorizedAsync(() => new HttpRequestMessage(HttpMethod.Post,
                new Uri(apiBaseAddress, "client/v1/me/favorites/status"))
            {
                Content = new StringContent(content, Encoding.UTF8, "application/json")
            }, cancellationToken);
            var data = await EnsureBusinessSuccessAsync(response, cancellationToken);
            var result = data?.ToObject<WallpaperFavoriteStatus>();
            if (result?.FavoriteWallpaperIds == null)
                throw new FormatException("The favorite status response is incomplete.");
            return new HashSet<long>(result.FavoriteWallpaperIds);
        }

        public Task AddFavoriteAsync(long wallpaperId, WallpaperCatalogRecord wallpaper, CancellationToken cancellationToken,
            long? expectedSessionGeneration = null)
        {
            ArgumentNullException.ThrowIfNull(wallpaper);
            return WriteFavoriteAsync(HttpMethod.Put, wallpaperId, wallpaper, cancellationToken, expectedSessionGeneration);
        }

        public Task RemoveFavoriteAsync(long wallpaperId, CancellationToken cancellationToken,
            long? expectedSessionGeneration = null) =>
            WriteFavoriteAsync(HttpMethod.Delete, wallpaperId, null, cancellationToken, expectedSessionGeneration);

        private async Task WriteFavoriteAsync(HttpMethod method, long wallpaperId, WallpaperCatalogRecord wallpaper,
            CancellationToken cancellationToken, long? expectedSessionGeneration)
        {
            if (wallpaperId <= 0)
                throw new ArgumentOutOfRangeException(nameof(wallpaperId));
            var generation = expectedSessionGeneration ?? SessionGeneration;
            await favoriteWriteGate.WaitAsync(cancellationToken);
            try
            {
                EnsureSessionGeneration(generation);
                await ConfirmActiveUseAsync(cancellationToken, generation);
                EnsureSessionGeneration(generation);
                using var response = await SendAuthorizedAsync(() => new HttpRequestMessage(method,
                    new Uri(apiBaseAddress, "client/v1/me/favorites/" + wallpaperId.ToString(CultureInfo.InvariantCulture))),
                    cancellationToken, generation);
                await EnsureBusinessSuccessAsync(response, cancellationToken);
                if (generation == SessionGeneration)
                    FavoriteChanged?.Invoke(generation, wallpaperId, wallpaper);
            }
            finally
            {
                favoriteWriteGate.Release();
            }
        }

        private async Task<(string Code, Uri CallbackUri)> AuthorizeInBrowserAsync(ClientAccountAuthIntent intent,
            string state, string challenge, CancellationToken cancellationToken)
        {
            using var callback = LoopbackCallback.Start();
            var callbackUri = callback.CallbackUri;
            var authorizeUri = BuildAuthorizeUri(callbackUri, state, challenge, intent);
            Process.Start(new ProcessStartInfo(authorizeUri.AbsoluteUri) { UseShellExecute = true });
            return (await callback.WaitForCodeAsync(state, cancellationToken), callbackUri);
        }

        private Uri BuildAuthorizeUri(Uri callbackUri, string state, string challenge, ClientAccountAuthIntent intent)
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
            if (intent == ClientAccountAuthIntent.Register)
                values["intent"] = "register";
            var endpoint = new Uri(apiBaseAddress, "oauth2/authorize");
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
            using var response = await httpClient.PostAsync(new Uri(apiBaseAddress, "oauth2/token"), form, cancellationToken);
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
            using var response = await SendAuthorizedAsync(() => new HttpRequestMessage(HttpMethod.Get,
                new Uri(apiBaseAddress, "client/v1/me/account")), cancellationToken);
            var data = await EnsureBusinessSuccessAsync(response, cancellationToken);
            var username = data?.Value<string>("username");
            var required = data?.Value<bool?>("passwordChangeRequired");
            if (string.IsNullOrWhiteSpace(username) || !required.HasValue)
                throw new FormatException("The account response is incomplete.");
            return new AccountResponse(username, required.Value);
        }

        private async Task<JObject> EnsureBusinessSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            var body = await response.Content.ReadAsStringAsync();
            JObject json = null;
            if (!string.IsNullOrWhiteSpace(body))
            {
                try
                {
                    json = JObject.Parse(body);
                }
                catch (JsonException)
                {
                }
            }

            var businessCode = json?.Value<int?>("code");
            var serverMessage = json?.Value<string>("message")?.Trim();

            if (!response.IsSuccessStatusCode)
            {
                throw new ClientAccountApiException(
                    response.StatusCode,
                    businessCode,
                    serverMessage,
                    string.IsNullOrWhiteSpace(serverMessage)
                        ? $"Response status code does not indicate success: {(int)response.StatusCode} ({response.ReasonPhrase})."
                        : serverMessage);
            }

            if (json == null || businessCode != 200)
            {
                throw new ClientAccountApiException(
                    response.StatusCode,
                    businessCode,
                    serverMessage,
                    string.IsNullOrWhiteSpace(serverMessage) ? "The account request failed." : serverMessage);
            }

            return json["data"] as JObject;
        }

        private async Task<HttpResponseMessage> SendAuthorizedAsync(Func<HttpRequestMessage> createRequest,
            CancellationToken cancellationToken, long? expectedSessionGeneration = null)
        {
            var snapshot = Snapshot();
            EnsureSessionGeneration(expectedSessionGeneration, snapshot.Version);
            if (string.IsNullOrEmpty(snapshot.AccessToken))
                throw new InvalidOperationException("No desktop account authorization is available.");

            using var request = createRequest();
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", snapshot.AccessToken);
            var response = await httpClient.SendAsync(request, cancellationToken);
            if (response.StatusCode != HttpStatusCode.Unauthorized)
                return EnsureCurrentSession(response, snapshot.Version);

            if (!await RefreshOnceAsync(snapshot, cancellationToken))
            {
                ClearTokensIfVersion(snapshot.Version);
                return response;
            }

            var refreshed = Snapshot();
            if (expectedSessionGeneration.HasValue && refreshed.Version != expectedSessionGeneration.Value)
            {
                response.Dispose();
                EnsureSessionGeneration(expectedSessionGeneration, refreshed.Version);
            }
            if (string.IsNullOrEmpty(refreshed.AccessToken))
                return response;
            response.Dispose();
            using var retry = createRequest();
            retry.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
            var retriedResponse = await httpClient.SendAsync(retry, cancellationToken);
            if (retriedResponse.StatusCode == HttpStatusCode.Unauthorized)
            {
                ClearTokensIfVersion(refreshed.Version);
                return retriedResponse;
            }
            return EnsureCurrentSession(retriedResponse, refreshed.Version);
        }

        private void EnsureSessionGeneration(long? expectedSessionGeneration, long? actualSessionGeneration = null)
        {
            if (expectedSessionGeneration.HasValue &&
                (actualSessionGeneration ?? SessionGeneration) != expectedSessionGeneration.Value)
                throw new OperationCanceledException("The account changed before the favorite request completed.");
        }

        private HttpResponseMessage EnsureCurrentSession(HttpResponseMessage response, long expectedVersion)
        {
            lock (tokenSync)
            {
                if (credentialVersion == expectedVersion)
                    return response;
            }
            response.Dispose();
            throw new OperationCanceledException("The account changed before the private response completed.");
        }

        private async Task<bool> RefreshOnceAsync(CredentialsSnapshot observed, CancellationToken cancellationToken)
        {
            await refreshGate.WaitAsync(cancellationToken);
            try
            {
                string token;
                lock (tokenSync)
                {
                    if (credentialVersion != observed.Version)
                        return false;
                    if (!string.Equals(accessToken, observed.AccessToken, StringComparison.Ordinal))
                        return true;
                    token = refreshToken;
                }
                if (string.IsNullOrWhiteSpace(token))
                {
                    ClearTokensIfVersion(observed.Version);
                    return false;
                }

                using var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["client_id"] = ClientId,
                    ["refresh_token"] = token
                });
                using var response = await httpClient.PostAsync(
                    new Uri(apiBaseAddress, "oauth2/token"), form, cancellationToken);
                if (response.StatusCode == HttpStatusCode.BadRequest || response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    ClearTokensIfVersion(observed.Version);
                    return false;
                }
                response.EnsureSuccessStatusCode();
                var json = JObject.Parse(await response.Content.ReadAsStringAsync());
                var tokens = new TokenResponse(json.Value<string>("access_token"), json.Value<string>("refresh_token"));
                if (string.IsNullOrWhiteSpace(tokens.AccessToken) || string.IsNullOrWhiteSpace(tokens.RefreshToken))
                    throw new FormatException("The refresh response is incomplete.");

                var stored = SetRefreshedTokens(tokens, observed.Version);
                if (!stored)
                    await RevokeAsync(tokens.RefreshToken, CancellationToken.None);
                return stored;
            }
            finally
            {
                refreshGate.Release();
            }
        }

        private async Task<bool> RevokeAsync(string token, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(token))
                return true;
            try
            {
                using var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = ClientId,
                    ["token"] = token,
                    ["token_type_hint"] = "refresh_token"
                });
                using var response = await httpClient.PostAsync(
                    new Uri(apiBaseAddress, "oauth2/revoke"), form, cancellationToken);
                return response.IsSuccessStatusCode;
            }
            catch (HttpRequestException)
            {
                return false;
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return false;
            }
        }

        private bool SetTokens(TokenResponse tokens, long expectedVersion)
        {
            lock (tokenSync)
            {
                if (credentialVersion != expectedVersion)
                    return false;
                var saved = new SavedCredentials
                {
                    AccessToken = tokens.AccessToken,
                    RefreshToken = tokens.RefreshToken,
                    Username = username,
                    PasswordChangeRequired = passwordChangeRequired
                };
                StoreCredentials(saved);
                accessToken = tokens.AccessToken;
                refreshToken = tokens.RefreshToken;
                restored = true;
            }
            StateChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }

        private bool SetRefreshedTokens(TokenResponse tokens, long expectedVersion)
        {
            lock (tokenSync)
            {
                if (credentialVersion != expectedVersion)
                    return false;
                StoreCredentials(new SavedCredentials
                {
                    AccessToken = tokens.AccessToken,
                    RefreshToken = tokens.RefreshToken,
                    Username = username,
                    PasswordChangeRequired = passwordChangeRequired
                });
                accessToken = tokens.AccessToken;
                refreshToken = tokens.RefreshToken;
            }
            StateChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }

        private bool SetAccount(AccountResponse account, long expectedVersion)
        {
            lock (tokenSync)
            {
                if (credentialVersion != expectedVersion)
                    return false;
                username = account.Username;
                passwordChangeRequired = account.PasswordChangeRequired;
                if (!string.IsNullOrEmpty(accessToken))
                    StoreCredentials(new SavedCredentials
                    {
                        AccessToken = accessToken,
                        RefreshToken = refreshToken,
                        Username = username,
                        PasswordChangeRequired = passwordChangeRequired
                    });
            }
            StateChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }

        private bool ClearTokens()
        {
            bool cleared;
            lock (tokenSync)
            {
                accessToken = null;
                refreshToken = null;
                username = null;
                passwordChangeRequired = false;
                credentialVersion++;
                restored = true;
                cleared = DeleteSavedCredentials();
            }
            StateChanged?.Invoke(this, EventArgs.Empty);
            return cleared;
        }

        private void ClearTokensIfVersion(long expectedVersion)
        {
            lock (tokenSync)
            {
                if (credentialVersion != expectedVersion)
                    return;
                accessToken = null;
                refreshToken = null;
                username = null;
                passwordChangeRequired = false;
                credentialVersion++;
                restored = true;
                DeleteSavedCredentials();
            }
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        private CredentialsSnapshot Snapshot()
        {
            lock (tokenSync)
                return new CredentialsSnapshot(accessToken, refreshToken, username, passwordChangeRequired, credentialVersion);
        }

        private void LoadCredentials()
        {
            var path = credentialsPath;
            if (!File.Exists(path))
                return;
            try
            {
                var saved = EncryptUtil.Load<SavedCredentials>(path);
                if (!string.IsNullOrWhiteSpace(saved?.AccessToken) && !string.IsNullOrWhiteSpace(saved.RefreshToken))
                {
                    accessToken = saved.AccessToken;
                    refreshToken = saved.RefreshToken;
                    username = saved.Username;
                    passwordChangeRequired = saved.PasswordChangeRequired;
                }
                else
                {
                    DeleteSavedCredentials();
                }
            }
            catch (Exception ex) when (ex is CryptographicException || ex is IOException || ex is JsonException
                || ex is FormatException || ex is ArgumentException)
            {
                DeleteSavedCredentials();
            }
        }

        private void StoreCredentials(SavedCredentials credentials)
        {
            var path = credentialsPath;
            var directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                JsonStorage<byte[]>.StoreData(temporaryPath, EncryptUtil.Protect(credentials));
                if (File.Exists(path))
                    File.Replace(temporaryPath, path, null);
                else
                    File.Move(temporaryPath, path);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        private bool DeleteSavedCredentials()
        {
            try
            {
                File.Delete(credentialsPath);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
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

        private sealed class CredentialsSnapshot
        {
            public CredentialsSnapshot(string accessToken, string refreshToken, string username,
                bool passwordChangeRequired, long version)
            {
                AccessToken = accessToken;
                RefreshToken = refreshToken;
                Username = username;
                PasswordChangeRequired = passwordChangeRequired;
                Version = version;
            }

            public string AccessToken { get; }

            public string RefreshToken { get; }

            public string Username { get; }

            public bool PasswordChangeRequired { get; }

            public long Version { get; }
        }

        private sealed class SavedCredentials
        {
            public string AccessToken { get; set; }

            public string RefreshToken { get; set; }

            public string Username { get; set; }

            public bool PasswordChangeRequired { get; set; }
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
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
                var responseSent = false;
                try
                {
                    for (var requestCount = 0; requestCount < 5; requestCount++)
                    {
                        var context = await listener.GetContextAsync().WaitAsync(linked.Token);
                        var request = context.Request;
                        if (request.Url != null && request.HttpMethod == "GET" && request.Url.IsLoopback
                            && string.Equals(request.Url.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                            && request.Url.Port == CallbackUri.Port
                            && string.Equals(request.Url.AbsolutePath, "/favicon.ico", StringComparison.OrdinalIgnoreCase))
                        {
                            await RespondNoContentAsync(context.Response);
                            continue;
                        }

                        var validEndpoint = request.Url != null && request.HttpMethod == "GET" && request.Url.IsLoopback
                            && string.Equals(request.Url.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                            && request.Url.Port == CallbackUri.Port && request.Url.AbsolutePath == CallbackPath
                            && request.QueryString.Count == 2;
                        var stateValues = request.QueryString.GetValues("state");
                        var codeValues = request.QueryString.GetValues("code");
                        var validState = stateValues?.Length == 1 && FixedTimeEquals(stateValues[0], expectedState);
                        var validCode = codeValues?.Length == 1 && !string.IsNullOrWhiteSpace(codeValues[0]) && codeValues[0].Length <= 4096;
                        await RespondAsync(context.Response, validEndpoint && validState && validCode);
                        responseSent = true;
                        if (!validEndpoint || !validState || !validCode)
                            throw new InvalidOperationException("The authorization callback was invalid.");
                        return codeValues[0];
                    }

                    throw new InvalidOperationException("The authorization callback was invalid.");
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
                {
                    throw new TimeoutException("The browser login timed out.");
                }
                finally
                {
                    if (responseSent)
                        await Task.Delay(250);
                    listener.Close();
                }
            }

            private static bool FixedTimeEquals(string left, string right)
            {
                if (left == null || right == null)
                    return false;
                return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
            }

            private static Task RespondNoContentAsync(HttpListenerResponse response)
            {
                response.StatusCode = 204;
                response.KeepAlive = false;
                response.ContentLength64 = 0;
                return Task.Run(() =>
                {
                    try
                    {
                        response.Close(Array.Empty<byte>(), willBlock: true);
                    }
                    catch (HttpListenerException)
                    {
                    }
                });
            }

            private static Task RespondAsync(HttpListenerResponse response, bool accepted)
            {
                var body = BuildCallbackHtml(accepted);
                var bytes = Encoding.UTF8.GetBytes(body);
                response.StatusCode = accepted ? 200 : 400;
                response.KeepAlive = false;
                response.ContentType = "text/html; charset=utf-8";
                response.ContentLength64 = bytes.Length;
                response.Headers[HttpResponseHeader.CacheControl] = "no-store";
                response.Headers["X-Content-Type-Options"] = "nosniff";
                response.Headers["Referrer-Policy"] = "no-referrer";
                response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; img-src data:;";
                return Task.Run(() => response.Close(bytes, willBlock: true));
            }

            private static string BuildCallbackHtml(bool accepted)
            {
                var title = accepted ? "登录授权成功" : "登录未完成";
                var message = accepted
                    ? "账号已完成验证并同步到桌面端，现在可以关闭此标签页并返回面包集壁纸。"
                    : "本次授权验证未能通过，请关闭此标签页并返回面包集壁纸重试。";
                var guideHtml = accepted
                    ? @"<span>按</span><kbd>Ctrl</kbd><span>+</span><kbd>W</kbd><span>或直接关闭此标签页，返回面包集壁纸</span>"
                    : @"<span>请直接关闭此标签页，返回面包集壁纸重试</span>";
                var pillText = accepted ? "本地安全回环验证 · 127.0.0.1" : "授权已中止 · 请返回客户端重试";
                var statusClass = accepted ? "is-success" : "is-error";
                var statusIcon = accepted
                    ? @"<svg class=""status-svg"" width=""28"" height=""28"" viewBox=""0 0 24 24"" fill=""none"" stroke=""currentColor"" stroke-width=""2.5"" stroke-linecap=""round"" stroke-linejoin=""round"" aria-hidden=""true""><path class=""check-path"" d=""M5 12.5l4.5 4.5L19 7.5""/></svg>"
                    : @"<svg class=""status-svg"" width=""28"" height=""28"" viewBox=""0 0 24 24"" fill=""none"" stroke=""currentColor"" stroke-width=""2.4"" stroke-linecap=""round"" stroke-linejoin=""round"" aria-hidden=""true""><circle cx=""12"" cy=""12"" r=""9""/><line x1=""12"" y1=""8"" x2=""12"" y2=""12.5""/><circle cx=""12"" cy=""16"" r=""0.8"" fill=""currentColor"" stroke=""none""/></svg>";

                const string template = @"<!doctype html>
<html lang=""zh-CN"">
<head>
  <meta charset=""utf-8"">
  <meta name=""viewport"" content=""width=device-width, initial-scale=1"">
  <title>{{TITLE}} - 面包集壁纸</title>
  <link rel=""icon"" type=""image/svg+xml"" href=""data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 256 256'%3E%3Cg transform='translate(-33.54 -33.54) scale(0.631)'%3E%3Cpath d='M256.0 61.4 C339.9 61.4 420.0 92.0 446.7 188.6 C451.8 236.9 428.9 262.4 411.1 303.1 L411.1 374.3 C411.1 416.4 377.0 450.6 334.8 450.6 L177.2 450.6 C135.0 450.6 100.9 416.4 100.9 374.3 L100.9 303.1 C83.1 262.4 60.2 236.9 65.3 188.6 C92.0 92.0 172.1 61.4 256.0 61.4 Z M256.0 90.7 C327.1 90.7 394.9 118.9 417.5 195.9 C422.6 244.2 399.7 268.2 381.9 308.9 L381.9 374.3 C381.9 400.2 360.8 421.3 334.8 421.3 L177.2 421.3 C151.2 421.3 130.1 400.2 130.1 374.3 L130.1 308.9 C112.3 268.2 89.4 244.2 94.5 195.9 C117.1 118.9 184.9 90.7 256.0 90.7 Z' fill='%23D66912' fill-rule='evenodd'/%3E%3Cpath d='M256.0 90.7 C327.1 90.7 394.9 118.9 417.5 195.9 C422.6 244.2 399.7 268.2 381.9 308.9 L381.9 374.3 C381.9 400.2 360.8 421.3 334.8 421.3 L177.2 421.3 C151.2 421.3 130.1 400.2 130.1 374.3 L130.1 308.9 C112.3 268.2 89.4 244.2 94.5 195.9 C117.1 118.9 184.9 90.7 256.0 90.7 Z M314.5 171.4 C326.8 171.4 336.7 181.4 336.7 193.7 C336.7 206.0 326.8 215.9 314.5 215.9 C302.2 215.9 292.2 206.0 292.2 193.7 C292.2 181.4 302.2 171.4 314.5 171.4 Z M287.8 252.2 C287.8 240.2 297.5 230.6 309.4 230.6 C321.3 230.6 331.0 240.2 331.0 252.2 L331.0 292.9 C331.0 356.5 286.5 389.5 233.1 381.9 C212.8 379.3 201.3 364.1 203.9 347.6 C206.4 332.3 221.7 325.9 238.2 331.0 C271.3 338.7 287.8 318.3 287.8 290.3 L287.8 252.2 Z' fill='%23F8B25D' fill-rule='evenodd'/%3E%3Cpath d='M314.5 171.4 C326.8 171.4 336.7 181.4 336.7 193.7 C336.7 206.0 326.8 215.9 314.5 215.9 C302.2 215.9 292.2 206.0 292.2 193.7 C292.2 181.4 302.2 171.4 314.5 171.4 Z' fill='%23FFF6E8'/%3E%3Cpath d='M287.8 252.2 C287.8 240.2 297.5 230.6 309.4 230.6 C321.3 230.6 331.0 240.2 331.0 252.2 L331.0 292.9 C331.0 356.5 286.5 389.5 233.1 381.9 C212.8 379.3 201.3 364.1 203.9 347.6 C206.4 332.3 221.7 325.9 238.2 331.0 C271.3 338.7 287.8 318.3 287.8 290.3 L287.8 252.2 Z' fill='%23FFF6E8'/%3E%3C/g%3E%3C/svg%3E"">
  <style>
    :root {
      --bg-base: #f5f6f8;
      --bg-glow-1: rgba(217, 120, 40, 0.14);
      --bg-glow-2: rgba(233, 149, 69, 0.08);
      --card-bg: rgba(255, 255, 255, 0.92);
      --card-border: rgba(15, 23, 42, 0.08);
      --card-shadow: 0 24px 60px -16px rgba(15, 23, 42, 0.12), 0 4px 16px -4px rgba(15, 23, 42, 0.05);
      --text-primary: #18181b;
      --text-secondary: #52525b;
      --text-muted: #8a8f98;
      --brand-accent: #b8550a;
      --brand-accent-hover: #a14807;
      --brand-accent-pressed: #8a3d06;
      --brand-tile-bg: linear-gradient(145deg, #fff5ea 0%, #fde9d3 100%);
      --brand-tile-border: rgba(217, 120, 40, 0.22);
      --chip-bg: #f4f5f7;
      --chip-border: rgba(15, 23, 42, 0.06);
      --success-fg: #15803d;
      --success-bg: #ecfdf5;
      --success-ring: rgba(22, 163, 74, 0.16);
      --error-fg: #b91c1c;
      --error-bg: #fef2f2;
      --error-ring: rgba(220, 38, 38, 0.16);
    }
    @media (prefers-color-scheme: dark) {
      :root {
        --bg-base: #111215;
        --bg-glow-1: rgba(240, 163, 94, 0.14);
        --bg-glow-2: rgba(217, 120, 40, 0.07);
        --card-bg: rgba(28, 30, 36, 0.92);
        --card-border: rgba(255, 255, 255, 0.1);
        --card-shadow: 0 28px 64px -16px rgba(0, 0, 0, 0.58), 0 6px 20px -4px rgba(0, 0, 0, 0.35);
        --text-primary: #f4f4f5;
        --text-secondary: #b4b9c2;
        --text-muted: #7c828d;
        --brand-accent: #d97828;
        --brand-accent-hover: #e68a3e;
        --brand-accent-pressed: #c2671d;
        --brand-tile-bg: linear-gradient(145deg, rgba(240, 163, 94, 0.18) 0%, rgba(217, 120, 40, 0.1) 100%);
        --brand-tile-border: rgba(240, 163, 94, 0.28);
        --chip-bg: rgba(255, 255, 255, 0.05);
        --chip-border: rgba(255, 255, 255, 0.08);
        --success-fg: #4ade80;
        --success-bg: rgba(34, 197, 94, 0.14);
        --success-ring: rgba(74, 222, 128, 0.24);
        --error-fg: #f87171;
        --error-bg: rgba(248, 113, 113, 0.14);
        --error-ring: rgba(248, 113, 113, 0.24);
      }
    }
    * { box-sizing: border-box; }
    html, body { height: 100%; margin: 0; }
    body {
      display: flex;
      min-height: 100vh;
      padding: 24px 16px;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      font-family: ""Segoe UI Variable"", ""Segoe UI"", ""Microsoft YaHei UI"", -apple-system, BlinkMacSystemFont, ""PingFang SC"", sans-serif;
      color: var(--text-primary);
      background-color: var(--bg-base);
      background-image:
        radial-gradient(640px 360px at 50% 0%, var(--bg-glow-1), transparent 72%),
        radial-gradient(480px 320px at 85% 100%, var(--bg-glow-2), transparent 70%);
      -webkit-font-smoothing: antialiased;
    }
    .card {
      position: relative;
      overflow: hidden;
      width: min(440px, 100%);
      padding: 36px 32px 28px;
      text-align: center;
      background: var(--card-bg);
      border: 1px solid var(--card-border);
      border-radius: 20px;
      box-shadow: var(--card-shadow);
      backdrop-filter: blur(18px);
      -webkit-backdrop-filter: blur(18px);
      animation: cardIn 320ms cubic-bezier(0.22, 1, 0.36, 1) both;
    }
    .card::before {
      content: """";
      position: absolute;
      inset: 0 0 auto 0;
      height: 3px;
      background: linear-gradient(90deg, #e99545 0%, #d97828 50%, #b8550a 100%);
    }
    .card.is-error::before {
      background: linear-gradient(90deg, #f87171 0%, #dc2626 100%);
    }
    .brand {
      display: inline-flex;
      align-items: center;
      gap: 12px;
      margin-bottom: 28px;
      text-align: left;
    }
    .brand-icon {
      display: inline-flex;
      width: 44px;
      height: 44px;
      align-items: center;
      justify-content: center;
      border-radius: 12px;
      background: var(--brand-tile-bg);
      border: 1px solid var(--brand-tile-border);
      flex-shrink: 0;
    }
    .brand-text {
      display: flex;
      flex-direction: column;
      gap: 1px;
    }
    .brand-name {
      font-size: 17px;
      font-weight: 600;
      letter-spacing: -0.01em;
      line-height: 1.25;
      color: var(--text-primary);
    }
    .brand-sub {
      font-size: 12px;
      color: var(--text-muted);
      line-height: 1.25;
    }
    .badge-wrap {
      display: flex;
      justify-content: center;
      margin-bottom: 18px;
    }
    .badge {
      display: inline-flex;
      width: 64px;
      height: 64px;
      align-items: center;
      justify-content: center;
      border-radius: 50%;
    }
    .badge.is-success {
      color: var(--success-fg);
      background: var(--success-bg);
      box-shadow: 0 0 0 8px var(--success-ring);
    }
    .badge.is-error {
      color: var(--error-fg);
      background: var(--error-bg);
      box-shadow: 0 0 0 8px var(--error-ring);
    }
    .check-path {
      stroke-dasharray: 28;
      stroke-dashoffset: 28;
      animation: drawCheck 420ms 140ms cubic-bezier(0.22, 1, 0.36, 1) forwards;
    }
    h1 {
      margin: 0 0 10px;
      font-size: 22px;
      font-weight: 600;
      line-height: 1.35;
      letter-spacing: -0.015em;
      color: var(--text-primary);
    }
    .message {
      margin: 0 auto;
      max-width: 340px;
      font-size: 14px;
      line-height: 1.65;
      color: var(--text-secondary);
    }
    .guide-box {
      margin-top: 22px;
      padding: 12px 16px;
      border-radius: 12px;
      background: var(--chip-bg);
      border: 1px solid var(--chip-border);
      font-size: 13px;
      color: var(--text-secondary);
      display: inline-flex;
      align-items: center;
      justify-content: center;
      flex-wrap: wrap;
      gap: 6px;
    }
    kbd {
      display: inline-flex;
      align-items: center;
      justify-content: center;
      min-width: 24px;
      height: 22px;
      padding: 0 6px;
      border-radius: 6px;
      font-family: ui-monospace, ""Cascadia Mono"", Consolas, monospace;
      font-size: 11px;
      font-weight: 600;
      color: var(--text-primary);
      background: var(--card-bg);
      border: 1px solid var(--card-border);
      box-shadow: 0 1px 0 var(--card-border);
    }
    .status-chip {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      margin-top: 16px;
      padding: 6px 12px;
      border-radius: 999px;
      font-size: 12px;
      color: var(--text-muted);
      background: var(--chip-bg);
      border: 1px solid var(--chip-border);
    }
    .status-dot {
      width: 6px;
      height: 6px;
      border-radius: 50%;
      background: var(--success-fg);
    }
    .card.is-error .status-dot { background: var(--error-fg); }
    @keyframes cardIn {
      from { opacity: 0; transform: translateY(10px) scale(0.985); }
      to { opacity: 1; transform: translateY(0) scale(1); }
    }
    @keyframes drawCheck {
      to { stroke-dashoffset: 0; }
    }
    @media (prefers-reduced-motion: reduce) {
      .card, .check-path { animation: none; stroke-dashoffset: 0; }
    }
    @media (max-width: 480px) {
      .card { padding: 30px 20px 24px; border-radius: 16px; }
    }
  </style>
</head>
<body>
  <main class=""card {{STATUS_CLASS}}"">
    <div class=""brand"">
      <div class=""brand-icon"">
        <svg xmlns=""http://www.w3.org/2000/svg"" width=""28"" height=""28"" viewBox=""0 0 512 512"" role=""img"" aria-label=""面包集 BreadJ""><path d=""M256.0 61.4 C339.9 61.4 420.0 92.0 446.7 188.6 C451.8 236.9 428.9 262.4 411.1 303.1 L411.1 374.3 C411.1 416.4 377.0 450.6 334.8 450.6 L177.2 450.6 C135.0 450.6 100.9 416.4 100.9 374.3 L100.9 303.1 C83.1 262.4 60.2 236.9 65.3 188.6 C92.0 92.0 172.1 61.4 256.0 61.4 Z M256.0 90.7 C327.1 90.7 394.9 118.9 417.5 195.9 C422.6 244.2 399.7 268.2 381.9 308.9 L381.9 374.3 C381.9 400.2 360.8 421.3 334.8 421.3 L177.2 421.3 C151.2 421.3 130.1 400.2 130.1 374.3 L130.1 308.9 C112.3 268.2 89.4 244.2 94.5 195.9 C117.1 118.9 184.9 90.7 256.0 90.7 Z"" fill=""#D66912"" fill-rule=""evenodd""/><path d=""M256.0 90.7 C327.1 90.7 394.9 118.9 417.5 195.9 C422.6 244.2 399.7 268.2 381.9 308.9 L381.9 374.3 C381.9 400.2 360.8 421.3 334.8 421.3 L177.2 421.3 C151.2 421.3 130.1 400.2 130.1 374.3 L130.1 308.9 C112.3 268.2 89.4 244.2 94.5 195.9 C117.1 118.9 184.9 90.7 256.0 90.7 Z M314.5 171.4 C326.8 171.4 336.7 181.4 336.7 193.7 C336.7 206.0 326.8 215.9 314.5 215.9 C302.2 215.9 292.2 206.0 292.2 193.7 C292.2 181.4 302.2 171.4 314.5 171.4 Z M287.8 252.2 C287.8 240.2 297.5 230.6 309.4 230.6 C321.3 230.6 331.0 240.2 331.0 252.2 L331.0 292.9 C331.0 356.5 286.5 389.5 233.1 381.9 C212.8 379.3 201.3 364.1 203.9 347.6 C206.4 332.3 221.7 325.9 238.2 331.0 C271.3 338.7 287.8 318.3 287.8 290.3 L287.8 252.2 Z"" fill=""#F8B25D"" fill-rule=""evenodd""/><path d=""M314.5 171.4 C326.8 171.4 336.7 181.4 336.7 193.7 C336.7 206.0 326.8 215.9 314.5 215.9 C302.2 215.9 292.2 206.0 292.2 193.7 C292.2 181.4 302.2 171.4 314.5 171.4 Z"" fill=""#FFF6E8""/><path d=""M287.8 252.2 C287.8 240.2 297.5 230.6 309.4 230.6 C321.3 230.6 331.0 240.2 331.0 252.2 L331.0 292.9 C331.0 356.5 286.5 389.5 233.1 381.9 C212.8 379.3 201.3 364.1 203.9 347.6 C206.4 332.3 221.7 325.9 238.2 331.0 C271.3 338.7 287.8 318.3 287.8 290.3 L287.8 252.2 Z"" fill=""#FFF6E8""/></svg>
      </div>
      <div class=""brand-text"">
        <span class=""brand-name"">面包集壁纸</span>
        <span class=""brand-sub"">BreadJ Wallpaper</span>
      </div>
    </div>
    <div class=""badge-wrap"">
      <div class=""badge {{STATUS_CLASS}}"">{{STATUS_ICON}}</div>
    </div>
    <h1>{{TITLE}}</h1>
    <p class=""message"">{{MESSAGE}}</p>
    <div class=""guide-box"">{{GUIDE_HTML}}</div>
    <div class=""status-chip"">
      <span class=""status-dot"" aria-hidden=""true""></span>
      <span>{{PILL_TEXT}}</span>
    </div>
  </main>
</body>
</html>";

                return template
                    .Replace("{{TITLE}}", title)
                    .Replace("{{MESSAGE}}", message)
                    .Replace("{{GUIDE_HTML}}", guideHtml)
                    .Replace("{{PILL_TEXT}}", pillText)
                    .Replace("{{STATUS_CLASS}}", statusClass)
                    .Replace("{{STATUS_ICON}}", statusIcon);
            }

            public void Dispose()
            {
                listener.Close();
            }
        }
    }
}

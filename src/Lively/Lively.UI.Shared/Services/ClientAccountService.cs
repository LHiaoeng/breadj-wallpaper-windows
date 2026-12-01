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

        internal ClientAccountService(IHttpClientFactory httpClientFactory, ClientApiEnvironment apiEnvironment, string dataDirectory)
        {
            httpClient = httpClientFactory.CreateClient("ClientAccount");
            httpClient.Timeout = TimeSpan.FromSeconds(15);
            apiBaseAddress = apiEnvironment.BaseAddress;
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

        public async Task SignInAsync(CancellationToken cancellationToken)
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
                using var callback = LoopbackCallback.Start();
                var callbackUri = callback.CallbackUri;
                var authorizeUri = BuildAuthorizeUri(callbackUri, state, challenge);
                Process.Start(new ProcessStartInfo(authorizeUri.AbsoluteUri) { UseShellExecute = true });

                var code = await callback.WaitForCodeAsync(state, cancellationToken);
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
            response.EnsureSuccessStatusCode();
            var json = JObject.Parse(await response.Content.ReadAsStringAsync());
            if (json.Value<int?>("code") != 200)
                throw new InvalidOperationException(json.Value<string>("message") ?? "The account request failed.");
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

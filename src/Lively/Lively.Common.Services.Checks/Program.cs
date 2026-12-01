using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Lively.Common.Helpers;
using Lively.Common.Services;
using Lively.Models.OnlineWallpaper;
using Microsoft.Extensions.Http;

const string variableName = ClientApiEnvironment.EnvironmentVariableName;
var originalValue = Environment.GetEnvironmentVariable(variableName);

try
{
#if DEBUG
    Environment.SetEnvironmentVariable(variableName, null);
    Equal("http://127.0.0.1:9527/", ClientApiEnvironment.Create().BaseAddress.AbsoluteUri);

    Environment.SetEnvironmentVariable(variableName, "https://localhost:5432/api");
    Equal("https://localhost:5432/api/", ClientApiEnvironment.Create().BaseAddress.AbsoluteUri);

    var selected = ClientApiEnvironment.Create();
    Environment.SetEnvironmentVariable(variableName, "http://127.0.0.1:9527/");
    Equal("https://localhost:5432/api/", selected.BaseAddress.AbsoluteUri);

    Environment.SetEnvironmentVariable(variableName, "https://api.breadj.com/");
    Throws<InvalidOperationException>(() => ClientApiEnvironment.Create());

    Environment.SetEnvironmentVariable(variableName, "http://192.168.1.20:9527/");
    Throws<InvalidOperationException>(() => ClientApiEnvironment.Create());

    Environment.SetEnvironmentVariable(variableName, "not an absolute URL");
    Throws<InvalidOperationException>(() => ClientApiEnvironment.Create());

    Environment.SetEnvironmentVariable(variableName, "   ");
    Throws<InvalidOperationException>(() => ClientApiEnvironment.Create());
#else
    Environment.SetEnvironmentVariable(variableName, null);
    Equal("https://api.breadj.com/", ClientApiEnvironment.Create().BaseAddress.AbsoluteUri);

    Environment.SetEnvironmentVariable(variableName, "http://127.0.0.1:5432/");
    Equal("https://api.breadj.com/", ClientApiEnvironment.Create().BaseAddress.AbsoluteUri);
#endif

    await CheckClientAccountIsolationAsync(variableName);
}
finally
{
    Environment.SetEnvironmentVariable(variableName, originalValue);
}

static void Equal(string expected, string actual)
{
    if (expected != actual)
        throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
}

static async Task CheckClientAccountIsolationAsync(string variableName)
{
    Environment.SetEnvironmentVariable(variableName, "http://127.0.0.1:5321/");
    var environmentA = ClientApiEnvironment.Create();
    Environment.SetEnvironmentVariable(variableName, "http://127.0.0.1:5322/");

    var tempParent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "Lively.ClientApiChecks"));
    var tempRoot = Path.GetFullPath(Path.Combine(tempParent, Guid.NewGuid().ToString("N")));
    var tempPrefix = tempParent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    if (!tempRoot.StartsWith(tempPrefix, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("The account check data directory is outside its temporary root.");

    Directory.CreateDirectory(tempRoot);
    try
    {
        var legacyPath = Path.Combine(tempRoot, "ClientAccountTokens.dat");
        EncryptUtil.Store(new
        {
            AccessToken = "legacy-access",
            RefreshToken = "legacy-refresh",
            Username = "legacy-user",
            PasswordChangeRequired = false
        }, legacyPath);

        var legacyHandler = new RecordingHandler();
        var legacyAccount = new Lively.UI.Shared.Services.ClientAccountService(
            new RecordingHttpClientFactory(legacyHandler), environmentA, tempRoot);
        if (legacyAccount.IsSignedIn)
            throw new InvalidOperationException("Legacy credentials were loaded as the current account.");
        await legacyAccount.RestoreAsync(CancellationToken.None);
        await legacyAccount.SignOutAsync(CancellationToken.None);
        if (!File.Exists(legacyPath) || legacyHandler.Requests.Count != 0)
            throw new InvalidOperationException("Legacy credentials were read, deleted, or sent to an API.");

        var credentialPath = GetCredentialPath(tempRoot, environmentA.BaseAddress);
        EncryptUtil.Store(new
        {
            AccessToken = "environment-a-access",
            RefreshToken = "environment-a-refresh",
            Username = "environment-a-user",
            PasswordChangeRequired = false
        }, credentialPath);

        var accountHandler = new RecordingHandler { PasswordChangeRequired = true };
        var account = new Lively.UI.Shared.Services.ClientAccountService(
            new RecordingHttpClientFactory(accountHandler), environmentA, tempRoot);
        if (!account.IsSignedIn)
            throw new InvalidOperationException("Credentials were not restored for their API environment.");
        await account.RestoreAsync(CancellationToken.None);
        await account.ConfirmActiveUseAsync(CancellationToken.None);
        var accountRequest = accountHandler.Requests.Single(request => request.Uri.AbsolutePath == "/client/v1/me/account");
        Equal(environmentA.BaseAddress.GetLeftPart(UriPartial.Authority),
            accountRequest.Uri.GetLeftPart(UriPartial.Authority));
        Equal("environment-a-access", accountRequest.BearerToken);
        var activityRequest = accountHandler.Requests.Single(request => request.Uri.AbsolutePath == "/client/v1/me/authorization/activity");
        Equal("environment-a-access", activityRequest.BearerToken);

        var favoriteChanges = new List<(long Generation, long Id, WallpaperCatalogRecord Wallpaper)>();
        account.FavoriteChanged += (generation, id, wallpaper) => favoriteChanges.Add((generation, id, wallpaper));
        var favoriteWallpaper = new WallpaperCatalogRecord { Id = 123, Title = "Favorite wallpaper" };
        var favoriteGeneration = account.SessionGeneration;
        accountHandler.PauseFavoriteWrite = true;
        var addition = account.AddFavoriteAsync(123, favoriteWallpaper, CancellationToken.None, favoriteGeneration);
        await accountHandler.FavoriteWriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var overlappingPage = account.GetFavoritesPageAsync(2, CancellationToken.None, false);
        if (overlappingPage.IsCompleted || favoriteChanges.Count != 0)
            throw new InvalidOperationException("A page or change completed before the overlapping favorite write.");
        accountHandler.ReleaseFavoriteWrite.TrySetResult(true);
        await addition;
        await overlappingPage;
        await account.RemoveFavoriteAsync(123, CancellationToken.None, favoriteGeneration);
        accountHandler.RejectFavorite = true;
        await ThrowsAsync<InvalidOperationException>(() =>
            account.AddFavoriteAsync(123, favoriteWallpaper, CancellationToken.None, favoriteGeneration));
        if (!favoriteChanges.SequenceEqual(new[]
            {
                (favoriteGeneration, 123L, favoriteWallpaper),
                (favoriteGeneration, 123L, (WallpaperCatalogRecord)null)
            }))
            throw new InvalidOperationException("Only successful favorite writes for the current session should publish a change.");

        var catalogHandler = new RecordingHandler();
        var catalog = new WallpaperCatalogService(new RecordingHttpClientFactory(catalogHandler), environmentA);
        await catalog.GetPageAsync(1, null, null, CancellationToken.None);
        Equal(environmentA.BaseAddress.GetLeftPart(UriPartial.Authority),
            catalogHandler.Requests.Single().Uri.GetLeftPart(UriPartial.Authority));

#if DEBUG
        var environmentB = ClientApiEnvironment.Create();
        var environmentBHandler = new RecordingHandler();
        var accountB = new Lively.UI.Shared.Services.ClientAccountService(
            new RecordingHttpClientFactory(environmentBHandler), environmentB, tempRoot);
        if (accountB.IsSignedIn)
            throw new InvalidOperationException("Credentials from another local API environment were restored.");
        await accountB.RestoreAsync(CancellationToken.None);
        await accountB.ConfirmActiveUseAsync(CancellationToken.None);
        if (environmentBHandler.Requests.Count != 0)
            throw new InvalidOperationException("Credentials from another local API environment were sent to an API.");
#endif

        Environment.SetEnvironmentVariable(variableName, "http://127.0.0.1:5323/");
        var guardedEnvironment = ClientApiEnvironment.Create();
        var guardedHandler = new RecordingHandler { PauseActivity = true };
        EncryptUtil.Store(new
        {
            AccessToken = "guarded-access",
            RefreshToken = "guarded-refresh",
            Username = "guarded-user",
            PasswordChangeRequired = false
        }, GetCredentialPath(tempRoot, guardedEnvironment.BaseAddress));
        var guardedAccount = new Lively.UI.Shared.Services.ClientAccountService(
            new RecordingHttpClientFactory(guardedHandler), guardedEnvironment, tempRoot);
        await guardedAccount.RestoreAsync(CancellationToken.None);
        var guardedGeneration = guardedAccount.SessionGeneration;
        var removal = guardedAccount.RemoveFavoriteAsync(123, CancellationToken.None, guardedGeneration);
        await guardedHandler.ActivityRequestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var guardedSignOut = await guardedAccount.SignOutAsync(CancellationToken.None);
        if (guardedSignOut != Lively.UI.Shared.Services.ClientAccountSignOutResult.Completed)
            throw new InvalidOperationException("The guarded test account could not be signed out.");
        guardedHandler.ReleaseActivity.TrySetResult(true);
        await ThrowsAsync<OperationCanceledException>(() => removal);
        if (guardedHandler.Requests.Any(request => request.Uri.AbsolutePath == "/client/v1/me/favorites/123"))
            throw new InvalidOperationException("A favorite deletion was sent after the account changed.");

        var signOut = await account.SignOutAsync(CancellationToken.None);
        if (signOut != Lively.UI.Shared.Services.ClientAccountSignOutResult.Completed)
            throw new InvalidOperationException("The current environment credentials were not signed out cleanly.");
        var revokeRequest = accountHandler.Requests.Single(request => request.Uri.AbsolutePath == "/oauth2/revoke");
        Equal(environmentA.BaseAddress.GetLeftPart(UriPartial.Authority),
            revokeRequest.Uri.GetLeftPart(UriPartial.Authority));
    }
    finally
    {
        Directory.Delete(tempRoot, true);
    }
}

static string GetCredentialPath(string dataDirectory, Uri apiBaseAddress)
{
    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apiBaseAddress.AbsoluteUri)));
    return Path.Combine(dataDirectory, "ClientAccountTokens." + hash + ".dat");
}

#if DEBUG
static void Throws<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}
#endif

static async Task ThrowsAsync<TException>(Func<Task> action) where TException : Exception
{
    try
    {
        await action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

sealed class RecordingHttpClientFactory : IHttpClientFactory
{
    private readonly HttpMessageHandler handler;

    public RecordingHttpClientFactory(HttpMessageHandler handler)
    {
        this.handler = handler;
    }

    public HttpClient CreateClient(string name) => new HttpClient(handler, false);
}

sealed class RecordingHandler : HttpMessageHandler
{
    public bool PasswordChangeRequired { get; set; }
    public bool PauseActivity { get; set; }
    public bool PauseFavoriteWrite { get; set; }
    public bool RejectFavorite { get; set; }
    public TaskCompletionSource<bool> ActivityRequestStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool> ReleaseActivity { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool> FavoriteWriteStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool> ReleaseFavoriteWrite { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<CapturedRequest> Requests { get; } = new List<CapturedRequest>();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(new CapturedRequest(request.RequestUri, request.Headers.Authorization?.Parameter));
        if (PauseActivity && request.RequestUri.AbsolutePath == "/client/v1/me/authorization/activity")
        {
            ActivityRequestStarted.TrySetResult(true);
            await ReleaseActivity.Task.WaitAsync(cancellationToken);
        }
        if (PauseFavoriteWrite && request.Method == HttpMethod.Put &&
            request.RequestUri.AbsolutePath.StartsWith("/client/v1/me/favorites/", StringComparison.Ordinal))
        {
            FavoriteWriteStarted.TrySetResult(true);
            await ReleaseFavoriteWrite.Task.WaitAsync(cancellationToken);
        }
        var body = request.RequestUri.AbsolutePath switch
        {
            var path when path == "/client/v1/me/favorites" || path.StartsWith("/rest/", StringComparison.Ordinal) =>
                "{\"code\":200,\"data\":{\"records\":[],\"total\":0}}",
            var path when RejectFavorite && path.StartsWith("/client/v1/me/favorites/", StringComparison.Ordinal) =>
                "{\"code\":400,\"msg\":\"Favorite rejected\"}",
            _ => $"{{\"code\":200,\"data\":{{\"username\":\"test-user\",\"passwordChangeRequired\":{PasswordChangeRequired.ToString().ToLowerInvariant()}}}}}"
        };
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
    }
}

sealed class CapturedRequest
{
    public CapturedRequest(Uri uri, string bearerToken)
    {
        Uri = uri;
        BearerToken = bearerToken;
    }

    public Uri Uri { get; }
    public string BearerToken { get; }
}

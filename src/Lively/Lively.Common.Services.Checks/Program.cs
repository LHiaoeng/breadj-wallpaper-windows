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
    await CheckAppUpdaterAndDownloadVerificationAsync();
    CheckOnlineWallpaperUrlResolver();
    CheckEcosystemLinks();
}
finally
{
    Environment.SetEnvironmentVariable(variableName, originalValue);
}

static void CheckEcosystemLinks()
{
    Equal("https://www.breadj.com/", EcosystemLinks.MainSiteDisplayUrl);
    Equal("https://wallpaper.breadj.com/", EcosystemLinks.WebsiteDisplayUrl);
    Equal("轮换先知", EcosystemLinks.MiniProgramSearchName);
    Throws<ArgumentException>(() => EcosystemLinks.AppendUtmParameters("http://www.breadj.com/", EcosystemLinkPlacement.Toolbar));
    Throws<ArgumentException>(() => EcosystemLinks.AppendUtmParameters("/relative", EcosystemLinkPlacement.Toolbar));

    foreach (var placement in Enum.GetValues<EcosystemLinkPlacement>())
    {
        var content = placement.ToString().ToLowerInvariant();
        var expectedQuery = $"utm_source=breadj_windows&utm_medium=client&utm_content={content}";
        CheckLink(EcosystemLinks.GetMainSiteUrl(placement), "https://www.breadj.com/", expectedQuery, "");
        CheckLink(EcosystemLinks.GetWebsiteUrl(placement), "https://wallpaper.breadj.com/", expectedQuery, "");
        CheckLink(
            EcosystemLinks.AppendUtmParameters(
                "https://www.breadj.com/?tag=a%26b&tag=c&UTM_SOURCE=old&utm_source=older&utm%5Fmedium=old&utm_content=old#guide", placement),
            "https://www.breadj.com/", $"tag=a%26b&tag=c&{expectedQuery}", "#guide");
    }

    static void CheckLink(string url, string expectedBaseUrl, string expectedQuery, string expectedFragment)
    {
        var uri = new Uri(url, UriKind.Absolute);
        Equal(Uri.UriSchemeHttps, uri.Scheme);
        Equal(expectedBaseUrl, uri.GetLeftPart(UriPartial.Path));
        Equal($"?{expectedQuery}", uri.Query);
        Equal(expectedFragment, uri.Fragment);
    }
}

static void CheckOnlineWallpaperUrlResolver()
{
    // Full HTTP(S) URLs pass through unchanged.
    Equal(
        "https://cdn.example.com/wallpapers/test.jpg",
        OnlineWallpaperUrlResolver.ResolveResourceUri("https://cdn.example.com/wallpapers/test.jpg")?.AbsoluteUri);
    Equal(
        "http://cdn.example.com/wallpapers/test.mp4",
        OnlineWallpaperUrlResolver.ResolveResourceUri("  http://cdn.example.com/wallpapers/test.mp4  ")?.AbsoluteUri);

    // Protocol-relative URLs get https:.
    Equal(
        "https://cdn.example.com/a.jpg",
        OnlineWallpaperUrlResolver.ResolveResourceUri("//cdn.example.com/a.jpg")?.AbsoluteUri);

    // CommunityDragon without version gets latest/.
    const string expectedCd =
        "https://communitydragon.breadj.com/latest/plugins/rcp-be-lol-game-data/global/default/v1/champion-splashes/1/1000.jpg";
    Equal(
        expectedCd,
        OnlineWallpaperUrlResolver.ResolveResourceUri("plugins/rcp-be-lol-game-data/global/default/v1/champion-splashes/1/1000.jpg")?.AbsoluteUri);
    Equal(
        expectedCd,
        OnlineWallpaperUrlResolver.ResolveResourceUri("/plugins/rcp-be-lol-game-data/global/default/v1/champion-splashes/1/1000.jpg")?.AbsoluteUri);
    Equal(
        expectedCd,
        OnlineWallpaperUrlResolver.ResolveResourceUri(@"plugins\rcp-be-lol-game-data\global\default\v1\champion-splashes\1\1000.jpg")?.AbsoluteUri);

    // CommunityDragon with explicit version preserves version without duplicating latest/.
    Equal(
        expectedCd,
        OnlineWallpaperUrlResolver.ResolveResourceUri("latest/plugins/rcp-be-lol-game-data/global/default/v1/champion-splashes/1/1000.jpg")?.AbsoluteUri);
    Equal(
        "https://communitydragon.breadj.com/pbe/plugins/rcp-be-lol-game-data/global/default/v1/champion-splashes/1/1000.jpg",
        OnlineWallpaperUrlResolver.ResolveResourceUri("/pbe/plugins/rcp-be-lol-game-data/global/default/v1/champion-splashes/1/1000.jpg")?.AbsoluteUri);

    // Generic relative paths resolve to OSS domain.
    Equal(
        "https://oss.breadj.com/wallpaper/2026/demo.jpg",
        OnlineWallpaperUrlResolver.ResolveResourceUri("wallpaper/2026/demo.jpg")?.AbsoluteUri);
    Equal(
        "https://oss.breadj.com/wallpaper/2026/demo.mp4",
        OnlineWallpaperUrlResolver.ResolveResourceUri("/wallpaper/2026/demo.mp4")?.AbsoluteUri);
    Equal(
        "https://oss.breadj.com/wallpaper/2026/demo.jpg",
        OnlineWallpaperUrlResolver.ResolveResourceUri(@"\wallpaper\2026\demo.jpg")?.AbsoluteUri);

    // Relative ./ or ../ paths, unsafe schemes, UserInfo, and blank strings are rejected.
    var rejected = new[]
    {
        null,
        "",
        "   ",
        "./local.jpg",
        "../parent.jpg",
        @".\local.jpg",
        @"..\parent.jpg",
        "javascript:alert(1)",
        "file:///C:/a.jpg",
        "data:image/png;base64,AA==",
        "https://user:pass@oss.breadj.com/a.jpg"
    };
    foreach (var candidate in rejected)
    {
        if (OnlineWallpaperUrlResolver.ResolveResourceUri(candidate) != null)
            throw new InvalidOperationException($"Expected ResolveResourceUri to reject '{candidate}'.");
    }

    // External link resolution accepts http(s) and //, but does not prepend OSS domain to bare relative paths.
    Equal(
        "https://lol.qq.com/",
        OnlineWallpaperUrlResolver.ResolveExternalHttpUri("https://lol.qq.com")?.AbsoluteUri);
    Equal(
        "https://example.com/path",
        OnlineWallpaperUrlResolver.ResolveExternalHttpUri("//example.com/path")?.AbsoluteUri);
    if (OnlineWallpaperUrlResolver.ResolveExternalHttpUri("wallpaper/2026/demo.jpg") != null)
        throw new InvalidOperationException("Expected ResolveExternalHttpUri to reject bare relative path.");
}

static async Task CheckAppUpdaterAndDownloadVerificationAsync()
{
    var samplePayload = Encoding.UTF8.GetBytes("breadj-wallpaper-installer-payload-v2.2.3.0");
    var sampleSha256 = Convert.ToHexString(SHA256.HashData(samplePayload)).ToLowerInvariant();
    var r2DownloadHost = string.Join(".", "dl", "chromaart", "lol");
    var ossHost = string.Join(".", "oss", "breadj", "com");
    var imgHost = string.Join(".", "img", "chromaart", "lol");
    var githubHost = string.Join(".", "github", "com");
    var evilHost = string.Join(".", "evil", "example", "com");
    var assetFileName = "BreadJWallpaper_2.2.3.0_x64.exe";

    static string BuildHttpsUrl(string host, string path) => new UriBuilder(Uri.UriSchemeHttps, host) { Path = path }.Uri.AbsoluteUri;

    var r2DownloadUrl = BuildHttpsUrl(r2DownloadHost, "/apps/wallpaper-windows/releases/v2.2.3.0/" + assetFileName);
    var githubDownloadUrl = BuildHttpsUrl(githubHost, "/LHiaoeng/breadj-wallpaper-windows/releases/download/v2.2.3.0/" + assetFileName);
    var shaSumsUrl = BuildHttpsUrl(githubHost, "/LHiaoeng/breadj-wallpaper-windows/releases/download/v2.2.3.0/SHA256SUMS.txt");

    // 1. Domain whitelist checks
    const string expectedManifestUrl = "https://wallpaper.breadj.com/releases/windows/latest.json";
    Equal(expectedManifestUrl, Lively.Common.Constants.ApplicationType.LatestUpdateManifestUrl);
    if (!GithubUpdaterService.IsAllowedDownloadUri(new Uri(expectedManifestUrl)) ||
        !GithubUpdaterService.IsAllowedDownloadUri(new Uri(BuildHttpsUrl(ossHost, "/test.exe"))) ||
        !GithubUpdaterService.IsAllowedDownloadUri(new Uri(r2DownloadUrl)) ||
        !GithubUpdaterService.IsAllowedDownloadUri(new Uri(BuildHttpsUrl(imgHost, "/test.exe"))) ||
        !GithubUpdaterService.IsAllowedDownloadUri(new Uri(githubDownloadUrl)))
    {
        throw new InvalidOperationException("Expected first-party and GitHub HTTPS URLs to be allowed.");
    }

    if (GithubUpdaterService.IsAllowedDownloadUri(new UriBuilder(Uri.UriSchemeHttp, ossHost) { Path = "/test.exe" }.Uri) ||
        GithubUpdaterService.IsAllowedDownloadUri(new Uri(BuildHttpsUrl(evilHost, "/test.exe"))) ||
        GithubUpdaterService.IsAllowedDownloadUri(new Uri(BuildHttpsUrl(ossHost + ".evil.com", "/test.exe"))))
    {
        throw new InvalidOperationException("Expected non-HTTPS or untrusted host URLs to be rejected.");
    }

    // 2. Release manifest with direct download URLs.
    var manifestJson = $@"{{
        ""version"": ""2.2.3.0"",
        ""architecture"": ""x64"",
        ""fileName"": ""{assetFileName}"",
        ""fileSizeBytes"": {samplePayload.Length},
        ""sha256"": ""{sampleSha256}"",
        ""primaryDownloadUrl"": ""{r2DownloadUrl}"",
        ""fallbackDownloadUrl"": ""{githubDownloadUrl}""
    }}";
    var githubCalled = false;
    Task<Octokit.Release> UnexpectedGitHubFallback(string owner, string repo)
    {
        githubCalled = true;
        throw new InvalidOperationException("GitHub fallback should not be invoked when the release manifest succeeds.");
    }

    var manifestUpdater = new GithubUpdaterService(
        (uri, ct) =>
        {
            Equal(expectedManifestUrl, uri.AbsoluteUri);
            return Task.FromResult(manifestJson);
        },
        UnexpectedGitHubFallback,
        new Version(2, 2, 2, 0));

    Lively.Models.Services.AppUpdaterEventArgs publishedSnapshot = null;
    manifestUpdater.UpdateChecked += (_, snapshot) => publishedSnapshot = snapshot;
    var manifestStatus = await manifestUpdater.CheckUpdate(0);
    if (manifestStatus != Lively.Models.Services.AppUpdateStatus.available || githubCalled)
        throw new InvalidOperationException("Release manifest check did not succeed as primary source.");
    Equal("2.2.3.0", manifestUpdater.LastCheckVersion.ToString());
    Equal(r2DownloadUrl, manifestUpdater.LastCheckUri.AbsoluteUri);
    Equal(githubDownloadUrl, manifestUpdater.LastCheckFallbackUri.AbsoluteUri);
    Equal(sampleSha256, manifestUpdater.LastCheckSha256);

    var manifestSnapshot = manifestUpdater.LastCheckSnapshot;
    if (!ReferenceEquals(publishedSnapshot, manifestSnapshot) || manifestSnapshot.UpdateStatus != manifestStatus)
        throw new InvalidOperationException("Update event did not publish the release manifest snapshot and status.");
    Equal("2.2.3.0", manifestSnapshot.UpdateVersion.ToString());
    Equal(r2DownloadUrl, manifestSnapshot.UpdateUri.AbsoluteUri);
    Equal(sampleSha256, manifestSnapshot.Sha256);

    var legacyManifest = manifestJson
        .Replace("\"primaryDownloadUrl\"", "\"ossDownloadUrl\"")
        .Replace("\"fallbackDownloadUrl\"", "\"githubDownloadUrl\"");
    var legacyUpdater = new GithubUpdaterService(
        (uri, ct) => Task.FromResult(legacyManifest),
        UnexpectedGitHubFallback,
        new Version(2, 2, 2, 0));
    if (await legacyUpdater.CheckUpdate(0) != manifestStatus || githubCalled)
        throw new InvalidOperationException("The legacy release manifest did not report an available update.");
    Equal(r2DownloadUrl, legacyUpdater.LastCheckUri.AbsoluteUri);
    Equal(githubDownloadUrl, legacyUpdater.LastCheckFallbackUri.AbsoluteUri);

    var primaryField = $"\"primaryDownloadUrl\": \"{r2DownloadUrl}\",";
    foreach (var replacement in new[] { string.Empty, "\"primaryDownloadUrl\": null,", "\"primaryDownloadUrl\": \"\",", "\"primaryDownloadUrl\": \"  \"," })
    {
        var websiteManifest = manifestJson.Replace(primaryField, replacement);
        var websiteUpdater = new GithubUpdaterService(
            (uri, ct) => Task.FromResult(websiteManifest),
            UnexpectedGitHubFallback,
            new Version(2, 2, 2, 0));
        if (await websiteUpdater.CheckUpdate(0) != manifestStatus || githubCalled ||
            websiteUpdater.LastCheckUri != null || websiteUpdater.LastCheckFallbackUri != null)
        {
            throw new InvalidOperationException("A release manifest without a primary URL must report an available website download.");
        }
        Equal("2.2.3.0", websiteUpdater.LastCheckVersion.ToString());
        Equal(sampleSha256, websiteUpdater.LastCheckSha256);
    }

    const string architectureField = "\"architecture\": \"x64\",";
    foreach (var replacement in new[] { string.Empty, "\"architecture\": \"\"," })
    {
        var invalidManifest = manifestJson.Replace(architectureField, replacement);
        var invalidUpdater = new GithubUpdaterService(
            (uri, ct) => Task.FromResult(invalidManifest),
            (owner, repo) => Task.FromException<Octokit.Release>(new HttpRequestException("GitHub disabled")),
            new Version(2, 2, 2, 0));
        if (await invalidUpdater.CheckUpdate(0) != Lively.Models.Services.AppUpdateStatus.error)
            throw new InvalidOperationException("Release manifest with missing or empty architecture was not rejected.");
    }

    // Use the handler's counted fallback route to detect any request to the redirect target.
    var evilRedirectUrl = BuildHttpsUrl(evilHost, "/malware.exe");
    using (var redirectHandler = new UpdaterDownloadHandler(samplePayload, r2DownloadUrl, evilRedirectUrl, assetFileName)
    {
        RedirectPrimaryToEvilHost = true,
    })
    using (var metadataClient = new HttpClient(redirectHandler, disposeHandler: false))
    {
        await ThrowsAsync<InvalidOperationException>(() => GithubUpdaterService.FetchAllowedTextAsync(
            metadataClient, new Uri(r2DownloadUrl), CancellationToken.None));
        var evilHostRequests = redirectHandler.FallbackRequests;
        if (evilHostRequests != 0)
            throw new InvalidOperationException("Metadata fetch sent a request to the untrusted redirect target.");
    }

    var firstFetch = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
    var fetchCount = 0;
    var concurrentUpdater = new GithubUpdaterService(
        (uri, ct) => Interlocked.Increment(ref fetchCount) == 1 ? firstFetch.Task : Task.FromResult(manifestJson),
        (owner, repo) => throw new InvalidOperationException("Unexpected GitHub fallback."),
        new Version(2, 2, 2, 0));
    var firstCheck = concurrentUpdater.CheckUpdate(0);
    var secondCheck = concurrentUpdater.CheckUpdate(0);
    var fetchCountBeforeRelease = Volatile.Read(ref fetchCount);
    firstFetch.SetResult(manifestJson);
    var concurrentStatuses = await Task.WhenAll(firstCheck, secondCheck);
    if (fetchCountBeforeRelease != 1 || fetchCount != 2 ||
        concurrentStatuses.Any(status => status != manifestStatus) || concurrentUpdater.Status != manifestStatus)
    {
        throw new InvalidOperationException("Concurrent checks did not serialize and report consistent status.");
    }
    Equal("2.2.3.0", concurrentUpdater.LastCheckVersion.ToString());

    // 3. Release manifest failure triggers fallback to GitHub Releases and SHA256SUMS.txt.
    var fallbackRelease = new Octokit.Release(
        url: BuildHttpsUrl("api." + githubHost, "/repos/LHiaoeng/breadj-wallpaper-windows/releases/1"),
        htmlUrl: BuildHttpsUrl(githubHost, "/LHiaoeng/breadj-wallpaper-windows/releases/tag/v2.2.3.0"),
        assetsUrl: string.Empty,
        uploadUrl: string.Empty,
        id: 1,
        nodeId: "1",
        tagName: "v2.2.3.0",
        targetCommitish: "master",
        name: "v2.2.3.0",
        body: "Release notes",
        draft: false,
        prerelease: false,
        createdAt: DateTimeOffset.UtcNow,
        publishedAt: DateTimeOffset.UtcNow,
        author: null,
        tarballUrl: string.Empty,
        zipballUrl: string.Empty,
        assets: new List<Octokit.ReleaseAsset>
        {
            new Octokit.ReleaseAsset(string.Empty, 1, "1", assetFileName, string.Empty, "uploaded", "application/octet-stream", samplePayload.Length, 0, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, githubDownloadUrl, null),
            new Octokit.ReleaseAsset(string.Empty, 2, "2", "SHA256SUMS.txt", string.Empty, "uploaded", "text/plain", 128, 0, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, shaSumsUrl, null),
        });

    var fallbackUpdater = new GithubUpdaterService(
        (uri, ct) =>
        {
            if (uri.AbsoluteUri.EndsWith("latest.json", StringComparison.OrdinalIgnoreCase))
                throw new HttpRequestException("Simulated release manifest outage.");
            if (string.Equals(uri.AbsoluteUri, shaSumsUrl, StringComparison.OrdinalIgnoreCase))
                return Task.FromResult($"{sampleSha256}  {assetFileName}\n");
            throw new InvalidOperationException($"Unexpected metadata fetch URI: {uri}");
        },
        (owner, repo) => Task.FromResult(fallbackRelease),
        new Version(2, 2, 2, 0));

    var fallbackStatus = await fallbackUpdater.CheckUpdate(0);
    if (fallbackStatus != Lively.Models.Services.AppUpdateStatus.available)
        throw new InvalidOperationException("GitHub fallback check did not report update available.");
    Equal(githubDownloadUrl, fallbackUpdater.LastCheckUri.AbsoluteUri);
    Equal(sampleSha256, fallbackUpdater.LastCheckSha256);

    // 4. An untrusted primary URL rejects the release manifest and triggers GitHub fallback.
    var badHostManifest = manifestJson.Replace(r2DownloadUrl, BuildHttpsUrl(evilHost, "/" + assetFileName));
    var badHostUpdater = new GithubUpdaterService(
        (uri, ct) => Task.FromResult(badHostManifest),
        (owner, repo) => Task.FromException<Octokit.Release>(new HttpRequestException("GitHub disabled")),
        new Version(2, 2, 2, 0));
    var badHostStatus = await badHostUpdater.CheckUpdate(0);
    if (badHostStatus != Lively.Models.Services.AppUpdateStatus.error)
        throw new InvalidOperationException("Untrusted primary host in the release manifest was not rejected.");

    using (var request = new HttpRequestMessage(HttpMethod.Get, r2DownloadUrl))
    using (var response = new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request })
    {
        request.Dispose();
        Equal(r2DownloadUrl, response.RequestMessage.RequestUri.AbsoluteUri);
    }

    // 5. AppUpdateDownloadService: primary success, tampered SHA-256 rejection, fallback with allowed redirect, and evil redirect rejection
    var tempRoot = Path.Combine(Path.GetTempPath(), "Lively.UpdaterChecks", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tempRoot);
    try
    {
        var downloadHandler = new UpdaterDownloadHandler(samplePayload, r2DownloadUrl, githubDownloadUrl, assetFileName);
        var downloadService = new AppUpdateDownloadService(new RecordingHttpClientFactory(downloadHandler));

        var downloadedPath = await downloadService.DownloadAndVerifyAsync(
            new Uri(r2DownloadUrl),
            new Uri(githubDownloadUrl),
            tempRoot,
            assetFileName,
            sampleSha256,
            progress: null,
            CancellationToken.None);
        if (!File.Exists(downloadedPath))
            throw new InvalidOperationException("Verified installer file was not saved.");

        // Tampered checksum must fail and remove .part
        var tamperedDir = Path.Combine(tempRoot, "tampered");
        var wrongSha = new string('0', 64);
        await ThrowsAsync<InvalidDataException>(() => downloadService.DownloadAndVerifyAsync(
            new Uri(r2DownloadUrl),
            null,
            tamperedDir,
            assetFileName,
            wrongSha,
            progress: null,
            CancellationToken.None));
        if (Directory.Exists(tamperedDir) && Directory.GetFiles(tamperedDir).Length != 0)
            throw new InvalidOperationException("Tampered installer file was not deleted after SHA-256 failure.");

        // Primary 503 -> fallback GitHub 302 -> release-assets.githubusercontent.com
        downloadHandler.FailPrimary = true;
        var fallbackDir = Path.Combine(tempRoot, "fallback");
        var fallbackPath = await downloadService.DownloadAndVerifyAsync(
            new Uri(r2DownloadUrl),
            new Uri(githubDownloadUrl),
            fallbackDir,
            assetFileName,
            sampleSha256,
            progress: null,
            CancellationToken.None);
        if (!File.Exists(fallbackPath))
            throw new InvalidOperationException("Fallback installer download did not succeed.");

        // Redirect to untrusted host must be rejected
        downloadHandler.FailPrimary = false;
        downloadHandler.RedirectPrimaryToEvilHost = true;
        var evilRedirectDir = Path.Combine(tempRoot, "evil-redirect");
        await ThrowsAsync<InvalidOperationException>(() => downloadService.DownloadAndVerifyAsync(
            new Uri(r2DownloadUrl),
            null,
            evilRedirectDir,
            assetFileName,
            sampleSha256,
            progress: null,
            CancellationToken.None));

        downloadHandler.RedirectPrimaryToEvilHost = false;
        var chunkedDir = Path.Combine(tempRoot, "chunked");
        var progress = new UpdateProgressRecorder();
        downloadHandler.CreatePrimaryContent = () => new StreamContent(new UpdateResponseStream(samplePayload));
        await downloadService.DownloadAndVerifyAsync(
            new Uri(r2DownloadUrl), null, chunkedDir, assetFileName, sampleSha256, progress, CancellationToken.None);
        var finalProgress = progress.Reports.Last();
        if (progress.Reports[0].totalMb != -1d || finalProgress.totalMb <= 0 ||
            Math.Abs(finalProgress.downloadedMb - finalProgress.totalMb) >= 0.0001)
        {
            throw new InvalidOperationException("Download without Content-Length did not report final verification progress.");
        }

        foreach (var throwIOException in new[] { false, true })
        {
            using var cancellation = new CancellationTokenSource();
            var canceledDir = Path.Combine(tempRoot, throwIOException ? "canceled-io" : "canceled");
            var partPath = Path.Combine(canceledDir, assetFileName + ".part");
            var fallbackRequests = downloadHandler.FallbackRequests;
            downloadHandler.CreatePrimaryContent = () => new StreamContent(new UpdateResponseStream(samplePayload, () =>
            {
                if (!File.Exists(partPath))
                    throw new InvalidOperationException("The test must cancel after the partial file is created.");

                cancellation.Cancel();
                if (throwIOException)
                    throw new IOException("The response stream failed during cancellation.");

                cancellation.Token.ThrowIfCancellationRequested();
            }));

            await ThrowsAsync<OperationCanceledException>(() => downloadService.DownloadAndVerifyAsync(
                new Uri(r2DownloadUrl), new Uri(githubDownloadUrl), canceledDir, assetFileName, sampleSha256, null, cancellation.Token));
            if (Directory.EnumerateFileSystemEntries(canceledDir).Any() || downloadHandler.FallbackRequests != fallbackRequests)
                throw new InvalidOperationException("Cancellation left download artifacts or tried the fallback.");
        }

        // Stale older installer artifacts in destination directory must be cleaned up when downloading a newer file
        var staleExePath = Path.Combine(tempRoot, "BreadJWallpaper_2.2.1.9_x64.exe");
        var stalePartPath = Path.Combine(tempRoot, "BreadJWallpaper_2.2.1.9_x64.exe.part");
        var staleDirectory = Path.Combine(tempRoot, "older");
        Directory.CreateDirectory(staleDirectory);
        await File.WriteAllBytesAsync(Path.Combine(staleDirectory, "old.exe"), samplePayload);
        await File.WriteAllBytesAsync(staleExePath, Encoding.UTF8.GetBytes("stale-installer"));
        await File.WriteAllBytesAsync(stalePartPath, Encoding.UTF8.GetBytes("stale-part"));
        downloadHandler.CreatePrimaryContent = () => throw new InvalidOperationException("The verified installer should be reused.");
        var reusedPath = await downloadService.DownloadAndVerifyAsync(
            new Uri(r2DownloadUrl),
            null,
            tempRoot,
            assetFileName,
            sampleSha256,
            progress: null,
            CancellationToken.None);
        Equal(downloadedPath, reusedPath);
        if (File.Exists(staleExePath) || File.Exists(stalePartPath) || Directory.Exists(staleDirectory))
            throw new InvalidOperationException("Stale older update artifacts were not cleaned up.");
        if (!await GithubUpdaterService.VerifyFileSha256Async(reusedPath, sampleSha256))
            throw new InvalidOperationException("Cleanup did not preserve the current verified installer.");
    }
    finally
    {
        if (Directory.Exists(tempRoot))
            Directory.Delete(tempRoot, true);
    }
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
        await ThrowsAsync<Lively.UI.Shared.Services.ClientAccountApiException>(() =>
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

sealed class UpdateProgressRecorder : IProgress<(double downloadedMb, double totalMb)>
{
    public List<(double downloadedMb, double totalMb)> Reports { get; } = new();

    public void Report((double downloadedMb, double totalMb) value) => Reports.Add(value);
}

sealed class UpdateResponseStream : MemoryStream
{
    private readonly Action onEndOfStream;

    public UpdateResponseStream(byte[] payload, Action onEndOfStream = null) : base(payload)
    {
        this.onEndOfStream = onEndOfStream;
    }

    public override bool CanSeek => false;

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        var read = await base.ReadAsync(buffer, offset, count, cancellationToken);
        if (read == 0)
            onEndOfStream?.Invoke();

        return read;
    }
}

sealed class UpdaterDownloadHandler : HttpMessageHandler
{
    private readonly byte[] payload;
    private readonly string primaryUrl;
    private readonly string githubUrl;
    private readonly string redirectedAssetUrl;
    private readonly string evilRedirectUrl;

    public UpdaterDownloadHandler(byte[] payload, string primaryUrl, string githubUrl, string assetFileName)
    {
        this.payload = payload;
        this.primaryUrl = primaryUrl;
        this.githubUrl = githubUrl;
        redirectedAssetUrl = new UriBuilder(Uri.UriSchemeHttps, string.Join(".", "release-assets", "githubusercontent", "com"))
        {
            Path = "/github-production-release-asset/test/" + assetFileName
        }.Uri.AbsoluteUri;
        evilRedirectUrl = new UriBuilder(Uri.UriSchemeHttps, string.Join(".", "evil", "example", "com"))
        {
            Path = "/malware.exe"
        }.Uri.AbsoluteUri;
    }

    public Func<HttpContent> CreatePrimaryContent { get; set; }
    public int FallbackRequests { get; private set; }
    public bool FailPrimary { get; set; }
    public bool RedirectPrimaryToEvilHost { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri.AbsoluteUri;
        if (string.Equals(uri, primaryUrl, StringComparison.OrdinalIgnoreCase))
        {
            if (RedirectPrimaryToEvilHost)
            {
                var evilRedirect = new HttpResponseMessage(HttpStatusCode.Found);
                evilRedirect.Headers.Location = new Uri(evilRedirectUrl);
                return Task.FromResult(evilRedirect);
            }

            if (FailPrimary)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = CreatePrimaryContent?.Invoke() ?? new ByteArrayContent(payload)
            });
        }

        if (string.Equals(uri, githubUrl, StringComparison.OrdinalIgnoreCase))
        {
            FallbackRequests++;
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri(redirectedAssetUrl);
            return Task.FromResult(redirect);
        }

        if (string.Equals(uri, redirectedAssetUrl, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(payload)
            });
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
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

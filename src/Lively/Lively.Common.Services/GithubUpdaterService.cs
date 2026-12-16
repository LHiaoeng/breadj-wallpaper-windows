using Lively.Common.Helpers;
using Lively.Models.Services;
using Newtonsoft.Json;
using Octokit;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Timer = System.Timers.Timer;

namespace Lively.Common.Services
{
    public sealed class GithubUpdaterService : IAppUpdaterService
    {
        private const int MaxRedirects = 5;

        private static readonly HashSet<string> AllowedDownloadHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "oss.breadj.com",
            "img.chromaart.lol",
            "github.com",
            "objects.githubusercontent.com",
            "release-assets.githubusercontent.com",
        };

        private static readonly HttpClient MetadataHttpClient = CreateMetadataHttpClient();

        // in milliseconds
        private readonly int fetchDelayError = 30 * 60 * 1000; // 30min
        private readonly int fetchDelayRepeat = 12 * 60 * 60 * 1000; // 12hr
        private readonly Timer retryTimer = new Timer();
        private readonly SemaphoreSlim checkLock = new SemaphoreSlim(1, 1);
        private readonly Func<Uri, CancellationToken, Task<string>> fetchTextAsync;
        private readonly Func<string, string, Task<Release>> fetchLatestRelease;
        private readonly Version currentVersionOverride;
        private static Architecture ProcessArch => RuntimeInformation.ProcessArchitecture;

        private volatile AppUpdaterEventArgs currentSnapshot = new AppUpdaterEventArgs(
            AppUpdateStatus.notchecked, new Version(0, 0, 0, 0), DateTime.MinValue, null, null);

        public AppUpdaterEventArgs LastCheckSnapshot => currentSnapshot;
        public AppUpdateStatus Status => currentSnapshot.UpdateStatus;
        public DateTime LastCheckTime => currentSnapshot.UpdateDate;
        public Version LastCheckVersion => currentSnapshot.UpdateVersion;
        public string LastCheckChangelog => currentSnapshot.Changelog;
        public Uri LastCheckUri => currentSnapshot.UpdateUri;
        public Uri LastCheckFallbackUri => currentSnapshot.FallbackUri;
        public string LastCheckFileName => currentSnapshot.FileName;
        public string LastCheckSha256 => currentSnapshot.Sha256;
        public long LastCheckFileSizeBytes => currentSnapshot.FileSizeBytes;

        public event EventHandler<AppUpdaterEventArgs> UpdateChecked;

        public GithubUpdaterService()
            : this(DefaultFetchTextAsync, GithubUtil.GetLatestRelease, null)
        {
        }

        public GithubUpdaterService(Func<string, string, Task<Release>> fetchLatestRelease, Version currentVersion)
            : this(null, fetchLatestRelease, currentVersion ?? throw new ArgumentNullException(nameof(currentVersion)))
        {
        }

        public GithubUpdaterService(
            Func<Uri, CancellationToken, Task<string>> fetchTextAsync,
            Func<string, string, Task<Release>> fetchLatestRelease,
            Version currentVersion)
        {
            this.fetchTextAsync = fetchTextAsync;
            this.fetchLatestRelease = fetchLatestRelease ?? throw new ArgumentNullException(nameof(fetchLatestRelease));
            this.currentVersionOverride = currentVersion;

            retryTimer.Elapsed += RetryTimer_Elapsed;
            // giving the retry delay is not reliable since it will reset if system sleeps/suspends.
            retryTimer.Interval = 5 * 60 * 1000;

            Debug.WriteLine("App Update checks are disabled for DEBUG and packaged builds.");
        }

        public static bool IsAllowedDownloadUri(Uri uri)
        {
            if (uri == null ||
                !uri.IsAbsoluteUri ||
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var host = uri.Host;
            if (string.IsNullOrEmpty(host))
                return false;

            if (AllowedDownloadHosts.Contains(host))
                return true;

            // Allow first-party BreadJ / ChromaArt subdomains (e.g. OSS and R2 custom download domains).
            if ((host.EndsWith(".breadj.com", StringComparison.OrdinalIgnoreCase) &&
                 host.Length > ".breadj.com".Length) ||
                (host.EndsWith(".chromaart.lol", StringComparison.OrdinalIgnoreCase) &&
                 host.Length > ".chromaart.lol".Length))
            {
                if (!host.StartsWith(".", StringComparison.Ordinal) && !host.Contains(".."))
                    return true;
            }

            return false;
        }

        public static bool IsValidSha256(string sha256)
        {
            if (string.IsNullOrWhiteSpace(sha256))
                return false;

            var trimmed = sha256.Trim();
            if (trimmed.Length != 64)
                return false;

            for (var i = 0; i < trimmed.Length; i++)
            {
                var ch = trimmed[i];
                var isHex = (ch >= '0' && ch <= '9') ||
                    (ch >= 'a' && ch <= 'f') ||
                    (ch >= 'A' && ch <= 'F');
                if (!isHex)
                    return false;
            }

            return true;
        }

        public static string ParseSha256ForFile(string sha256SumsContent, string expectedFileName)
        {
            if (string.IsNullOrWhiteSpace(sha256SumsContent) || string.IsNullOrWhiteSpace(expectedFileName))
                return null;

            using var reader = new StringReader(sha256SumsContent);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#", StringComparison.Ordinal))
                    continue;

                var firstSeparator = trimmed.IndexOfAny(new[] { ' ', '\t' });
                if (firstSeparator <= 0)
                    continue;

                var hash = trimmed.Substring(0, firstSeparator).Trim();
                var filePart = trimmed.Substring(firstSeparator).Trim().TrimStart('*');
                if (string.Equals(Path.GetFileName(filePart), expectedFileName, StringComparison.OrdinalIgnoreCase) &&
                    IsValidSha256(hash))
                {
                    return hash.ToLowerInvariant();
                }
            }

            return null;
        }

        public static async Task<string> ComputeFileSha256Async(string filePath, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentNullException(nameof(filePath));

            using var sha256 = SHA256.Create();
            using var stream = new FileStream(filePath, System.IO.FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            var buffer = new byte[81920];
            int bytesRead;
            while ((bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
            {
                sha256.TransformBlock(buffer, 0, bytesRead, null, 0);
            }

            sha256.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return BitConverter.ToString(sha256.Hash).Replace("-", string.Empty).ToLowerInvariant();
        }

        public static async Task<bool> VerifyFileSha256Async(string filePath, string expectedSha256, CancellationToken cancellationToken = default)
        {
            if (!IsValidSha256(expectedSha256) || string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return false;

            var actualSha256 = await ComputeFileSha256Async(filePath, cancellationToken).ConfigureAwait(false);
            return string.Equals(actualSha256, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Check for updates periodically.
        /// </summary>
        public void Start()
        {
            retryTimer.Start();
        }

        /// <summary>
        /// Stops periodic updates check.
        /// </summary>
        public void Stop()
        {
            if (retryTimer.Enabled)
            {
                retryTimer.Stop();
            }
        }

        private void RetryTimer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            var snapshot = LastCheckSnapshot;
            if ((DateTime.Now - snapshot.UpdateDate).TotalMilliseconds > (snapshot.UpdateStatus != AppUpdateStatus.error ? fetchDelayRepeat : fetchDelayError))
            {
                _ = CheckUpdate(0);
            }
        }

        public async Task<AppUpdateStatus> CheckUpdate(int fetchDelay)
        {
            // msix already has built-in updater Or skip on debugging.
            if (currentVersionOverride == null && (PackageUtil.IsRunningAsPackaged || BuildInfoUtil.IsDebugBuild()))
                return AppUpdateStatus.notchecked;

            if (fetchDelay > 0)
                await Task.Delay(fetchDelay).ConfigureAwait(false);

            AppUpdaterEventArgs snapshot;
            await checkLock.WaitAsync().ConfigureAwait(false);
            try
            {
                try
                {
                    var metadata = await GetLatestReleaseMetadataAsync(CancellationToken.None).ConfigureAwait(false);
                    int verCompare = currentVersionOverride == null
                        ? GithubUtil.CompareAssemblyVersion(metadata.Version)
                        : metadata.Version.CompareTo(currentVersionOverride);

                    var status = verCompare switch
                    {
                        > 0 => AppUpdateStatus.available,
                        < 0 => AppUpdateStatus.invalid,
                        _ => AppUpdateStatus.uptodate,
                    };
                    snapshot = new AppUpdaterEventArgs(
                        status,
                        metadata.Version,
                        DateTime.Now,
                        metadata.DownloadUri,
                        metadata.FileName,
                        metadata.Sha256,
                        metadata.FileSizeBytes,
                        metadata.FallbackDownloadUri,
                        metadata.Changelog);
                }
                catch (Exception e)
                {
                    Debug.WriteLine("Update fetch error:" + e.ToString());
                    snapshot = new AppUpdaterEventArgs(AppUpdateStatus.error, null, DateTime.Now, null, null);
                }

                currentSnapshot = snapshot;
            }
            finally
            {
                checkLock.Release();
            }

            UpdateChecked?.Invoke(this, snapshot);
            return snapshot.UpdateStatus;
        }

        public async Task<Version> GetLatestReleaseVersion()
        {
            var metadata = await GetLatestReleaseMetadataAsync(CancellationToken.None).ConfigureAwait(false);
            return metadata.Version;
        }

        private async Task<ReleaseUpdateMetadata> GetLatestReleaseMetadataAsync(CancellationToken cancellationToken)
        {
            if (ProcessArch != Architecture.X64)
                throw new PlatformNotSupportedException("The BreadJ Wallpaper installer is available for x64 only.");

            if (fetchTextAsync != null)
            {
                try
                {
                    return await GetLatestFromManifestAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("Release manifest update check failed, falling back to GitHub Releases: " + ex.Message);
                }
            }

            return await GetLatestFromGitHubAsync(cancellationToken).ConfigureAwait(false);
        }

        private async Task<ReleaseUpdateMetadata> GetLatestFromManifestAsync(CancellationToken cancellationToken)
        {
            var manifestUri = new Uri(Constants.ApplicationType.LatestUpdateManifestUrl);
            var json = await fetchTextAsync(manifestUri, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidDataException("Release manifest is empty.");

            var manifest = JsonConvert.DeserializeObject<ReleaseManifest>(json);
            if (manifest == null)
                throw new InvalidDataException("Release manifest could not be parsed.");

            if (!string.Equals(manifest.Architecture?.Trim(), "x64", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Unsupported or missing architecture '{manifest.Architecture}' in release manifest.");

            var version = ParseFourPartVersion(manifest.Version);
            var expectedFileName = $"BreadJWallpaper_{version}_x64.exe";
            if (!string.Equals(manifest.FileName?.Trim(), expectedFileName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Manifest fileName '{manifest.FileName}' does not match '{expectedFileName}'.");

            if (manifest.FileSizeBytes <= 0)
                throw new InvalidDataException("Manifest fileSizeBytes must be positive.");

            if (!IsValidSha256(manifest.Sha256))
                throw new InvalidDataException("Manifest sha256 is missing or invalid.");

            var rawPrimary = !string.IsNullOrWhiteSpace(manifest.PrimaryDownloadUrl)
                ? manifest.PrimaryDownloadUrl
                : manifest.OssDownloadUrl;
            var rawFallback = !string.IsNullOrWhiteSpace(manifest.FallbackDownloadUrl)
                ? manifest.FallbackDownloadUrl
                : manifest.GithubDownloadUrl;

            Uri primaryUri = null;
            Uri fallbackUri = null;
            if (!string.IsNullOrWhiteSpace(rawPrimary))
            {
                if (!Uri.TryCreate(rawPrimary, UriKind.Absolute, out primaryUri) ||
                    !IsAllowedDownloadUri(primaryUri))
                {
                    throw new InvalidDataException($"Manifest download URL '{rawPrimary}' is not in the allowed host list.");
                }

                if (!string.IsNullOrWhiteSpace(rawFallback) &&
                    Uri.TryCreate(rawFallback, UriKind.Absolute, out var parsedFallback) &&
                    IsAllowedDownloadUri(parsedFallback))
                {
                    fallbackUri = parsedFallback;
                }
            }

            return new ReleaseUpdateMetadata(
                version,
                expectedFileName,
                primaryUri,
                fallbackUri,
                manifest.Sha256.Trim().ToLowerInvariant(),
                manifest.FileSizeBytes,
                manifest.Changelog);
        }

        private async Task<ReleaseUpdateMetadata> GetLatestFromGitHubAsync(CancellationToken cancellationToken)
        {
            var gitRelease = await fetchLatestRelease(
                Constants.ApplicationType.RepositoryOwner,
                Constants.ApplicationType.RepositoryName).ConfigureAwait(false);
            if (gitRelease == null || gitRelease.Draft || gitRelease.Prerelease)
                throw new InvalidDataException("No stable BreadJ Wallpaper release was found.");

            Version version = GithubUtil.GetVersion(gitRelease);
            var fileName = $"BreadJWallpaper_{version}_x64.exe";
            var asset = gitRelease.Assets.SingleOrDefault(x =>
                string.Equals(x.Name, fileName, StringComparison.OrdinalIgnoreCase));

            if (asset == null || asset.Size <= 0 ||
                !Uri.TryCreate(asset.BrowserDownloadUrl, UriKind.Absolute, out var downloadUri) ||
                !IsAllowedDownloadUri(downloadUri))
            {
                throw new InvalidDataException($"Release {version} does not contain a valid {fileName} asset.");
            }

            string sha256 = null;
            var shaAsset = gitRelease.Assets.SingleOrDefault(x =>
                string.Equals(x.Name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase));
            if (shaAsset != null &&
                fetchTextAsync != null &&
                Uri.TryCreate(shaAsset.BrowserDownloadUrl, UriKind.Absolute, out var shaUri) &&
                IsAllowedDownloadUri(shaUri))
            {
                try
                {
                    var shaContent = await fetchTextAsync(shaUri, cancellationToken).ConfigureAwait(false);
                    sha256 = ParseSha256ForFile(shaContent, fileName);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("Failed to fetch GitHub SHA256SUMS.txt: " + ex.Message);
                }
            }

            return new ReleaseUpdateMetadata(
                version,
                fileName,
                downloadUri,
                null,
                sha256,
                asset.Size,
                gitRelease.Body);
        }

        private static Version ParseFourPartVersion(string rawVersion)
        {
            var normalized = rawVersion?.Trim().TrimStart('v', 'V');
            if (!Version.TryParse(normalized, out var version) || version.Revision < 0)
                throw new FormatException($"Release version '{rawVersion}' is not a four-part version.");

            return version;
        }

        private static HttpClient CreateMetadataHttpClient()
        {
            var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            {
                Timeout = TimeSpan.FromSeconds(10),
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("BreadJWallpaper-Updater/1.0");
            return client;
        }

        private static async Task<string> DefaultFetchTextAsync(Uri uri, CancellationToken cancellationToken)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(MetadataHttpClient.Timeout);
            return await FetchAllowedTextAsync(MetadataHttpClient, uri, timeout.Token).ConfigureAwait(false);
        }

        public static async Task<string> FetchAllowedTextAsync(HttpClient client, Uri initialUri, CancellationToken cancellationToken)
        {
            var currentUri = initialUri;
            for (var redirectCount = 0; redirectCount <= MaxRedirects; redirectCount++)
            {
                if (!IsAllowedDownloadUri(currentUri))
                    throw new InvalidOperationException($"Metadata URL '{currentUri}' is not in the allowed host list.");

                using var request = new HttpRequestMessage(HttpMethod.Get, currentUri);
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                var location = response.Headers.Location;
                if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && location != null)
                {
                    if (redirectCount == MaxRedirects)
                        break;

                    currentUri = location.IsAbsoluteUri ? location : new Uri(currentUri, location);
                    continue;
                }

                var finalUri = response.RequestMessage?.RequestUri;
                if (finalUri != null && !IsAllowedDownloadUri(finalUri))
                    throw new InvalidOperationException($"Redirected metadata URL '{finalUri}' is not in the allowed host list.");

                response.EnsureSuccessStatusCode();
                // ReadAsStringAsync has no cancellation-token overload on .NET Framework.
                using var cancellation = cancellationToken.Register(response.Dispose);
                return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }

            throw new IOException("Too many redirects while fetching update metadata.");
        }

        private sealed class ReleaseManifest
        {
            [JsonProperty("version")]
            public string Version { get; set; }

            [JsonProperty("architecture")]
            public string Architecture { get; set; }

            [JsonProperty("fileName")]
            public string FileName { get; set; }

            [JsonProperty("fileSizeBytes")]
            public long FileSizeBytes { get; set; }

            [JsonProperty("sha256")]
            public string Sha256 { get; set; }

            [JsonProperty("primaryDownloadUrl")]
            public string PrimaryDownloadUrl { get; set; }

            [JsonProperty("fallbackDownloadUrl")]
            public string FallbackDownloadUrl { get; set; }

            [JsonProperty("ossDownloadUrl")]
            public string OssDownloadUrl { get; set; }

            [JsonProperty("githubDownloadUrl")]
            public string GithubDownloadUrl { get; set; }

            [JsonProperty("changelog")]
            public string Changelog { get; set; }
        }

        private sealed class ReleaseUpdateMetadata
        {
            public ReleaseUpdateMetadata(
                Version version,
                string fileName,
                Uri downloadUri,
                Uri fallbackDownloadUri,
                string sha256,
                long fileSizeBytes,
                string changelog)
            {
                Version = version;
                FileName = fileName;
                DownloadUri = downloadUri;
                FallbackDownloadUri = fallbackDownloadUri;
                Sha256 = sha256;
                FileSizeBytes = fileSizeBytes;
                Changelog = changelog;
            }

            public Version Version { get; }
            public string FileName { get; }
            public Uri DownloadUri { get; }
            public Uri FallbackDownloadUri { get; }
            public string Sha256 { get; }
            public long FileSizeBytes { get; }
            public string Changelog { get; }
        }
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Services
{
    public sealed class AppUpdateDownloadService
    {
        public const string HttpClientName = "AppUpdater";
        private const int MaxRedirects = 5;
        private readonly IHttpClientFactory httpClientFactory;

        public AppUpdateDownloadService(IHttpClientFactory httpClientFactory)
        {
            this.httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
        }

        public async Task<string> DownloadAndVerifyAsync(
            Uri primaryUri,
            Uri fallbackUri,
            string destinationDirectory,
            string fileName,
            string expectedSha256,
            IProgress<(double downloadedMb, double totalMb)> progress,
            CancellationToken cancellationToken)
        {
            if (primaryUri == null)
                throw new ArgumentNullException(nameof(primaryUri));
            if (string.IsNullOrWhiteSpace(destinationDirectory))
                throw new ArgumentNullException(nameof(destinationDirectory));
            if (string.IsNullOrWhiteSpace(fileName))
                throw new ArgumentNullException(nameof(fileName));
            if (!GithubUpdaterService.IsValidSha256(expectedSha256))
                throw new InvalidDataException("A valid SHA-256 checksum is required before downloading an update.");

            var safeFileName = Path.GetFileName(fileName.Trim());
            if (string.IsNullOrWhiteSpace(safeFileName) || !string.Equals(safeFileName, fileName.Trim(), StringComparison.Ordinal))
                throw new InvalidDataException($"Invalid installer file name '{fileName}'.");

            if (!GithubUpdaterService.IsAllowedDownloadUri(primaryUri))
                throw new InvalidOperationException($"Download URL '{primaryUri}' is not in the allowed host list.");

            Directory.CreateDirectory(destinationDirectory);
            var finalPath = Path.Combine(destinationDirectory, safeFileName);
            var partPath = finalPath + ".part";
            CleanupStaleUpdateArtifacts(destinationDirectory, safeFileName);

            // Reuse an already-downloaded file if its SHA-256 already matches.
            if (File.Exists(finalPath) &&
                await GithubUpdaterService.VerifyFileSha256Async(finalPath, expectedSha256, cancellationToken).ConfigureAwait(false))
            {
                var lengthMb = new FileInfo(finalPath).Length / 1024d / 1024d;
                progress?.Report((lengthMb, lengthMb));
                return finalPath;
            }

            Exception primaryError = null;
            try
            {
                await DownloadSingleAndVerifyAsync(primaryUri, partPath, finalPath, expectedSha256, progress, cancellationToken).ConfigureAwait(false);
                return finalPath;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException("The update download was canceled.", ex, cancellationToken);
            }
            catch (Exception ex)
            {
                primaryError = ex;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (fallbackUri != null &&
                !Uri.Equals(primaryUri, fallbackUri) &&
                GithubUpdaterService.IsAllowedDownloadUri(fallbackUri))
            {
                progress?.Report((0d, -1d));
                await DownloadSingleAndVerifyAsync(fallbackUri, partPath, finalPath, expectedSha256, progress, cancellationToken).ConfigureAwait(false);
                return finalPath;
            }

            throw primaryError;
        }

        private async Task DownloadSingleAndVerifyAsync(
            Uri uri,
            string partPath,
            string finalPath,
            string expectedSha256,
            IProgress<(double downloadedMb, double totalMb)> progress,
            CancellationToken cancellationToken)
        {
            TryDelete(partPath);
            try
            {
                using var response = await SendWithAllowedRedirectsAsync(uri, cancellationToken).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();

                long totalBytes = response.Content.Headers.ContentLength ?? -1;
                long totalRead = 0;
                using (var responseStream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var fileStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    var buffer = new byte[81920];
                    var progressTimer = Stopwatch.StartNew();
                    var reportedAny = false;
                    int read;
                    while ((read = await responseStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        await fileStream.WriteAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
                        totalRead += read;
                        if (progress != null && (!reportedAny || progressTimer.ElapsedMilliseconds >= 80))
                        {
                            var downloadedMb = totalRead / 1024d / 1024d;
                            var totalMb = totalBytes < 0 ? -1d : totalBytes / 1024d / 1024d;
                            progress.Report((downloadedMb, totalMb));
                            reportedAny = true;
                            progressTimer.Restart();
                        }
                    }
                }

                if (totalBytes >= 0 && totalRead != totalBytes)
                    throw new IOException($"Incomplete download: received {totalRead} of {totalBytes} bytes.");

                var finalMb = totalRead / 1024d / 1024d;
                progress?.Report((finalMb, finalMb));

                var verified = await GithubUpdaterService.VerifyFileSha256Async(partPath, expectedSha256, cancellationToken).ConfigureAwait(false);
                if (!verified)
                    throw new InvalidDataException("SHA-256 verification failed for the downloaded installer.");

                cancellationToken.ThrowIfCancellationRequested();
                TryDelete(finalPath);
                File.Move(partPath, finalPath);
            }
            catch (Exception ex)
            {
                TryDelete(partPath);
                if (cancellationToken.IsCancellationRequested && !(ex is OperationCanceledException))
                    throw new OperationCanceledException("The update download was canceled.", ex, cancellationToken);

                throw;
            }
        }

        private async Task<HttpResponseMessage> SendWithAllowedRedirectsAsync(Uri initialUri, CancellationToken cancellationToken)
        {
            var currentUri = initialUri;
            var client = httpClientFactory.CreateClient(HttpClientName);

            for (var redirectCount = 0; redirectCount <= MaxRedirects; redirectCount++)
            {
                if (!GithubUpdaterService.IsAllowedDownloadUri(currentUri))
                    throw new InvalidOperationException($"Download URL '{currentUri}' is not in the allowed host list.");

                using var request = new HttpRequestMessage(HttpMethod.Get, currentUri);
                var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

                if (IsRedirectStatusCode(response.StatusCode) && response.Headers.Location != null)
                {
                    var nextUri = response.Headers.Location.IsAbsoluteUri
                        ? response.Headers.Location
                        : new Uri(currentUri, response.Headers.Location);
                    response.Dispose();

                    if (redirectCount == MaxRedirects)
                        throw new IOException("Too many redirects while downloading update.");

                    currentUri = nextUri;
                    continue;
                }

                // Also validate final RequestUri in case the underlying HttpClientHandler followed redirects automatically.
                var finalRequestUri = response.RequestMessage?.RequestUri;
                if (finalRequestUri != null && !GithubUpdaterService.IsAllowedDownloadUri(finalRequestUri))
                {
                    response.Dispose();
                    throw new InvalidOperationException($"Redirected download URL '{finalRequestUri}' is not in the allowed host list.");
                }

                return response;
            }

            throw new IOException("Too many redirects while downloading update.");
        }

        private static bool IsRedirectStatusCode(HttpStatusCode statusCode)
        {
            var code = (int)statusCode;
            return code == 301 || code == 302 || code == 303 || code == 307 || code == 308;
        }

        private static void CleanupStaleUpdateArtifacts(string destinationDirectory, string currentFileName)
        {
            try
            {
                if (!Directory.Exists(destinationDirectory) || !IsSafeCleanupDirectory(destinationDirectory))
                    return;

                var currentPartName = currentFileName + ".part";
                foreach (var entry in Directory.EnumerateFileSystemEntries(destinationDirectory))
                {
                    var name = Path.GetFileName(entry);
                    if (string.Equals(name, currentFileName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, currentPartName, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    try
                    {
                        var attr = File.GetAttributes(entry);
                        if ((attr & FileAttributes.ReparsePoint) != 0)
                            continue;

                        if ((attr & FileAttributes.Directory) == FileAttributes.Directory)
                            Directory.Delete(entry, recursive: true);
                        else
                            File.Delete(entry);
                    }
                    catch
                    {
                        // Ignore files or directories that are locked or in use.
                    }
                }
            }
            catch
            {
                // Best effort cleanup.
            }
        }

        private static bool IsSafeCleanupDirectory(string destinationDirectory)
        {
            static string Normalize(string path) =>
                Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            var fullPath = Path.GetFullPath(destinationDirectory);
            var normalized = Normalize(fullPath);
            var protectedPaths = new[]
            {
                Path.GetPathRoot(fullPath),
                Path.GetTempPath(),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Constants.CommonPaths.AppDataDir,
                Constants.CommonPaths.TempDir,
            };
            foreach (var path in protectedPaths)
            {
                if (!string.IsNullOrEmpty(path) && string.Equals(normalized, Normalize(path), StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            // A junction anywhere in the destination path can redirect cleanup outside the update directory.
            for (var directory = new DirectoryInfo(fullPath); directory != null; directory = directory.Parent)
            {
                if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                    return false;
            }

            return true;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Best effort cleanup.
            }
        }
    }
}

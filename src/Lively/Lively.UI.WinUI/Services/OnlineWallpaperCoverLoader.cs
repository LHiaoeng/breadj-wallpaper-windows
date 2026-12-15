using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.UI.WinUI.Services
{
    public sealed class OnlineWallpaperCoverLoader
    {
        public const string HttpClientName = "WallpaperCover";

        private const int MaxConcurrentDownloads = 12;
        private const int MaxCoverBytes = 25 * 1024 * 1024;
        private const int DecodeWidth = 680;
        private const int MaxCachedFiles = 300;
        private const int TargetCachedFilesAfterPrune = 200;
        private const int PruneWriteInterval = 20;
        private static readonly TimeSpan PerCandidateTimeout = TimeSpan.FromSeconds(8);

        private readonly HttpClient httpClient;
        private readonly string cacheDirectory;
        private readonly SemaphoreSlim downloadGate = new(MaxConcurrentDownloads, MaxConcurrentDownloads);
        private int pruneInProgress;
        private int writesSinceLastPrune;

        public OnlineWallpaperCoverLoader(IHttpClientFactory httpClientFactory)
        {
            httpClient = httpClientFactory.CreateClient(HttpClientName);
            cacheDirectory = Path.Combine(Path.GetTempPath(), "Lively Wallpaper", "cover-cache");
        }

        public async Task<(BitmapImage Bitmap, bool FromCache)> LoadCoverAsync(
            IReadOnlyList<Uri> candidates,
            CancellationToken cancellationToken)
        {
            if (candidates == null || candidates.Count == 0 || cancellationToken.IsCancellationRequested)
                return (null, false);

            var snapshot = candidates.ToArray();

            // Fast path: check disk cache across all candidates before hitting the network.
            for (var i = 0; i < snapshot.Length; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                    return (null, false);

                var uri = snapshot[i];
                var cachedBytes = await TryReadCacheFileAsync(uri, cancellationToken);
                if (cachedBytes == null || cachedBytes.Length == 0)
                    continue;

                var bitmap = await TryDecodeBitmapAsync(cachedBytes, cancellationToken);
                if (bitmap != null)
                    return (bitmap, true);

                if (cancellationToken.IsCancellationRequested)
                    return (null, false);

                TryDeleteCacheFile(uri);
            }

            // Network path: bounded concurrency + per-candidate short timeout + immediate cancellation.
            for (var i = 0; i < snapshot.Length; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                    return (null, false);

                var uri = snapshot[i];
                var bytes = await DownloadBytesAsync(uri, cancellationToken);
                if (cancellationToken.IsCancellationRequested)
                    return (null, false);

                if (bytes == null || bytes.Length == 0)
                    continue;

                var bitmap = await TryDecodeBitmapAsync(bytes, cancellationToken);
                if (cancellationToken.IsCancellationRequested)
                    return (null, false);

                if (bitmap != null)
                {
                    _ = Task.Run(() => WriteCacheFileBestEffort(uri, bytes));
                    SchedulePruneIfNeeded();
                    return (bitmap, false);
                }
            }

            return (null, false);
        }

        private async Task<byte[]> DownloadBytesAsync(Uri uri, CancellationToken cancellationToken)
        {
            var acquired = false;
            try
            {
                await downloadGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                acquired = true;

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(PerCandidateTimeout);

                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                using var response = await httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                    .ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                    return null;

                var contentLength = response.Content.Headers.ContentLength;
                if (contentLength.HasValue && contentLength.Value > MaxCoverBytes)
                    return null;

                var initialCapacity = contentLength.HasValue && contentLength.Value > 0 && contentLength.Value <= MaxCoverBytes
                    ? (int)contentLength.Value
                    : 32 * 1024;

                using var responseStream = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
                using var bufferStream = new MemoryStream(initialCapacity);
                var buffer = new byte[16 * 1024];
                var totalRead = 0;

                while (true)
                {
                    var read = await responseStream.ReadAsync(buffer, 0, buffer.Length, timeoutCts.Token).ConfigureAwait(false);
                    if (read == 0)
                        break;

                    totalRead += read;
                    if (totalRead > MaxCoverBytes)
                        return null;

                    bufferStream.Write(buffer, 0, read);
                }

                return totalRead > 0 ? bufferStream.ToArray() : null;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (acquired)
                    downloadGate.Release();
            }
        }

        private static async Task<BitmapImage> TryDecodeBitmapAsync(byte[] bytes, CancellationToken cancellationToken)
        {
            try
            {
                using var ms = new MemoryStream(bytes, writable: false);
                using var ras = ms.AsRandomAccessStream();
                var bitmap = new BitmapImage
                {
                    DecodePixelWidth = DecodeWidth,
                    DecodePixelType = DecodePixelType.Physical
                };
                await bitmap.SetSourceAsync(ras).AsTask(cancellationToken);
                return bitmap.PixelWidth > 0 ? bitmap : null;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch
            {
                return null;
            }
        }

        private Task<byte[]> TryReadCacheFileAsync(Uri uri, CancellationToken cancellationToken)
        {
            var path = GetCacheFilePath(uri);
            return Task.Run(() =>
            {
                try
                {
                    if (cancellationToken.IsCancellationRequested || !File.Exists(path))
                        return null;

                    var info = new FileInfo(path);
                    if (info.Length <= 0 || info.Length > MaxCoverBytes)
                        return null;

                    return File.ReadAllBytes(path);
                }
                catch
                {
                    return null;
                }
            }, cancellationToken);
        }

        private void WriteCacheFileBestEffort(Uri uri, byte[] bytes)
        {
            var path = GetCacheFilePath(uri);
            var tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(cacheDirectory);
                File.WriteAllBytes(tempPath, bytes);
                File.Move(tempPath, path, overwrite: true);
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                        File.Delete(tempPath);
                }
                catch
                {
                }
            }
        }

        private void TryDeleteCacheFile(Uri uri)
        {
            var path = GetCacheFilePath(uri);
            _ = Task.Run(() =>
            {
                try
                {
                    if (File.Exists(path))
                        File.Delete(path);
                }
                catch
                {
                }
            });
        }

        private void SchedulePruneIfNeeded()
        {
            var writes = Interlocked.Increment(ref writesSinceLastPrune);
            if (writes > 1 && writes < PruneWriteInterval)
                return;

            if (Interlocked.CompareExchange(ref pruneInProgress, 1, 0) != 0)
                return;

            Interlocked.Exchange(ref writesSinceLastPrune, 0);
            _ = Task.Run(() =>
            {
                try
                {
                    if (!Directory.Exists(cacheDirectory))
                        return;

                    var files = new DirectoryInfo(cacheDirectory)
                        .EnumerateFiles("*.img")
                        .OrderBy(f => f.LastWriteTimeUtc)
                        .ToList();

                    if (files.Count <= MaxCachedFiles)
                        return;

                    var removeCount = files.Count - TargetCachedFilesAfterPrune;
                    for (var i = 0; i < removeCount; i++)
                    {
                        try
                        {
                            files[i].Delete();
                        }
                        catch
                        {
                        }
                    }
                }
                catch
                {
                }
                finally
                {
                    Interlocked.Exchange(ref pruneInProgress, 0);
                }
            });
        }

        private string GetCacheFilePath(Uri uri)
        {
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri)));
            return Path.Combine(cacheDirectory, hash + ".img");
        }
    }
}

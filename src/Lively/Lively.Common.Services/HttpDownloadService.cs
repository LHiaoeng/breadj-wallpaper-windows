using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Services
{
    public class HttpDownloadService : IDownloadService
    {
        private readonly IHttpClientFactory httpClientFactory;

        public HttpDownloadService(IHttpClientFactory httpClientFactory)
        {
            this.httpClientFactory = httpClientFactory;
        }

        public Task DownloadFile(Uri url, string filePath, IProgress<(double downloaded, double total)> progress, CancellationToken cancellationToken)
        {
            return DownloadFileAsync(url, filePath, progress, cancellationToken, null, null);
        }

        public Task DownloadFile(Uri url, string filePath, IProgress<(double downloaded, double total)> progress,
            CancellationToken cancellationToken, Action<string> responseContentType)
        {
            return DownloadFileAsync(url, filePath, progress, cancellationToken, responseContentType, "WallpaperMedia");
        }

        private async Task DownloadFileAsync(Uri url, string filePath, IProgress<(double downloaded, double total)> progress,
            CancellationToken cancellationToken, Action<string> responseContentType, string clientName)
        {
            try
            {
                var directory = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                using var stream = File.Create(filePath);
                await CopyResponseToStreamAsync(url, stream, cancellationToken, clientName, responseContentType, (downloadedBytes, totalBytes) =>
                {
                    var downloadedInMB = ByteToMegabyte(downloadedBytes);
                    var totalInMB = totalBytes < 0 ? -1 : ByteToMegabyte(totalBytes);
                    progress?.Report((downloadedInMB, totalInMB));
                });
            }
            catch (OperationCanceledException)
            {
                TryDelete(filePath);
                throw;
            }
            catch (Exception)
            {
                TryDelete(filePath);
                throw;
            }
        }

        public async Task DownloadFile(Uri url, string filePath)
        {
            await DownloadFile(url, filePath, progress: null, cancellationToken: CancellationToken.None);
        }

        private static void TryDelete(string filePath)
        {
            try
            {
                File.Delete(filePath);
            }
            catch { /* The caller will retry or report the original failure. */ }
        }

        /// <summary>
        /// Downloads a file from the specified Uri into the specified stream
        /// </summary>
        /// <param name="cancellationToken">An optional CancellationToken that can be used to cancel the in-progress download.</param>
        /// <param name="progressCallback">If not null, will be called as the download progress. The first parameter will be the number of bytes downloaded so far, and the second the total size of the expected file after download.</param>
        /// <returns>A task that is completed once the download is complete.</returns>
        private async Task CopyResponseToStreamAsync(Uri uri, Stream toStream, CancellationToken cancellationToken,
            string clientName, Action<string> responseContentType, Action<long, long> progressCallback)
        {
            if (uri == null)
                throw new ArgumentNullException(nameof(uri));
            if (toStream == null)
                throw new ArgumentNullException(nameof(toStream));

            using var client = string.IsNullOrEmpty(clientName) ? httpClientFactory.CreateClient() : httpClientFactory.CreateClient(clientName);
            using HttpResponseMessage response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            responseContentType?.Invoke(response.Content.Headers.ContentType?.MediaType);

            long length = response.Content.Headers.ContentLength ?? -1;
            using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            byte[] buffer = new byte[81920];
            int read;
            long totalRead = 0;
            while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await toStream.WriteAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
                totalRead += read;
                progressCallback?.Invoke(totalRead, length);
            }

            if (length >= 0 && totalRead != length)
                throw new IOException($"The response ended after {totalRead} of {length} bytes.");
        }

        static double ByteToMegabyte(double bytes)
        {
            return bytes / 1024f / 1024f;
        }
    }
}

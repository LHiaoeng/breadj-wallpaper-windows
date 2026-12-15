using Google.Protobuf.WellKnownTypes;
using GrpcDotNetNamedPipes;
using Lively.Common;
using Lively.Grpc.Common.Proto.Update;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.Services;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    public class AppUpdaterClient : IAppUpdaterClient
    {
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

        private readonly UpdateService.UpdateServiceClient client;
        private readonly SemaphoreSlim updateCheckedLock = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource cancellationTokenUpdateChecked;
        private readonly Task updateCheckedChangedTask;
        private bool disposedValue;

        public AppUpdaterClient()
        {
            client = new UpdateService.UpdateServiceClient(new NamedPipeChannel(".", Constants.SingleInstance.GrpcPipeServerName));

            Task.Run(async () =>
            {
                await UpdateStatusRefresh().ConfigureAwait(false);
            }).Wait();

            cancellationTokenUpdateChecked = new CancellationTokenSource();
            updateCheckedChangedTask = Task.Run(() => SubscribeUpdateCheckedStream(cancellationTokenUpdateChecked.Token));
        }

        public async Task CheckUpdate()
        {
            await client.CheckUpdateAsync(new Empty());
        }

        private async Task<AppUpdaterEventArgs> UpdateStatusRefresh()
        {
            var resp = await client.GetUpdateStatusAsync(new Empty());
            var status = (AppUpdateStatus)((int)resp.Status);
            var checkTime = resp.Time.ToDateTime().ToLocalTime();
            var changelog = resp.Changelog;
            var fileName = string.IsNullOrEmpty(resp.FileName) ? null : resp.FileName;
            var sha256 = string.IsNullOrEmpty(resp.Sha256) ? null : resp.Sha256;
            var fileSizeBytes = Math.Max(resp.FileSizeBytes, 0);
            Version.TryParse(resp.Version, out var version);
            Uri.TryCreate(resp.Url, UriKind.Absolute, out var uri);
            Uri.TryCreate(resp.FallbackUrl, UriKind.Absolute, out var fallbackUri);

            var snapshot = new AppUpdaterEventArgs(status, version, checkTime, uri, fileName, sha256, fileSizeBytes, fallbackUri, changelog);
            currentSnapshot = snapshot;
            return snapshot;
        }

        private async Task SubscribeUpdateCheckedStream(CancellationToken token)
        {
            try
            {
                using var call = client.SubscribeUpdateChecked(new Empty());
                while (await call.ResponseStream.MoveNext(token))
                {
                    await updateCheckedLock.WaitAsync();
                    try
                    {
                        var snapshot = await UpdateStatusRefresh();
                        UpdateChecked?.Invoke(this, snapshot);
                    }
                    finally
                    {
                        updateCheckedLock.Release();
                    }
                }
            }
            catch (Exception e)
            {
                Console.WriteLine(e.ToString());
            }
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!disposedValue)
            {
                if (disposing)
                {
                    cancellationTokenUpdateChecked?.Cancel();
                    updateCheckedChangedTask?.Wait();
                }

                disposedValue = true;
            }
        }

        public void Dispose()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }
}

using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Lively.Common;
using Lively.Common.Services;
using Lively.Grpc.Common.Proto.Update;
using Lively.Models.Services;
using System;
using System.Threading.Tasks;

namespace Lively.RPC
{
    internal class AppUpdateServer : UpdateService.UpdateServiceBase
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly IAppUpdaterService updater;

        public AppUpdateServer(IAppUpdaterService updater)
        {
            this.updater = updater;
        }

        public override async Task<Empty> CheckUpdate(Empty _, ServerCallContext context)
        {
            await updater.CheckUpdate(0);
            return await Task.FromResult(new Empty());
        }

        public override async Task<GetLatestReleaseResponse> GetLatestRelease(GetLatestReleaseRequest request, ServerCallContext context)
        {
            try
            {
                var setupVersion = await updater.GetLatestReleaseVersion();
                var snapshot = updater.LastCheckSnapshot;
                var matchingRelease = setupVersion == snapshot.UpdateVersion;

                return await Task.FromResult(new GetLatestReleaseResponse()
                {
                    Url = (matchingRelease ? snapshot.UpdateUri?.OriginalString : null) ?? Constants.ApplicationType.DownloadPageUrl,
                    FileName = (matchingRelease ? snapshot.FileName : null) ?? string.Empty,
                    Version = setupVersion?.ToString() ?? string.Empty
                });
            }
            catch (Exception ex)
            {
                throw new RpcException(new Status(StatusCode.Internal, $"Update lookup failed: {ex.Message}"));
            }
        }

        // Keep the RPC for older UI builds; updates are downloaded and verified by the UI updater flow.
        public override Task<Empty> StartUpdate(Empty _, ServerCallContext context) => Task.FromResult(new Empty());

        // Keep the RPC for older UI builds; release-channel switching is disabled.
        public override Task<Empty> SwitchReleaseChannel(SwitchReleaseChannelRequest request, ServerCallContext context) => Task.FromResult(new Empty());

        public override Task<UpdateResponse> GetUpdateStatus(Empty _, ServerCallContext context)
        {
            var snapshot = updater.LastCheckSnapshot;
            return Task.FromResult(new UpdateResponse()
            {
                Status = (UpdateStatus)((int)snapshot.UpdateStatus),
                Changelog = snapshot.Changelog ?? string.Empty,
                Url = snapshot.UpdateUri?.OriginalString ?? string.Empty,
                FileName = snapshot.FileName ?? string.Empty,
                Version = snapshot.UpdateVersion?.ToString() ?? string.Empty,
                Time = Timestamp.FromDateTime(snapshot.UpdateDate.ToUniversalTime()),
                Sha256 = snapshot.Sha256 ?? string.Empty,
                FileSizeBytes = snapshot.FileSizeBytes,
                FallbackUrl = snapshot.FallbackUri?.OriginalString ?? string.Empty,
            });
        }

        public override async Task SubscribeUpdateChecked(Empty _, IServerStreamWriter<Empty> responseStream, ServerCallContext context)
        {
            try
            {
                while (!context.CancellationToken.IsCancellationRequested)
                {
                    var tcs = new TaskCompletionSource<bool>();
                    updater.UpdateChecked += Updater_UpdateChecked;
                    void Updater_UpdateChecked(object sender, AppUpdaterEventArgs e)
                    {
                        updater.UpdateChecked -= Updater_UpdateChecked;
                        tcs.TrySetResult(true);
                    }
                    using var item = context.CancellationToken.Register(() => { tcs.TrySetResult(false); });
                    await tcs.Task;

                    if (context.CancellationToken.IsCancellationRequested)
                    {
                        updater.UpdateChecked -= Updater_UpdateChecked;
                        break;
                    }

                    await responseStream.WriteAsync(new Empty());
                }
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }
        }
    }
}

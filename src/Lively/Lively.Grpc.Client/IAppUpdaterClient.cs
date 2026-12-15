using Lively.Models.Services;
using System;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    public interface IAppUpdaterClient : IDisposable
    {
        AppUpdaterEventArgs LastCheckSnapshot { get; }
        string LastCheckChangelog { get; }
        DateTime LastCheckTime { get; }
        Uri LastCheckUri { get; }
        Uri LastCheckFallbackUri { get; }
        string LastCheckFileName { get; }
        string LastCheckSha256 { get; }
        long LastCheckFileSizeBytes { get; }
        Version LastCheckVersion { get; }
        AppUpdateStatus Status { get; }

        event EventHandler<AppUpdaterEventArgs> UpdateChecked;

        Task CheckUpdate();
    }
}

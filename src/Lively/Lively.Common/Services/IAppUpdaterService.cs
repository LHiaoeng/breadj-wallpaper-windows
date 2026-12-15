using Lively.Models.Services;
using System;
using System.Threading.Tasks;

namespace Lively.Common.Services
{
    public interface IAppUpdaterService
    {
        AppUpdaterEventArgs LastCheckSnapshot { get; }
        DateTime LastCheckTime { get; }
        Uri LastCheckUri { get; }
        Uri LastCheckFallbackUri { get; }
        string LastCheckFileName { get; }
        string LastCheckSha256 { get; }
        long LastCheckFileSizeBytes { get; }
        string LastCheckChangelog { get; }
        Version LastCheckVersion { get; }
        AppUpdateStatus Status { get; }

        event EventHandler<AppUpdaterEventArgs> UpdateChecked;

        Task<AppUpdateStatus> CheckUpdate(int fetchDelay);
        Task<Version> GetLatestReleaseVersion();
        void Start();
        void Stop();
    }
}

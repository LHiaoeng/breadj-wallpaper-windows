using Lively.Common.Helpers;
using Lively.Models.Services;
using Octokit;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Timer = System.Timers.Timer;

namespace Lively.Common.Services
{
    public sealed class GithubUpdaterService : IAppUpdaterService
    {
        //in milliseconds
        private readonly int fetchDelayError = 30 * 60 * 1000; //30min
        private readonly int fetchDelayRepeat = 12 * 60 * 60 * 1000; //12hr
        private readonly Timer retryTimer = new Timer();
        private readonly Func<string, string, Task<Release>> fetchLatestRelease = GithubUtil.GetLatestRelease;
        private readonly Version currentVersionOverride;
        private static Architecture ProcessArch => RuntimeInformation.ProcessArchitecture;

        //public
        public AppUpdateStatus Status { get; private set; } = AppUpdateStatus.notchecked;
        public DateTime LastCheckTime { get; private set; } = DateTime.MinValue;
        public Version LastCheckVersion { get; private set; } = new Version(0, 0, 0, 0);
        public string LastCheckChangelog { get; private set; }
        public Uri LastCheckUri { get; private set; }
        public string LastCheckFileName { get; private set; }

        public event EventHandler<AppUpdaterEventArgs> UpdateChecked;

        public GithubUpdaterService()
        {
            retryTimer.Elapsed += RetryTimer_Elapsed;
            //giving the retry delay is not reliable since it will reset if system sleeps/suspends.
            retryTimer.Interval = 5 * 60 * 1000;

            Debug.WriteLine("App Update checks are disabled for DEBUG and packaged builds.");
        }

        public GithubUpdaterService(Func<string, string, Task<Release>> fetchLatestRelease, Version currentVersion)
            : this()
        {
            this.fetchLatestRelease = fetchLatestRelease ?? throw new ArgumentNullException(nameof(fetchLatestRelease));
            currentVersionOverride = currentVersion ?? throw new ArgumentNullException(nameof(currentVersion));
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
            if ((DateTime.Now - LastCheckTime).TotalMilliseconds > (Status != AppUpdateStatus.error ? fetchDelayRepeat : fetchDelayError))
            {
                _ = CheckUpdate(0);
            }
        }

        public async Task<AppUpdateStatus> CheckUpdate(int fetchDelay)
        {
            // msix already has built-in updater Or skip on debugging.
            if (currentVersionOverride == null && (PackageUtil.IsRunningAsPackaged || BuildInfoUtil.IsDebugBuild()))
                return AppUpdateStatus.notchecked;

            try
            {
                await Task.Delay(fetchDelay);
                var setupVersion = await GetLatestReleaseVersion();
                int verCompare = currentVersionOverride == null
                    ? GithubUtil.CompareAssemblyVersion(setupVersion)
                    : setupVersion.CompareTo(currentVersionOverride);
                if (verCompare > 0)
                {
                    //update available.
                    Status = AppUpdateStatus.available;
                }
                else if (verCompare < 0)
                {
                    //beta release.
                    Status = AppUpdateStatus.invalid;
                }
                else
                {
                    //up-to-date.
                    Status = AppUpdateStatus.uptodate;
                }
                LastCheckUri = new Uri(Constants.ApplicationType.ReleasePageUrl);
                LastCheckVersion = setupVersion;
                LastCheckFileName = null;
            }
            catch (Exception e)
            {
                Debug.WriteLine("Update fetch error:" + e.ToString());
                Status = AppUpdateStatus.error;
                LastCheckVersion = null;
                LastCheckUri = null;
                LastCheckFileName = null;
            }
            LastCheckTime = DateTime.Now;

            UpdateChecked?.Invoke(this,
                new AppUpdaterEventArgs(Status,
                    LastCheckVersion,
                    LastCheckTime,
                    LastCheckUri,
                    LastCheckFileName));
            return Status;
        }

        public async Task<Version> GetLatestReleaseVersion()
        {
            if (ProcessArch != Architecture.X64)
                throw new PlatformNotSupportedException("The BreadJ Wallpaper installer is available for x64 only.");

            var gitRelease = await fetchLatestRelease(
                Constants.ApplicationType.RepositoryOwner,
                Constants.ApplicationType.RepositoryName);
            if (gitRelease == null || gitRelease.Draft || gitRelease.Prerelease)
                throw new InvalidDataException("No stable BreadJ Wallpaper release was found.");

            Version version = GithubUtil.GetVersion(gitRelease);
            var fileName = $"BreadJWallpaper_{version}_x64.exe";
            var asset = gitRelease.Assets.SingleOrDefault(x =>
                string.Equals(x.Name, fileName, StringComparison.OrdinalIgnoreCase));

            if (asset == null || asset.Size <= 0 ||
                !Uri.TryCreate(asset.BrowserDownloadUrl, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps || uri.Host != "github.com")
                throw new InvalidDataException($"Release {version} does not contain {fileName}.");

            return version;
        }
    }
}

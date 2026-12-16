using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common;
using Lively.Common.Helpers;
using Lively.Common.Services;
using Lively.Grpc.Client;
using Lively.Models;
using Lively.Models.Services;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.UI.Shared.ViewModels
{
    public partial class AppUpdateViewModel : ObservableObject
    {
        private const string StoreUpdatesUri = "ms-windows-store://downloadsandupdates";

        private readonly IResourceService i18n;
        private readonly IAppUpdaterClient appUpdater;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IUserSettingsClient userSettings;
        private readonly ICommandsClient commands;
        private readonly AppUpdateDownloadService updateDownloadService;
        private readonly IDispatcherService dispatcher;
        private CancellationTokenSource downloadCts;

        public AppUpdateViewModel(
            IAppUpdaterClient appUpdater,
            IDesktopCoreClient desktopCore,
            IUserSettingsClient userSettings,
            ICommandsClient commands,
            AppUpdateDownloadService updateDownloadService,
            IDispatcherService dispatcher,
            IResourceService i18n)
        {
            this.appUpdater = appUpdater;
            this.desktopCore = desktopCore;
            this.userSettings = userSettings;
            this.commands = commands;
            this.updateDownloadService = updateDownloadService;
            this.dispatcher = dispatcher;
            this.i18n = i18n;

            var snapshot = appUpdater.LastCheckSnapshot;
            UpdateState(snapshot);
            appUpdater.UpdateChecked += AppUpdater_UpdateChecked;
            i18n.CultureChanged += I18n_CultureChanged;

            if (snapshot.UpdateStatus == AppUpdateStatus.notchecked && CanCheckUpdates)
                _ = CheckUpdate();
        }

        public bool IsPackaged => PackageUtil.IsRunningAsPackaged;

        public bool IsDebugBuild => !IsPackaged && BuildInfoUtil.IsDebugBuild();

        public bool CanCheckUpdates => !IsPackaged && !IsDebugBuild;

        public bool IsBetaBuild => Constants.ApplicationType.IsTestBuild;

        public string ReleasesPageUrl => Constants.ApplicationType.ReleasesPageUrl;

        public bool CanInAppUpdate
        {
            get
            {
                var snapshot = appUpdater.LastCheckSnapshot;
                return CanDownloadUpdate(snapshot);
            }
        }

        public bool ShowCheckUpdateButton => CanCheckUpdates && !IsUpdateAvailable && !IsDownloading && !IsInstalling;

        public bool ShowInstallUpdateButton => CanInAppUpdate && !IsDownloading && !IsInstalling;

        public bool ShowCancelDownloadButton => IsDownloading;

        private bool CanShowOpenDownloadButton =>
            CanCheckUpdates &&
            IsUpdateAvailable &&
            !IsDownloading &&
            !IsInstalling;

        public bool ShowPrimaryOpenDownloadButton => CanShowOpenDownloadButton && !CanInAppUpdate;

        public bool ShowSecondaryOpenDownloadButton => CanShowOpenDownloadButton && CanInAppUpdate && HasDownloadError;

        public bool ShowOpenStoreButton => IsPackaged;

        public bool ShowOpenReleasesButton => IsDebugBuild;

        public bool HasUpdateDateText => !string.IsNullOrEmpty(UpdateDateText);

        public bool ShowDownloadProgress => IsDownloading || IsInstalling;

        public bool HasDownloadProgressText => !string.IsNullOrEmpty(DownloadProgressText);

        public string AppVersionText
        {
            get
            {
                var ver = "v" + desktopCore.AssemblyVersion;
                if (IsBetaBuild)
                    ver += "(b)";
                return ver;
            }
        }

        [ObservableProperty]
        private bool isUpdateChecking;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanInAppUpdate))]
        [NotifyPropertyChangedFor(nameof(ShowCheckUpdateButton))]
        [NotifyPropertyChangedFor(nameof(ShowInstallUpdateButton))]
        [NotifyPropertyChangedFor(nameof(ShowPrimaryOpenDownloadButton))]
        [NotifyPropertyChangedFor(nameof(ShowSecondaryOpenDownloadButton))]
        private bool isUpdateAvailable;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowCheckUpdateButton))]
        [NotifyPropertyChangedFor(nameof(ShowInstallUpdateButton))]
        [NotifyPropertyChangedFor(nameof(ShowCancelDownloadButton))]
        [NotifyPropertyChangedFor(nameof(ShowPrimaryOpenDownloadButton))]
        [NotifyPropertyChangedFor(nameof(ShowSecondaryOpenDownloadButton))]
        [NotifyPropertyChangedFor(nameof(ShowDownloadProgress))]
        private bool isDownloading;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowCheckUpdateButton))]
        [NotifyPropertyChangedFor(nameof(ShowInstallUpdateButton))]
        [NotifyPropertyChangedFor(nameof(ShowCancelDownloadButton))]
        [NotifyPropertyChangedFor(nameof(ShowPrimaryOpenDownloadButton))]
        [NotifyPropertyChangedFor(nameof(ShowSecondaryOpenDownloadButton))]
        [NotifyPropertyChangedFor(nameof(ShowDownloadProgress))]
        private bool isInstalling;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowSecondaryOpenDownloadButton))]
        private bool hasDownloadError;

        [ObservableProperty]
        private double downloadProgress;

        [ObservableProperty]
        private bool isDownloadIndeterminate;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasDownloadProgressText))]
        private string downloadProgressText;

        [ObservableProperty]
        private string updateStatusText;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasUpdateDateText))]
        private string updateDateText;

        [ObservableProperty]
        private string updateStatusSeverity = "Informational";

        [ObservableProperty]
        private AppUpdateStatus updateStatus;

        [RelayCommand]
        private async Task CheckUpdate()
        {
            if (!CanCheckUpdates || IsUpdateChecking || IsDownloading || IsInstalling)
                return;

            var failed = false;
            try
            {
                IsUpdateChecking = true;
                HasDownloadError = false;
                DownloadProgressText = string.Empty;
                UpdateStatusSeverity = "Informational";
                UpdateStatusText = i18n.GetString("TextUpdateChecking");
                await appUpdater.CheckUpdate();
            }
            catch (Exception)
            {
                failed = true;
                IsUpdateAvailable = false;
                UpdateStatus = AppUpdateStatus.error;
                UpdateStatusSeverity = "Error";
                UpdateStatusText = i18n.GetString("TextupdateCheckFail");
            }
            finally
            {
                IsUpdateChecking = false;
                if (!failed)
                    UpdateState(appUpdater.LastCheckSnapshot);
            }
        }

        [RelayCommand]
        private async Task DownloadAndInstallUpdate()
        {
            var snapshot = appUpdater.LastCheckSnapshot;
            if (IsDownloading || IsInstalling)
                return;

            if (!CanDownloadUpdate(snapshot))
            {
                OpenReleasePage();
                return;
            }

            var sessionCts = new CancellationTokenSource();
            try
            {
                downloadCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
            downloadCts = sessionCts;
            var token = sessionCts.Token;

            var expectedTotalMb = snapshot.FileSizeBytes > 0
                ? snapshot.FileSizeBytes / 1024d / 1024d
                : -1d;

            try
            {
                HasDownloadError = false;
                IsDownloading = true;
                DownloadProgress = 0;
                IsDownloadIndeterminate = expectedTotalMb <= 0;
                UpdateStatusSeverity = "Informational";
                UpdateStatusText = i18n.GetString("TextUpdateDownloading");
                DownloadProgressText = expectedTotalMb > 0
                    ? FormatProgressText(0, expectedTotalMb)
                    : i18n.GetString("TextUpdateDownloading");

                var progress = new Progress<(double downloadedMb, double totalMb)>(p =>
                {
                    dispatcher.TryEnqueue(() =>
                    {
                        if (!IsDownloading || !ReferenceEquals(downloadCts, sessionCts) || token.IsCancellationRequested)
                            return;

                        var effectiveTotal = p.totalMb > 0 ? p.totalMb : expectedTotalMb;
                        if (effectiveTotal > 0)
                        {
                            var percent = Math.Min(100d, Math.Max(0d, p.downloadedMb / effectiveTotal * 100d));
                            IsDownloadIndeterminate = false;
                            DownloadProgress = percent;
                            DownloadProgressText = percent >= 99.9
                                ? i18n.GetString("TextUpdateVerifying")
                                : FormatProgressText(p.downloadedMb, effectiveTotal);
                        }
                        else
                        {
                            IsDownloadIndeterminate = true;
                            DownloadProgressText = $"{p.downloadedMb.ToString("0.0", CultureInfo.InvariantCulture)} MB";
                        }
                    });
                });

                var installerPath = await updateDownloadService.DownloadAndVerifyAsync(
                    snapshot.UpdateUri,
                    snapshot.FallbackUri,
                    Constants.CommonPaths.TempUpdatesDir,
                    snapshot.FileName,
                    snapshot.Sha256,
                    progress,
                    token);

                if (!ReferenceEquals(downloadCts, sessionCts))
                    return;

                token.ThrowIfCancellationRequested();
                IsInstalling = true;
                IsDownloading = false;
                IsDownloadIndeterminate = true;
                DownloadProgress = 100;
                UpdateStatusSeverity = "Success";
                UpdateStatusText = i18n.GetString("TextUpdateLaunchingInstaller");
                DownloadProgressText = i18n.GetString("TextUpdateLaunchingInstaller");

                var previousUpdatedNotify = userSettings?.Settings?.IsUpdatedNotify ?? false;
                PersistUpdatedNotifyFlag(true);
                try
                {
                    LaunchInstallerAfterAppExit(installerPath, snapshot.Sha256);
                }
                catch
                {
                    PersistUpdatedNotifyFlag(previousUpdatedNotify);
                    throw;
                }
                try
                {
                    await commands.ShutDown();
                }
                catch
                {
                    // Named pipe may close as core exits; installer launcher is already active.
                }
            }
            catch (OperationCanceledException)
            {
                if (!ReferenceEquals(downloadCts, sessionCts))
                    return;

                ResetDownloadState(false);
                UpdateState(appUpdater.LastCheckSnapshot);
            }
            catch (InvalidDataException)
            {
                if (!ReferenceEquals(downloadCts, sessionCts))
                    return;

                ResetDownloadState(true, "Error", i18n.GetString("TextUpdateVerifyFail"));
            }
            catch (Exception)
            {
                if (!ReferenceEquals(downloadCts, sessionCts))
                    return;

                ResetDownloadState(true, "Error", i18n.GetString("TextUpdateDownloadFail"));
            }
            finally
            {
                if (ReferenceEquals(downloadCts, sessionCts))
                    downloadCts = null;
                sessionCts.Dispose();
            }
        }

        private bool CanDownloadUpdate(AppUpdaterEventArgs snapshot) =>
            CanCheckUpdates &&
            IsUpdateAvailable &&
            snapshot?.UpdateStatus == AppUpdateStatus.available &&
            GithubUpdaterService.IsAllowedDownloadUri(snapshot.UpdateUri) &&
            GithubUpdaterService.IsValidSha256(snapshot.Sha256) &&
            !string.IsNullOrWhiteSpace(snapshot.FileName);

        private void ResetDownloadState(bool hasError, string statusSeverity = null, string statusText = null)
        {
            IsDownloading = false;
            IsInstalling = false;
            HasDownloadError = hasError;
            DownloadProgress = 0;
            IsDownloadIndeterminate = false;
            DownloadProgressText = string.Empty;
            if (statusSeverity != null)
                UpdateStatusSeverity = statusSeverity;
            if (statusText != null)
                UpdateStatusText = statusText;
        }

        [RelayCommand]
        private void CancelDownload()
        {
            if (IsDownloading)
                downloadCts?.Cancel();
        }

        [RelayCommand]
        private void OpenReleasePage()
        {
            LinkUtil.OpenBrowser(Constants.ApplicationType.DownloadPageUrl);
        }

        [RelayCommand]
        private void OpenReleasesPage()
        {
            LinkUtil.OpenBrowser(Constants.ApplicationType.ReleasesPageUrl);
        }

        [RelayCommand]
        private void OpenStoreUpdates()
        {
            LinkUtil.OpenBrowser(StoreUpdatesUri);
        }

        private void PersistUpdatedNotifyFlag(bool value)
        {
            try
            {
                if (userSettings?.Settings == null)
                    return;

                userSettings.Settings.IsUpdatedNotify = value;
                userSettings.Save<SettingsModel>();
            }
            catch
            {
                // Best effort before launching installer.
            }
        }

        private static string FormatProgressText(double downloadedMb, double totalMb)
        {
            var percent = Math.Min(100, Math.Max(0, (int)Math.Round(downloadedMb / totalMb * 100d)));
            return $"{downloadedMb.ToString("0.0", CultureInfo.InvariantCulture)} / {totalMb.ToString("0.0", CultureInfo.InvariantCulture)} MB ({percent}%)";
        }

        private static void LaunchInstallerAfterAppExit(string installerPath, string expectedSha256)
        {
            const string script =
                "$installer = $env:BREADJ_UPDATE_INSTALLER; " +
                "$expected = ([string]$env:BREADJ_UPDATE_SHA256).Trim(); " +
                "$processNames = 'Lively','Lively.UI.WinUI','Lively.Player.WebView2','Lively.Player.CefSharp','Lively.Player.Wmf','Lively.Player.Vlc','mpv'; " +
                "for ($i = 0; $i -lt 30; $i++) { " +
                "if (-not (Get-Process -Name $processNames -ErrorAction SilentlyContinue)) { break }; " +
                "Start-Sleep -Milliseconds 500 " +
                "}; " +
                "if (-not (Test-Path -LiteralPath $installer -PathType Leaf)) { exit 1 }; " +
                "$actual = (Get-FileHash -LiteralPath $installer -Algorithm SHA256 -ErrorAction Stop).Hash; " +
                "if ($actual -ine $expected) { exit 1 }; " +
                "Start-Process -FilePath $installer -ArgumentList '/SILENT','/CLOSEAPPLICATIONS'";

            var encodedScript = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand {encodedScript}",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.EnvironmentVariables["BREADJ_UPDATE_INSTALLER"] = installerPath;
            startInfo.EnvironmentVariables["BREADJ_UPDATE_SHA256"] = expectedSha256;
            using var process = Process.Start(startInfo);
            if (process == null)
                throw new InvalidOperationException("Failed to launch installer helper process.");
        }

        private void AppUpdater_UpdateChecked(object sender, AppUpdaterEventArgs e)
        {
            dispatcher.TryEnqueue(() =>
            {
                if (!IsDownloading && !IsInstalling)
                    UpdateState(e);
            });
        }

        private void I18n_CultureChanged(object sender, string e)
        {
            dispatcher.TryEnqueue(() =>
            {
                if (!IsDownloading && !IsInstalling)
                    UpdateState(appUpdater.LastCheckSnapshot);
            });
        }

        private void UpdateState(AppUpdaterEventArgs snapshot)
        {
            var status = snapshot.UpdateStatus;
            var date = snapshot.UpdateDate;
            var version = snapshot.UpdateVersion;
            UpdateStatus = status;
            HasDownloadError = false;

            if (IsPackaged)
            {
                IsUpdateAvailable = false;
                UpdateStatusSeverity = "Informational";
                UpdateStatusText = i18n.GetString("TextUpdateManagedByStore");
                UpdateDateText = string.Empty;
                return;
            }

            if (IsDebugBuild)
            {
                IsUpdateAvailable = false;
                UpdateStatusSeverity = "Informational";
                UpdateStatusText = i18n.GetString("TextUpdateDebugBuild");
                UpdateDateText = string.Empty;
                return;
            }

            switch (status)
            {
                case AppUpdateStatus.uptodate:
                    IsUpdateAvailable = false;
                    UpdateStatusSeverity = "Informational";
                    UpdateStatusText = i18n.GetString("TextUpdateUptodate");
                    break;
                case AppUpdateStatus.available:
                    IsUpdateAvailable = true;
                    UpdateStatusSeverity = "Success";
                    UpdateStatusText = version != null && version > new Version(0, 0, 0, 0)
                        ? $"{i18n.GetString("TextUpdateAvailable")} (v{version})"
                        : i18n.GetString("TextUpdateAvailable");
                    break;
                case AppUpdateStatus.invalid:
                    IsUpdateAvailable = false;
                    UpdateStatusSeverity = "Warning";
                    UpdateStatusText = i18n.GetString("TextUpdateInvalid");
                    break;
                case AppUpdateStatus.notchecked:
                    IsUpdateAvailable = false;
                    UpdateStatusSeverity = "Informational";
                    UpdateStatusText = i18n.GetString(IsUpdateChecking ? "TextUpdateChecking" : "TextUpdateNotChecked");
                    break;
                case AppUpdateStatus.error:
                    IsUpdateAvailable = false;
                    UpdateStatusSeverity = "Error";
                    UpdateStatusText = i18n.GetString("TextupdateCheckFail");
                    break;
            }

            OnPropertyChanged(nameof(CanInAppUpdate));
            OnPropertyChanged(nameof(ShowInstallUpdateButton));
            OnPropertyChanged(nameof(ShowPrimaryOpenDownloadButton));
            OnPropertyChanged(nameof(ShowSecondaryOpenDownloadButton));

            UpdateDateText = status == AppUpdateStatus.notchecked || date == DateTime.MinValue
                ? string.Empty
                : $"{i18n.GetString("TextLastChecked")}: {date:yyyy-MM-dd HH:mm}";
        }
    }
}

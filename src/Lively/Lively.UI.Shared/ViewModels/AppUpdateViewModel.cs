using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common;
using Lively.Common.Helpers;
using Lively.Common.Services;
using Lively.Grpc.Client;
using Lively.Models.Enums;
using Lively.Models.Services;
using Lively.UI.Shared.Helpers;
using System;
using System.Threading.Tasks;

namespace Lively.UI.Shared.ViewModels
{
    public partial class AppUpdateViewModel : ObservableObject
    {
        private readonly IResourceService i18n;
        private readonly IAppUpdaterClient appUpdater;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IDownloadService downloader;
        private readonly ICommandsClient commandsClient;
        private readonly IDispatcherService dispatcher;

        public AppUpdateViewModel(IAppUpdaterClient appUpdater,
            IDesktopCoreClient desktopCore,
            IDownloadService downloader,
            ICommandsClient commandsClient,
            IDispatcherService dispatcher,
            IResourceService i18n)
        {
            this.appUpdater = appUpdater;
            this.desktopCore = desktopCore;
            this.downloader = downloader;
            this.commandsClient = commandsClient;
            this.dispatcher = dispatcher;
            this.i18n = i18n;

            UpdateState(appUpdater.Status, appUpdater.LastCheckTime, appUpdater.LastCheckVersion);
            appUpdater.UpdateChecked += AppUpdater_UpdateChecked;
            i18n.CultureChanged += I18n_CultureChanged;

            // This is only run once if the main interface is opened before the initial fetchDelay in Core for update check.
            if (appUpdater.Status == AppUpdateStatus.notchecked)
                _ = CheckUpdate();
           
        }

        public bool IsPackaged => PackageUtil.IsRunningAsPackaged;

        public bool CanCheckUpdates => !IsPackaged && !BuildInfoUtil.IsDebugBuild();

        public bool IsBetaBuild => Constants.ApplicationType.IsTestBuild;

        public bool IsWebView2Available => WebViewUtil.IsWebView2Available();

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
        private bool isWebView2Installing;

        [ObservableProperty]
        private bool isUpdateChecking;

        [ObservableProperty]
        private bool isUpdateAvailable;

        [ObservableProperty]
        private string updateChangelogError;

        [ObservableProperty]
        private string updateStatusText;

        [ObservableProperty]
        private string updateDateText;

        [ObservableProperty]
        private string updateStatusSeverity = "Warning";

        [ObservableProperty]
        private AppUpdateStatus updateStatus;

        [RelayCommand]
        private async Task CheckUpdate()
        {
            try
            {
                IsUpdateChecking = true;
                await appUpdater.CheckUpdate();
            }
            finally
            {
                IsUpdateChecking = false;
            }
        }

        [RelayCommand]
        private void OpenReleasePage()
        {
            LinkUtil.OpenBrowser(Constants.ApplicationType.ReleasePageUrl);
        }

        [RelayCommand]
        private async Task InstallWebView2()
        {
            try
            {
                IsWebView2Installing = true;

                if (await WebViewUtil.InstallWebView2(downloader))
                    _ = commandsClient.RestartUI("--appUpdate true");
                else
                    LinkUtil.OpenBrowser(WebViewUtil.DownloadUrl);
            }
            finally
            {
                IsWebView2Installing = false;
            }
        }

        private void AppUpdater_UpdateChecked(object sender, AppUpdaterEventArgs e)
        {
            dispatcher.TryEnqueue(() =>
            {
                UpdateState(e.UpdateStatus, e.UpdateDate, e.UpdateVersion);
            });
        }

        private void I18n_CultureChanged(object sender, string e)
        {
            UpdateState(appUpdater.Status, appUpdater.LastCheckTime, appUpdater.LastCheckVersion);
        }

        private void UpdateState(AppUpdateStatus status, DateTime date, Version version)
        {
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
                    UpdateStatusText = i18n.GetString("TextUpdateAvailable");
                    break;
                case AppUpdateStatus.invalid:
                    IsUpdateAvailable = false;
                    UpdateStatusSeverity = "Error";
                    UpdateStatusText = i18n.GetString("TextUpdateInvalid");
                    break;
                case AppUpdateStatus.notchecked:
                    IsUpdateAvailable = false;
                    bool isDebugBuild = BuildInfoUtil.IsDebugBuild();
                    UpdateStatusSeverity = IsPackaged || isDebugBuild ? "Informational" : "Warning";
                    UpdateStatusText = i18n.GetString(isDebugBuild ? "TextUpdateDebugDisabled" : "TextUpdateChecking");
                    break;
                case AppUpdateStatus.error:
                    IsUpdateAvailable = false;
                    UpdateStatusSeverity = "Error";
                    UpdateStatusText = i18n.GetString("TextupdateCheckFail");
                    break;
            }
            UpdateStatus = status;
            UpdateDateText = status == AppUpdateStatus.notchecked
                ? BuildInfoUtil.IsDebugBuild() ? string.Empty : $"{i18n.GetString("TextLastChecked")}: ---"
                : $"{i18n.GetString("TextLastChecked")}: {date}";
        }
    }
}

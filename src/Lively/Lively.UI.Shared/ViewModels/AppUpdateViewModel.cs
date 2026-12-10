using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common;
using Lively.Common.Helpers;
using Lively.Common.Services;
using Lively.Grpc.Client;
using Lively.Models.Services;
using System;
using System.Threading.Tasks;

namespace Lively.UI.Shared.ViewModels
{
    public partial class AppUpdateViewModel : ObservableObject
    {
        private const string StoreUpdatesUri = "ms-windows-store://downloadsandupdates";

        private readonly IResourceService i18n;
        private readonly IAppUpdaterClient appUpdater;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IDispatcherService dispatcher;

        public AppUpdateViewModel(IAppUpdaterClient appUpdater,
            IDesktopCoreClient desktopCore,
            IDispatcherService dispatcher,
            IResourceService i18n)
        {
            this.appUpdater = appUpdater;
            this.desktopCore = desktopCore;
            this.dispatcher = dispatcher;
            this.i18n = i18n;

            UpdateState(appUpdater.Status, appUpdater.LastCheckTime, appUpdater.LastCheckVersion);
            appUpdater.UpdateChecked += AppUpdater_UpdateChecked;
            i18n.CultureChanged += I18n_CultureChanged;

            if (appUpdater.Status == AppUpdateStatus.notchecked && CanCheckUpdates)
                _ = CheckUpdate();
        }

        public bool IsPackaged => PackageUtil.IsRunningAsPackaged;

        public bool IsDebugBuild => !IsPackaged && BuildInfoUtil.IsDebugBuild();

        public bool CanCheckUpdates => !IsPackaged && !IsDebugBuild;

        public bool IsBetaBuild => Constants.ApplicationType.IsTestBuild;

        public string ReleasesPageUrl => Constants.ApplicationType.ReleasesPageUrl;

        public bool ShowCheckUpdateButton => CanCheckUpdates && !IsUpdateAvailable;

        public bool ShowOpenDownloadButton => CanCheckUpdates && IsUpdateAvailable;

        public bool ShowOpenStoreButton => IsPackaged;

        public bool ShowOpenReleasesButton => IsDebugBuild;

        public bool HasUpdateDateText => !string.IsNullOrEmpty(UpdateDateText);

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
        [NotifyPropertyChangedFor(nameof(ShowCheckUpdateButton))]
        [NotifyPropertyChangedFor(nameof(ShowOpenDownloadButton))]
        private bool isUpdateAvailable;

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
            if (!CanCheckUpdates || IsUpdateChecking)
                return;

            var failed = false;
            try
            {
                IsUpdateChecking = true;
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
                    UpdateState(appUpdater.Status, appUpdater.LastCheckTime, appUpdater.LastCheckVersion);
            }
        }

        [RelayCommand]
        private void OpenReleasePage()
        {
            LinkUtil.OpenBrowser(Constants.ApplicationType.ReleasePageUrl);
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

        private void AppUpdater_UpdateChecked(object sender, AppUpdaterEventArgs e)
        {
            dispatcher.TryEnqueue(() =>
            {
                UpdateState(e.UpdateStatus, e.UpdateDate, e.UpdateVersion);
            });
        }

        private void I18n_CultureChanged(object sender, string e)
        {
            dispatcher.TryEnqueue(() =>
            {
                UpdateState(appUpdater.Status, appUpdater.LastCheckTime, appUpdater.LastCheckVersion);
            });
        }

        private void UpdateState(AppUpdateStatus status, DateTime date, Version version)
        {
            UpdateStatus = status;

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

            UpdateDateText = status == AppUpdateStatus.notchecked || date == DateTime.MinValue
                ? string.Empty
                : $"{i18n.GetString("TextLastChecked")}: {date:yyyy-MM-dd HH:mm}";
        }
    }
}

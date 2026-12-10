using Lively.Common.Services;
using Lively.Models.Enums;
using Lively.UI.Shared.Services;
using Lively.UI.WinUI.Views.Pages;
using Lively.UI.WinUI.Views.Pages.Gallery;
using Lively.UI.WinUI.Views.Pages.Settings;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using System;

namespace Lively.UI.WinUI.Services
{
    public class MainNavigator : IMainNavigator
    {
        private readonly ClientAnalyticsService analyticsService;

        public MainNavigator(ClientAnalyticsService analyticsService)
        {
            this.analyticsService = analyticsService;
        }

        /// <inheritdoc/>
        public event EventHandler<ContentPageType>? ContentPageChanged;
        public event EventHandler AccountRequested;

        public object? RootFrame { get; set; }

        /// <inheritdoc/>
        public object? Frame { get; set; }

        public ContentPageType? CurrentPage { get; private set; } = null;

        public void OpenAccount() => AccountRequested?.Invoke(this, EventArgs.Empty);

        public void NavigateTo(ContentPageType contentPage, object navArgs = null)
        {
            if (contentPage == ContentPageType.clientAccount)
            {
                OpenAccount();
                return;
            }
            if (CurrentPage == contentPage)
                return;

            InternalNavigateTo(contentPage, new DrillInNavigationTransitionInfo(), navArgs);
        }

        public void Reload()
        {
            if (CurrentPage == null)
                return;

            InternalNavigateTo(CurrentPage.Value, new EntranceNavigationTransitionInfo(), isReload: true);
        }

        private bool InternalNavigateTo(ContentPageType contentPage, NavigationTransitionInfo transition, object navArgs = null, bool isReload = false)
        {
            Type pageType = contentPage switch
            {
                ContentPageType.library => typeof(LibraryView),
                ContentPageType.gallery => typeof(GalleryView),
                ContentPageType.onlineWallpapers => typeof(OnlineWallpaperView),
                ContentPageType.favoriteWallpapers => typeof(FavoritesView),
                ContentPageType.appupdate => typeof(AppUpdateView),
                ContentPageType.settingsGeneral => typeof(SettingsGeneralView),
                ContentPageType.settingsPerformance => typeof(SettingsPerformanceView),
                ContentPageType.settingsScreensaver => typeof(SettingsScreensaverView),
                ContentPageType.settingsWallpaper => typeof(SettingsWallpaperView),
                ContentPageType.settingsSystem => typeof(SettingsSystemView),
                _ => throw new NotImplementedException(),
            };

            if (Frame is Frame f)
            {
                bool navigationSucceeded = f.Navigate(pageType, navArgs, transition);
                if (!navigationSucceeded)
                    return false;

                CurrentPage = contentPage;
                ContentPageChanged?.Invoke(this, contentPage);
                string analyticsPageId = AnalyticsNavigationPolicy.GetPageId(contentPage, isReload, navigationSucceeded);
                if (analyticsPageId != null)
                    _ = analyticsService.TrackPageViewAsync(analyticsPageId);
                return true;
            }

            return false;
        }
    }
}

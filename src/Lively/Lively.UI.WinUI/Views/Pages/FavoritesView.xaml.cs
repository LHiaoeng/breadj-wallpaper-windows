using CommunityToolkit.WinUI;
using Lively.Common.Services;
using Lively.Grpc.Client;
using Lively.UI.Shared.ViewModels;
using Lively.UI.WinUI.Helpers;
using Lively.UI.WinUI.UserControls;
using Lively.UI.WinUI.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.ComponentModel;
using System.Threading.Tasks;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class FavoritesView : Page
    {
        private readonly FavoritesViewModel viewModel;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IResourceService resources;
        private readonly DispatcherTimer actionNoticeTimer = new() { Interval = TimeSpan.FromSeconds(3.5) };
        private ScrollViewer favoritesScrollViewer;
        private OnlineWallpaperPreviewWindow previewWindow;
        private bool isActive;
        private bool isLoadingMore;

        public FavoritesView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<FavoritesViewModel>();
            desktopCore = App.Services.GetRequiredService<IDesktopCoreClient>();
            resources = App.Services.GetRequiredService<IResourceService>();
            if (viewModel.HasActiveFilters || !string.IsNullOrEmpty(viewModel.SearchText))
                viewModel.ClearFilters();
            FilterBar.InitializeFilters(resources, viewModel.SearchText);
            GuestPromptPlaceholder.Title = resources.GetString("FavoritesSignInRequired");
            GuestPromptPlaceholder.Description = resources.GetString("ClientAccountGuest");
            DataContext = viewModel;
            actionNoticeTimer.Tick += ActionNoticeTimer_Tick;
            Loaded += FavoritesView_Loaded;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            isActive = true;
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            viewModel.OnNavigatedTo();
            if (!viewModel.CanUndoRemoval && viewModel.HasActionNotice)
                RestartActionNoticeTimer();
            if (IsLoaded)
                ScheduleInitialLoad();
            base.OnNavigatedTo(e);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            isActive = false;
            viewModel.PropertyChanged -= ViewModel_PropertyChanged;
            actionNoticeTimer.Stop();
            viewModel.OnNavigatedFrom();
            if (favoritesScrollViewer != null)
                favoritesScrollViewer.ViewChanged -= FavoritesScrollViewer_ViewChanged;
            previewWindow?.Close();
            previewWindow = null;
            base.OnNavigatedFrom(e);
        }

        private void FavoritesView_Loaded(object sender, RoutedEventArgs e)
        {
            ActionNoticeBar.AttachShadowReceiver(FavoritesGrid);
            favoritesScrollViewer = FavoritesGrid.FindDescendant<ScrollViewer>();
            if (favoritesScrollViewer != null)
            {
                favoritesScrollViewer.ViewChanged -= FavoritesScrollViewer_ViewChanged;
                favoritesScrollViewer.ViewChanged += FavoritesScrollViewer_ViewChanged;
            }
            OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize(FavoritesGrid);
            ScheduleInitialLoad();
        }

        private void ScheduleInitialLoad()
        {
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, async () =>
            {
                if (!isActive)
                    return;
                await viewModel.LoadInitialAsync();
                await TryLoadMoreIfNeededAsync();
            });
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(viewModel.ActionNoticeVersion))
            {
                actionNoticeTimer.Stop();
                if (isActive && !viewModel.CanUndoRemoval && viewModel.HasActionNotice)
                    RestartActionNoticeTimer();
                return;
            }

            if (e.PropertyName == nameof(viewModel.CanUndoRemoval))
            {
                if (viewModel.CanUndoRemoval)
                    actionNoticeTimer.Stop();
                return;
            }

            if (e.PropertyName == nameof(viewModel.HasActionNotice))
            {
                if (!viewModel.HasActionNotice)
                    actionNoticeTimer.Stop();
                return;
            }

            if (e.PropertyName == nameof(viewModel.IsLoading) && !viewModel.IsLoading)
                _ = TryLoadMoreIfNeededAsync();
        }

        private void RestartActionNoticeTimer()
        {
            actionNoticeTimer.Stop();
            if (ActionNoticeBar.IsPointerOverToast)
                return;
            var durationSeconds = viewModel.ActionNoticeSeverity is "Error" or "Warning" ? 6.0 :
                viewModel.HasActionNoticeAction ? 5.0 : 3.5;
            actionNoticeTimer.Interval = TimeSpan.FromSeconds(durationSeconds);
            actionNoticeTimer.Start();
        }

        private void ActionNoticeBar_PointerPauseChanged(object sender, EventArgs e)
        {
            if (ActionNoticeBar.IsPointerOverToast)
                actionNoticeTimer.Stop();
            else if (isActive && !viewModel.CanUndoRemoval && viewModel.HasActionNotice)
                RestartActionNoticeTimer();
        }

        private void ActionNoticeTimer_Tick(object sender, object e)
        {
            actionNoticeTimer.Stop();
            viewModel.ClearActionNotice();
        }

        private void ActionNoticeBar_CloseRequested(object sender, EventArgs e)
        {
            actionNoticeTimer.Stop();
            viewModel.DismissActionNotice();
        }

        private async void FilterBar_SearchSubmitted(object sender, string query)
        {
            viewModel.SubmitSearch(query);
            ResetScrollPosition();
            await TryLoadMoreIfNeededAsync();
        }

        private async void FilterBar_TypeFilterChanged(object sender, int? type)
        {
            viewModel.SetTypeFilter(type);
            ResetScrollPosition();
            await TryLoadMoreIfNeededAsync();
        }

        private async void FilterBar_SourceFilterChanged(object sender, int? sourceValue)
        {
            viewModel.SetSourceFilter(sourceValue);
            ResetScrollPosition();
            await TryLoadMoreIfNeededAsync();
        }

        private async void FilterBar_ClearFiltersRequested(object sender, EventArgs e)
        {
            await ClearFiltersAsync();
        }

        private async void ClearFiltersButton_Click(object sender, RoutedEventArgs e)
        {
            await ClearFiltersAsync();
        }

        private async Task ClearFiltersAsync()
        {
            viewModel.ClearFilters();
            FilterBar.ResetSelectionVisuals();
            ResetScrollPosition();
            await TryLoadMoreIfNeededAsync();
        }

        private async void FilterBar_RefreshRequested(object sender, EventArgs e)
        {
            await viewModel.RefreshAsync();
            ResetScrollPosition();
            await TryLoadMoreIfNeededAsync();
        }

        private async void WallpaperCard_ActionRequested(object sender, OnlineWallpaperCardActionEventArgs e)
        {
            switch (e.Action)
            {
                case OnlineWallpaperCardAction.Favorite:
                    await viewModel.RemoveFavoriteAsync(e.Item);
                    break;
                case OnlineWallpaperCardAction.Download:
                    await viewModel.DownloadItemAsync(e.Item);
                    break;
                case OnlineWallpaperCardAction.CancelDownload:
                    viewModel.CancelDownloadItem(e.Item);
                    break;
                case OnlineWallpaperCardAction.SetWallpaper:
                    await viewModel.SetDownloadedWallpaperAsync(e.Item);
                    break;
                case OnlineWallpaperCardAction.Preview:
                    await OpenPreviewAsync(e.Item);
                    break;
                case OnlineWallpaperCardAction.About:
                    await WallpaperAboutDialog.ShowAsync(XamlRoot, e.Item, resources);
                    break;
                case OnlineWallpaperCardAction.ShowOnDisk:
                    await viewModel.ShowOnDiskAsync(e.Item);
                    break;
            }
        }

        private async void FavoritesGrid_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is not OnlineWallpaperItem item)
                return;
            await OpenPreviewAsync(item);
        }

        private async Task OpenPreviewAsync(OnlineWallpaperItem item)
        {
            if (!item.CanPreview)
                return;
            if (item.IsDownloaded)
            {
                await desktopCore.PreviewWallpaper(item.DownloadedWallpaper.LivelyInfoFolderPath);
                return;
            }

            previewWindow?.Close();
            previewWindow = new OnlineWallpaperPreviewWindow(item, resources);
            previewWindow.Activate();
        }

        private void FavoritesGrid_Loaded(object sender, RoutedEventArgs e)
        {
            OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize(FavoritesGrid);
            _ = TryLoadMoreIfNeededAsync();
        }

        private void FavoritesGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize(FavoritesGrid);
            _ = TryLoadMoreIfNeededAsync();
        }

        private void FavoritesScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            if (!e.IsIntermediate)
                _ = TryLoadMoreIfNeededAsync();
        }

        private async Task TryLoadMoreIfNeededAsync()
        {
            if (!isActive || isLoadingMore || !viewModel.CanLoadMore)
                return;
            var needsMatchingFavorites = viewModel.HasActiveFilters && viewModel.FilteredFavorites.Count == 0;
            var isNearEnd = favoritesScrollViewer != null &&
                favoritesScrollViewer.ScrollableHeight - favoritesScrollViewer.VerticalOffset <= 120;
            if (!needsMatchingFavorites && !isNearEnd)
                return;

            isLoadingMore = true;
            try
            {
                await viewModel.LoadMoreCommand.ExecuteAsync(null);
                await Task.Yield();
            }
            finally
            {
                isLoadingMore = false;
            }

            if (isActive && viewModel.CanLoadMore &&
                (viewModel.HasActiveFilters && viewModel.FilteredFavorites.Count == 0 ||
                favoritesScrollViewer != null && favoritesScrollViewer.ScrollableHeight - favoritesScrollViewer.VerticalOffset <= 120))
                _ = TryLoadMoreIfNeededAsync();
        }

        private void ResetScrollPosition()
        {
            favoritesScrollViewer?.ChangeView(null, 0, null);
        }
    }
}

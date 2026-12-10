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
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Windows.System;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class OnlineWallpaperView : Page
    {
        private readonly OnlineWallpaperViewModel viewModel;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IResourceService resources;
        private readonly DispatcherTimer actionNoticeTimer = new() { Interval = TimeSpan.FromSeconds(3.5) };
        private ScrollViewer wallpaperScrollViewer;
        private bool viewportFillCheckQueued;
        private MainWindow mainWindow;
        private OnlineWallpaperPreviewWindow previewWindow;

        public OnlineWallpaperView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<OnlineWallpaperViewModel>();
            desktopCore = App.Services.GetRequiredService<IDesktopCoreClient>();
            resources = App.Services.GetRequiredService<IResourceService>();
            FilterBar.InitializeFilters(resources, viewModel.SearchText);
            DataContext = viewModel;
            WallpaperGrid.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(WallpaperGrid_BrowseWithPointer), true);
            WallpaperGrid.AddHandler(UIElement.PointerWheelChangedEvent, new PointerEventHandler(WallpaperGrid_BrowseWithPointer), true);
            WallpaperGrid.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(WallpaperGrid_KeyDown), true);
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            actionNoticeTimer.Tick += ActionNoticeTimer_Tick;
            Loaded += OnlineWallpaperView_Loaded;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            viewModel.OnNavigatedTo();
            if (viewModel.HasActionNotice)
                RestartActionNoticeTimer();
            base.OnNavigatedTo(e);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            actionNoticeTimer.Stop();
            if (wallpaperScrollViewer != null)
                wallpaperScrollViewer.ViewChanged -= WallpaperScrollViewer_ViewChanged;
            wallpaperScrollViewer = null;
            viewModel.OnNavigatedFrom();
            if (mainWindow != null)
                mainWindow.Activated -= MainWindow_Activated;
            previewWindow?.Close();
            previewWindow = null;
            base.OnNavigatedFrom(e);
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(viewModel.IsLoading) && !viewModel.IsLoading)
                QueueViewportFillCheck();

            if (e.PropertyName == nameof(viewModel.ActionNoticeVersion))
            {
                if (viewModel.HasActionNotice)
                    RestartActionNoticeTimer();
                return;
            }

            if (e.PropertyName == nameof(viewModel.HasActionNotice) && !viewModel.HasActionNotice)
                actionNoticeTimer.Stop();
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
            else if (viewModel.HasActionNotice)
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
            viewModel.ClearActionNotice();
        }

        private void OnlineWallpaperView_Loaded(object sender, RoutedEventArgs e)
        {
            ActionNoticeBar.AttachShadowReceiver(WallpaperGrid);
            mainWindow = App.Services.GetRequiredService<MainWindow>();
            mainWindow.Activated -= MainWindow_Activated;
            mainWindow.Activated += MainWindow_Activated;
            wallpaperScrollViewer = WallpaperGrid.FindDescendant<ScrollViewer>();
            if (wallpaperScrollViewer != null)
            {
                wallpaperScrollViewer.ViewChanged -= WallpaperScrollViewer_ViewChanged;
                wallpaperScrollViewer.ViewChanged += WallpaperScrollViewer_ViewChanged;
            }
            OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize(WallpaperGrid);
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, async () =>
            {
                await viewModel.LoadInitialAsync();
                QueueViewportFillCheck();
            });
        }

        private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated)
                _ = viewModel.RefreshFavoriteStatusesAsync();
        }

        private async void FilterBar_SearchSubmitted(object sender, string query)
        {
            await viewModel.SubmitSearchAsync(query);
            ResetScrollPosition();
        }

        private async void FilterBar_TypeFilterChanged(object sender, int? type)
        {
            await viewModel.SetTypeFilterAsync(type);
            ResetScrollPosition();
        }

        private async void FilterBar_SourceFilterChanged(object sender, int? sourceValue)
        {
            await viewModel.SetSourceFilterAsync(sourceValue);
            ResetScrollPosition();
        }

        private async void FilterBar_RefreshRequested(object sender, EventArgs e)
        {
            await viewModel.RefreshAsync();
            if (!viewModel.HasLoadError)
                ResetScrollPosition();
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
            await viewModel.ClearFiltersAsync();
            FilterBar.ResetSelectionVisuals();
            ResetScrollPosition();
        }

        private async void RetryButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.RetryLoadingAsync();
        }

        private async void WallpaperCard_ActionRequested(object sender, OnlineWallpaperCardActionEventArgs e)
        {
            switch (e.Action)
            {
                case OnlineWallpaperCardAction.Favorite:
                    await viewModel.ToggleFavoriteAsync(e.Item);
                    break;
                case OnlineWallpaperCardAction.Download:
                    await viewModel.DownloadCommand.ExecuteAsync(e.Item);
                    break;
                case OnlineWallpaperCardAction.Redownload:
                    await viewModel.RedownloadAsync(e.Item);
                    break;
                case OnlineWallpaperCardAction.CancelDownload:
                    viewModel.CancelDownloadItemCommand.Execute(e.Item);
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

        private async void WallpaperGrid_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is OnlineWallpaperItem item)
                await OpenPreviewAsync(item);
        }

        private async Task OpenPreviewAsync(OnlineWallpaperItem item)
        {
            if (!item.CanPreview)
                return;
            previewWindow?.Close();
            previewWindow = null;
            if (item.IsDownloaded)
            {
                await desktopCore.PreviewWallpaper(item.DownloadedWallpaper.LivelyInfoFolderPath);
                return;
            }

            previewWindow = new OnlineWallpaperPreviewWindow(item, resources);
            previewWindow.Activate();
        }

        private void WallpaperGrid_Loaded(object sender, RoutedEventArgs e)
        {
            OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize(WallpaperGrid);
            QueueViewportFillCheck();
        }

        private void WallpaperGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize(WallpaperGrid);
            QueueViewportFillCheck();
        }

        private void WallpaperGrid_BrowseWithPointer(object sender, PointerRoutedEventArgs e)
        {
            _ = viewModel.ConfirmBrowsingActivityAsync();
        }

        private void WallpaperGrid_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key is VirtualKey.Up or VirtualKey.Down or VirtualKey.Left or VirtualKey.Right or
                VirtualKey.PageUp or VirtualKey.PageDown or VirtualKey.Home or VirtualKey.End)
                _ = viewModel.ConfirmBrowsingActivityAsync();
        }

        private void WallpaperScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            if (!e.IsIntermediate)
                TryLoadMoreIfNeeded();
        }

        private void TryLoadMoreIfNeeded()
        {
            if (wallpaperScrollViewer != null && viewModel.CanLoadMore &&
                wallpaperScrollViewer.ScrollableHeight - wallpaperScrollViewer.VerticalOffset <= 120)
                _ = viewModel.LoadMoreAsync();
        }

        private void QueueViewportFillCheck()
        {
            if (viewportFillCheckQueued || wallpaperScrollViewer == null)
                return;

            viewportFillCheckQueued = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                viewportFillCheckQueued = false;
                if (wallpaperScrollViewer != null && viewModel.CanLoadMore &&
                    OnlineWallpaperLayoutHelper.GetViewportItemCapacity(WallpaperGrid, wallpaperScrollViewer.ViewportHeight) > viewModel.Wallpapers.Count)
                    _ = viewModel.LoadMoreAsync();
            });
        }

        private void ResetScrollPosition()
        {
            wallpaperScrollViewer?.ChangeView(null, 0, null);
        }
    }
}

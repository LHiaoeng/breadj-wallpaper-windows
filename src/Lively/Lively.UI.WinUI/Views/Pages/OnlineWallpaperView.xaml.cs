using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.Controls;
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
    public sealed partial class OnlineWallpaperView : Page
    {
        private readonly OnlineWallpaperViewModel viewModel;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IResourceService resources;
        private readonly DispatcherTimer actionNoticeTimer = new() { Interval = TimeSpan.FromSeconds(3.5) };
        private ScrollViewer wallpaperScrollViewer;
        private MainWindow mainWindow;
        private OnlineWallpaperPreviewWindow previewWindow;
        private bool isUpdatingTypeFilter;
        private bool isUpdatingSourceFilter;
        private bool hasSearchDraft;

        public OnlineWallpaperView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<OnlineWallpaperViewModel>();
            desktopCore = App.Services.GetRequiredService<IDesktopCoreClient>();
            resources = App.Services.GetRequiredService<IResourceService>();
            isUpdatingTypeFilter = true;
            isUpdatingSourceFilter = true;
            SourceFilter.ItemsSource = OnlineWallpaperLayoutHelper.CreateSourceFilterOptions(resources);
            SourceFilter.SelectedIndex = 0;
            TypeFilter.SelectedIndex = 0;
            isUpdatingTypeFilter = false;
            isUpdatingSourceFilter = false;
            DataContext = viewModel;
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            actionNoticeTimer.Tick += ActionNoticeTimer_Tick;
            hasSearchDraft = !string.IsNullOrEmpty(viewModel.SearchText);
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
            viewModel.OnNavigatedFrom();
            if (wallpaperScrollViewer != null)
                wallpaperScrollViewer.ViewChanged -= WallpaperScrollViewer_ViewChanged;
            if (mainWindow != null)
                mainWindow.Activated -= MainWindow_Activated;
            previewWindow?.Close();
            previewWindow = null;
            base.OnNavigatedFrom(e);
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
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
                TryLoadMoreIfNeeded();
            });
        }

        private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated)
                _ = viewModel.RefreshFavoriteStatusesAsync();
        }

        private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
                return;
            var hasText = !string.IsNullOrEmpty(sender.Text);
            if (!hasText && hasSearchDraft)
                _ = SubmitSearchAsync(string.Empty);
            hasSearchDraft = hasText;
        }

        private async void SearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            hasSearchDraft = !string.IsNullOrEmpty(args.QueryText);
            await SubmitSearchAsync(args.QueryText);
        }

        private async Task SubmitSearchAsync(string query)
        {
            await viewModel.SubmitSearchAsync(query);
            ResetScrollPosition();
        }

        private async void TypeFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (viewModel == null || isUpdatingTypeFilter || TypeFilter.SelectedItem is not SegmentedItem item)
                return;
            var value = item.Tag?.ToString();
            var type = value == "1" ? 1 : value == "2" ? 2 : (int?)null;
            await viewModel.SetTypeFilterAsync(type);
            ResetScrollPosition();
        }

        private async void SourceFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (viewModel == null || isUpdatingSourceFilter || SourceFilter.SelectedItem is not OnlineWallpaperSourceOption option)
                return;
            await viewModel.SetSourceFilterAsync(option.SourceValue);
            ResetScrollPosition();
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.RefreshAsync();
            if (!viewModel.HasLoadError)
                ResetScrollPosition();
        }

        private async void ClearFiltersButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.ClearFiltersAsync();
            hasSearchDraft = false;
            isUpdatingTypeFilter = true;
            isUpdatingSourceFilter = true;
            TypeFilter.SelectedIndex = 0;
            SourceFilter.SelectedIndex = 0;
            isUpdatingTypeFilter = false;
            isUpdatingSourceFilter = false;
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
            TryLoadMoreIfNeeded();
        }

        private void WallpaperGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize(WallpaperGrid);
            TryLoadMoreIfNeeded();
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

        private void ResetScrollPosition()
        {
            wallpaperScrollViewer?.ChangeView(null, 0, null);
        }
    }
}

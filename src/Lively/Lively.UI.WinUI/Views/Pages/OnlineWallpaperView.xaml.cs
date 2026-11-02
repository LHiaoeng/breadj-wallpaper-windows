using CommunityToolkit.WinUI;
using Lively.Common.Services;
using Lively.Grpc.Client;
using Lively.UI.Shared.ViewModels;
using Lively.UI.WinUI.Helpers;
using Lively.UI.WinUI.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using System;
using Windows.System;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class OnlineWallpaperView : Page
    {
        private readonly OnlineWallpaperViewModel viewModel;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IResourceService resources;
        private ScrollViewer wallpaperScrollViewer;
        private ItemsWrapGrid itemsPanel;
        private MainWindow mainWindow;
        private OnlineWallpaperPreviewWindow previewWindow;

        public OnlineWallpaperView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<OnlineWallpaperViewModel>();
            desktopCore = App.Services.GetRequiredService<IDesktopCoreClient>();
            resources = App.Services.GetRequiredService<IResourceService>();
            DataContext = viewModel;
            Loaded += OnlineWallpaperView_Loaded;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            viewModel.OnNavigatedTo();
            base.OnNavigatedTo(e);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            viewModel.OnNavigatedFrom();
            if (wallpaperScrollViewer != null)
                wallpaperScrollViewer.ViewChanged -= WallpaperScrollViewer_ViewChanged;
            if (mainWindow != null)
                mainWindow.Activated -= MainWindow_Activated;
            previewWindow?.Close();
            previewWindow = null;
            base.OnNavigatedFrom(e);
        }

        private async void OnlineWallpaperView_Loaded(object sender, RoutedEventArgs e)
        {
            mainWindow = App.Services.GetRequiredService<MainWindow>();
            mainWindow.Activated -= MainWindow_Activated;
            mainWindow.Activated += MainWindow_Activated;
            wallpaperScrollViewer = WallpaperGrid.FindDescendant<ScrollViewer>();
            itemsPanel = WallpaperGrid.FindDescendant<ItemsWrapGrid>();
            if (wallpaperScrollViewer != null)
                wallpaperScrollViewer.ViewChanged += WallpaperScrollViewer_ViewChanged;
            UpdateGridLayout();
            await viewModel.LoadInitialAsync();
            TryLoadMoreIfNeeded();
        }

        private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated)
                _ = viewModel.RefreshFavoriteStatusesAsync();
        }

        private async void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.SubmitSearchAsync(SearchBox.Text);
            ResetScrollPosition();
        }

        private async void SearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                await viewModel.SubmitSearchAsync(SearchBox.Text);
                ResetScrollPosition();
            }
        }

        private async void TypeFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (viewModel == null || TypeFilter.SelectedItem is not ComboBoxItem item)
                return;
            var value = item.Tag?.ToString();
            var type = value == "1" ? 1 : value == "2" ? 2 : (int?)null;
            await viewModel.SetTypeFilterAsync(type);
            ResetScrollPosition();
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.RefreshAsync();
            ResetScrollPosition();
        }

        private async void ClearFiltersButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.ClearFiltersAsync();
            TypeFilter.SelectedIndex = 0;
            ResetScrollPosition();
        }

        private async void RetryButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.RetryLoadingAsync();
        }

        private async void FavoriteButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is OnlineWallpaperItem item)
                await viewModel.ToggleFavoriteAsync(item);
        }

        private async void WallpaperGrid_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is not OnlineWallpaperItem item || !item.CanPreview)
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

        private async void SetWallpaperButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is OnlineWallpaperItem item)
                await viewModel.SetDownloadedWallpaperAsync(item);
        }

        private async void AboutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItem menuItem && menuItem.Tag is OnlineWallpaperItem item)
                await OnlineWallpaperAboutDialog.ShowAsync(XamlRoot, item, resources);
        }

        private async void ShowOnDiskMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItem menuItem && menuItem.Tag is OnlineWallpaperItem item)
                await viewModel.ShowOnDiskAsync(item);
        }

        private void CoverImage_ImageFailed(object sender, ExceptionRoutedEventArgs e)
        {
            if (sender is Image image && image.DataContext is OnlineWallpaperItem item)
                item.TryNextPoster();
        }

        private void WallpaperGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateGridLayout();
            TryLoadMoreIfNeeded();
        }

        private void WallpaperScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            if (!e.IsIntermediate)
                TryLoadMoreIfNeeded();
        }

        private void UpdateGridLayout()
        {
            if (itemsPanel != null)
                OnlineWallpaperCardLayout.Update(WallpaperGrid, itemsPanel);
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

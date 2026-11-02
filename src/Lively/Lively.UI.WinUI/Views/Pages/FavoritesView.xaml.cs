using CommunityToolkit.WinUI;
using Lively.Common.Services;
using Lively.Grpc.Client;
using Lively.UI.Shared.ViewModels;
using Lively.UI.WinUI.Helpers;
using Lively.UI.WinUI.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class FavoritesView : Page
    {
        private readonly FavoritesViewModel viewModel;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IResourceService resources;
        private ScrollViewer favoritesScrollViewer;
        private ItemsWrapGrid itemsPanel;
        private OnlineWallpaperPreviewWindow previewWindow;

        public FavoritesView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<FavoritesViewModel>();
            desktopCore = App.Services.GetRequiredService<IDesktopCoreClient>();
            resources = App.Services.GetRequiredService<IResourceService>();
            DataContext = viewModel;
            Loaded += FavoritesView_Loaded;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            viewModel.OnNavigatedTo();
            base.OnNavigatedTo(e);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            viewModel.OnNavigatedFrom();
            if (favoritesScrollViewer != null)
                favoritesScrollViewer.ViewChanged -= FavoritesScrollViewer_ViewChanged;
            previewWindow?.Close();
            previewWindow = null;
            base.OnNavigatedFrom(e);
        }

        private async void FavoritesView_Loaded(object sender, RoutedEventArgs e)
        {
            favoritesScrollViewer = FavoritesGrid.FindDescendant<ScrollViewer>();
            itemsPanel = FavoritesGrid.FindDescendant<ItemsWrapGrid>();
            if (favoritesScrollViewer != null)
                favoritesScrollViewer.ViewChanged += FavoritesScrollViewer_ViewChanged;
            UpdateGridLayout();
            await viewModel.LoadInitialAsync();
            TryLoadMoreIfNeeded();
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.RefreshAsync();
            ResetScrollPosition();
        }

        private async void RemoveFavoriteButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is OnlineWallpaperItem item)
                await viewModel.RemoveFavoriteAsync(item);
        }

        private async void DownloadButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is OnlineWallpaperItem item)
                await viewModel.DownloadItemAsync(item);
        }

        private void CancelDownloadButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is OnlineWallpaperItem item)
                viewModel.CancelDownloadItem(item);
        }

        private async void SetWallpaperButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is OnlineWallpaperItem item)
                await viewModel.SetDownloadedWallpaperAsync(item);
        }

        private async void FavoritesGrid_ItemClick(object sender, ItemClickEventArgs e)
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

        private void FavoritesGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateGridLayout();
            TryLoadMoreIfNeeded();
        }

        private void FavoritesScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            if (!e.IsIntermediate)
                TryLoadMoreIfNeeded();
        }

        private void UpdateGridLayout()
        {
            if (itemsPanel != null)
                OnlineWallpaperCardLayout.Update(FavoritesGrid, itemsPanel);
        }

        private void TryLoadMoreIfNeeded()
        {
            if (favoritesScrollViewer != null && viewModel.CanLoadMore &&
                favoritesScrollViewer.ScrollableHeight - favoritesScrollViewer.VerticalOffset <= 120)
                _ = viewModel.LoadMoreCommand.ExecuteAsync(null);
        }

        private void ResetScrollPosition()
        {
            favoritesScrollViewer?.ChangeView(null, 0, null);
        }
    }
}

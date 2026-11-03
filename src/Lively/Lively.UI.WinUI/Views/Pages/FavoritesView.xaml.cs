using CommunityToolkit.WinUI;
using Lively.Common.Services;
using Lively.Grpc.Client;
using Lively.UI.Shared.ViewModels;
using Lively.UI.WinUI.Helpers;
using Lively.UI.WinUI.Views;
using Lively.UI.WinUI.UserControls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System.Threading.Tasks;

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

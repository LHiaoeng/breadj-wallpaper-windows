using CommunityToolkit.WinUI;
using Lively.Common.Services;
using Lively.UI.Shared.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using System;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.System;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class OnlineWallpaperView : Page
    {
        private readonly OnlineWallpaperViewModel viewModel;
        private readonly MediaPlayer videoPlayer;
        private MainWindow mainWindow;
        private ScrollViewer wallpaperScrollViewer;

        public OnlineWallpaperView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<OnlineWallpaperViewModel>();
            DataContext = viewModel;

            videoPlayer = new MediaPlayer { AutoPlay = false, IsMuted = true };
            videoPlayer.MediaFailed += VideoPlayer_MediaFailed;
            VideoPreview.SetMediaPlayer(videoPlayer);
            Loaded += OnlineWallpaperView_Loaded;
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            StopVideo();
            viewModel.OnNavigatedFrom();
            if (wallpaperScrollViewer != null)
                wallpaperScrollViewer.ViewChanged -= WallpaperScrollViewer_ViewChanged;
            if (mainWindow != null)
                mainWindow.Activated -= MainWindow_Activated;
            videoPlayer.MediaFailed -= VideoPlayer_MediaFailed;
            VideoPreview.SetMediaPlayer(null);
            videoPlayer.Dispose();
            base.OnNavigatedFrom(e);
        }

        private async void OnlineWallpaperView_Loaded(object sender, RoutedEventArgs e)
        {
            mainWindow = App.Services.GetRequiredService<MainWindow>();
            mainWindow.Activated += MainWindow_Activated;
            wallpaperScrollViewer = WallpaperGrid.FindDescendant<ScrollViewer>();
            if (wallpaperScrollViewer != null)
                wallpaperScrollViewer.ViewChanged += WallpaperScrollViewer_ViewChanged;
            await viewModel.LoadInitialAsync();
        }

        private async void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated)
                await viewModel.RefreshFavoriteStatusesAsync();
        }

        private async void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.SubmitSearchAsync(SearchBox.Text);
        }

        private async void SearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                await viewModel.SubmitSearchAsync(SearchBox.Text);
            }
        }

        private async void TypeFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (viewModel == null || TypeFilter.SelectedItem is not ComboBoxItem item)
                return;
            var value = item.Tag?.ToString();
            var type = value == "1" ? 1 : value == "2" ? 2 : (int?)null;
            await viewModel.SetTypeFilterAsync(type);
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.RefreshAsync();
        }

        private async void LoadMoreButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.LoadMoreAsync();
        }

        private async void FavoriteButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is OnlineWallpaperItem item)
                await viewModel.ToggleFavoriteAsync(item);
        }

        private async void DetailFavoriteButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.ToggleFavoriteAsync(viewModel.SelectedWallpaper);
        }

        private async void WallpaperGrid_ItemClick(object sender, ItemClickEventArgs e)
        {
            StopVideo();
            await viewModel.OpenDetailsAsync(e.ClickedItem as OnlineWallpaperItem);
        }

        private void CoverImage_ImageFailed(object sender, ExceptionRoutedEventArgs e)
        {
            if (sender is Image image && image.DataContext is OnlineWallpaperItem item)
                item.TryNextPoster();
        }

        private void DetailImage_ImageFailed(object sender, ExceptionRoutedEventArgs e)
        {
            if (viewModel.SelectedWallpaper == null || !viewModel.SelectedWallpaper.TryNextImage())
                viewModel.SetPreviewError(App.Services.GetRequiredService<IResourceService>().GetString("OnlineWallpaperPreviewFailed"));
        }

        private void DetailPoster_ImageFailed(object sender, ExceptionRoutedEventArgs e)
        {
            if (viewModel.SelectedWallpaper == null || !viewModel.SelectedWallpaper.TryNextPoster())
                viewModel.SetPreviewError(App.Services.GetRequiredService<IResourceService>().GetString("OnlineWallpaperPreviewFailed"));
        }

        private void PlayVideoButton_Click(object sender, RoutedEventArgs e)
        {
            var source = viewModel.SelectedWallpaper?.StartVideo();
            if (source == null)
                return;

            videoPlayer.Source = MediaSource.CreateFromUri(source);
            videoPlayer.Play();
        }

        private void VideoPlayer_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                var next = viewModel.SelectedWallpaper?.TryNextVideo();
                if (next == null)
                {
                    viewModel.SetPreviewError(App.Services.GetRequiredService<IResourceService>().GetString("OnlineWallpaperPreviewFailed"));
                    return;
                }

                sender.Source = MediaSource.CreateFromUri(next);
                sender.Play();
            });
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            StopVideo();
            viewModel.CloseDetails();
        }

        private void WallpaperScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            if (!e.IsIntermediate && sender is ScrollViewer scrollViewer &&
                scrollViewer.ScrollableHeight - scrollViewer.VerticalOffset <= 120 && viewModel.CanLoadMore)
                _ = viewModel.LoadMoreAsync();
        }

        private void StopVideo()
        {
            videoPlayer.Pause();
            videoPlayer.Source = null;
            viewModel.SelectedWallpaper?.StopVideo();
        }
    }
}

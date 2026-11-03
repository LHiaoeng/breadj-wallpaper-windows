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
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class OnlineWallpaperView : Page
    {
        private readonly OnlineWallpaperViewModel viewModel;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IResourceService resources;
        private readonly DispatcherTimer favoriteStatusTimer = new() { Interval = TimeSpan.FromSeconds(3) };
        private readonly Dictionary<MediaPlayer, CardVideoState> cardVideoStates = new();
        private ScrollViewer wallpaperScrollViewer;
        private MainWindow mainWindow;
        private OnlineWallpaperPreviewWindow previewWindow;
        private bool? isCompactToolbar;
        private bool isUpdatingTypeFilter;
        private bool isUpdatingSourceFilter;
        private bool hasSearchDraft;

        public OnlineWallpaperView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<OnlineWallpaperViewModel>();
            desktopCore = App.Services.GetRequiredService<IDesktopCoreClient>();
            resources = App.Services.GetRequiredService<IResourceService>();
            DataContext = viewModel;
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            favoriteStatusTimer.Tick += FavoriteStatusTimer_Tick;
            hasSearchDraft = !string.IsNullOrEmpty(viewModel.SearchText);
            Loaded += OnlineWallpaperView_Loaded;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            viewModel.OnNavigatedTo();
            if (!string.IsNullOrWhiteSpace(viewModel.FavoriteStatusText))
                favoriteStatusTimer.Start();
            base.OnNavigatedTo(e);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            favoriteStatusTimer.Stop();
            foreach (var state in new List<CardVideoState>(cardVideoStates.Values))
                StopCardVideo(state.Element);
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
            if (e.PropertyName != nameof(viewModel.FavoriteStatusText))
                return;

            favoriteStatusTimer.Stop();
            if (!string.IsNullOrWhiteSpace(viewModel.FavoriteStatusText))
                favoriteStatusTimer.Start();
        }

        private void FavoriteStatusTimer_Tick(object sender, object e)
        {
            favoriteStatusTimer.Stop();
            viewModel.FavoriteStatusText = string.Empty;
        }

        private async void OnlineWallpaperView_Loaded(object sender, RoutedEventArgs e)
        {
            mainWindow = App.Services.GetRequiredService<MainWindow>();
            mainWindow.Activated -= MainWindow_Activated;
            mainWindow.Activated += MainWindow_Activated;
            wallpaperScrollViewer = WallpaperGrid.FindDescendant<ScrollViewer>();
            if (wallpaperScrollViewer != null)
                wallpaperScrollViewer.ViewChanged += WallpaperScrollViewer_ViewChanged;
            await viewModel.LoadInitialAsync();
            TryLoadMoreIfNeeded();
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
            if (viewModel == null || isUpdatingTypeFilter || TypeFilter.SelectedItem is not ComboBoxItem item)
                return;
            var value = item.Tag?.ToString();
            var type = value == "1" ? 1 : value == "2" ? 2 : (int?)null;
            await viewModel.SetTypeFilterAsync(type);
            ResetScrollPosition();
        }

        private async void SourceFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (viewModel == null || isUpdatingSourceFilter || SourceFilter.SelectedItem is not ComboBoxItem item)
                return;
            var value = item.Tag?.ToString();
            var source = int.TryParse(value, out var sourceValue) ? sourceValue : (int?)null;
            await viewModel.SetSourceFilterAsync(source);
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

        private async void FavoriteButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is OnlineWallpaperItem item)
                await ToggleFavoriteAsync(item);
        }

        private async void FavoriteMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItem menuItem && menuItem.Tag is OnlineWallpaperItem item)
                await ToggleFavoriteAsync(item);
        }

        private Task ToggleFavoriteAsync(OnlineWallpaperItem item) => viewModel.ToggleFavoriteAsync(item);

        private void MoreActionsButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.DataContext is not OnlineWallpaperItem { IsDownloading: false })
                return;
            for (var parent = VisualTreeHelper.GetParent(button); parent != null; parent = VisualTreeHelper.GetParent(parent))
            {
                if (parent is UIElement element && element.ContextFlyout is { } flyout)
                {
                    flyout.ShowAt(button);
                    return;
                }
            }
        }

        private async void WallpaperGrid_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is OnlineWallpaperItem item)
                await OpenPreviewAsync(item);
        }

        private async void PreviewMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItem menuItem && menuItem.Tag is OnlineWallpaperItem item)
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

        private async void SetWallpaperMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItem menuItem && menuItem.Tag is OnlineWallpaperItem item)
                await viewModel.SetDownloadedWallpaperAsync(item);
        }

        private void Card_ContextRequested(object sender, ContextRequestedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: OnlineWallpaperItem { IsDownloading: true } })
                e.Handled = true;
        }

        private async void AboutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItem menuItem && menuItem.Tag is OnlineWallpaperItem item)
                await WallpaperAboutDialog.ShowAsync(XamlRoot, item, resources);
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

        private void CardVideo_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is not MediaPlayerElement element || element.Tag is CardVideoState ||
                element.DataContext is not OnlineWallpaperItem { IsVideo: true, IsUnavailable: false, HasMediaCandidates: true } item ||
                VisualTreeHelper.GetParent(element) is not Grid card || card.FindName("CardCover") is not Image cover)
                return;

            var player = new MediaPlayer { AutoPlay = false, IsMuted = true, IsLoopingEnabled = true };
            var state = new CardVideoState(element, cover, item, player);
            element.Tag = state;
            element.SetMediaPlayer(player);
            cardVideoStates.Add(player, state);
            player.MediaOpened += CardVideo_MediaOpened;
            player.MediaFailed += CardVideo_MediaFailed;
            PlayCardVideoCandidate(state);
        }

        private void CardVideo_Unloaded(object sender, RoutedEventArgs e)
        {
            if (sender is MediaPlayerElement element)
                StopCardVideo(element);
        }

        private void CardVideo_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs e)
        {
            if (sender is not MediaPlayerElement element || element.Tag is not CardVideoState state ||
                ReferenceEquals(state.Item, element.DataContext))
                return;

            StopCardVideo(element);
            if (element.IsLoaded)
                CardVideo_Loaded(element, null);
        }

        private void CardVideo_MediaOpened(MediaPlayer sender, object args)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (cardVideoStates.TryGetValue(sender, out var state))
                {
                    state.Cover.Visibility = Visibility.Collapsed;
                    state.Element.Visibility = Visibility.Visible;
                }
            });
        }

        private void CardVideo_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!cardVideoStates.TryGetValue(sender, out var state))
                    return;

                state.Cover.Visibility = Visibility.Visible;
                state.Element.Visibility = Visibility.Collapsed;
                if (++state.CandidateIndex < state.Item.MediaCandidates.Count)
                    PlayCardVideoCandidate(state);
                else
                {
                    sender.Pause();
                    sender.Source = null;
                }
            });
        }

        private static void PlayCardVideoCandidate(CardVideoState state)
        {
            state.Player.Source = MediaSource.CreateFromUri(state.Item.MediaCandidates[state.CandidateIndex]);
            state.Player.Play();
        }

        private void StopCardVideo(MediaPlayerElement element)
        {
            if (element.Tag is not CardVideoState state)
                return;

            element.Tag = null;
            cardVideoStates.Remove(state.Player);
            state.Player.MediaOpened -= CardVideo_MediaOpened;
            state.Player.MediaFailed -= CardVideo_MediaFailed;
            state.Player.Pause();
            state.Player.Source = null;
            element.SetMediaPlayer(null);
            element.Visibility = Visibility.Collapsed;
            state.Cover.Visibility = Visibility.Visible;
            state.Player.Dispose();
        }

        private void WallpaperGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            TryLoadMoreIfNeeded();
        }

        private void Toolbar_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateToolbarLayout();
        }

        private void UpdateToolbarLayout()
        {
            if (Toolbar.ActualWidth <= 0)
                return;
            var compact = Toolbar.ActualWidth < 850;
            if (isCompactToolbar == compact)
                return;

            isCompactToolbar = compact;
            Toolbar.RowDefinitions.Clear();
            Toolbar.ColumnDefinitions.Clear();
            Toolbar.RowSpacing = compact ? 8 : 0;
            if (compact)
            {
                Toolbar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Toolbar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetRow(SearchField, 0);
                Grid.SetColumn(SearchField, 0);
                Grid.SetColumnSpan(SearchField, 2);
                Grid.SetRow(ToolbarActions, 1);
                Grid.SetColumn(ToolbarActions, 0);
                Grid.SetColumnSpan(ToolbarActions, 2);
            }
            else
            {
                Toolbar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetRow(SearchField, 0);
                Grid.SetColumn(SearchField, 0);
                Grid.SetColumnSpan(SearchField, 1);
                Grid.SetRow(ToolbarActions, 0);
                Grid.SetColumn(ToolbarActions, 1);
                Grid.SetColumnSpan(ToolbarActions, 1);
            }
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

        private sealed class CardVideoState(MediaPlayerElement element, Image cover, OnlineWallpaperItem item, MediaPlayer player)
        {
            public MediaPlayerElement Element { get; } = element;
            public Image Cover { get; } = cover;
            public OnlineWallpaperItem Item { get; } = item;
            public MediaPlayer Player { get; } = player;
            public int CandidateIndex { get; set; }
        }
    }
}

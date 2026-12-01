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
        private readonly DispatcherTimer favoriteStatusTimer = new() { Interval = TimeSpan.FromSeconds(3) };
        private ScrollViewer favoritesScrollViewer;
        private OnlineWallpaperPreviewWindow previewWindow;
        private bool? isCompactToolbar;
        private bool isUpdatingTypeFilter;
        private bool isUpdatingSourceFilter;
        private bool hasSearchDraft;
        private bool isActive;
        private bool isLoadingMore;

        public FavoritesView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<FavoritesViewModel>();
            desktopCore = App.Services.GetRequiredService<IDesktopCoreClient>();
            resources = App.Services.GetRequiredService<IResourceService>();
            DataContext = viewModel;
            favoriteStatusTimer.Tick += FavoriteStatusTimer_Tick;
            hasSearchDraft = !string.IsNullOrEmpty(viewModel.SearchText);
            Loaded += FavoritesView_Loaded;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            isActive = true;
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            viewModel.OnNavigatedTo();
            if (!viewModel.CanUndoRemoval && !string.IsNullOrWhiteSpace(viewModel.FavoriteStatusText))
                favoriteStatusTimer.Start();
            base.OnNavigatedTo(e);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            isActive = false;
            viewModel.PropertyChanged -= ViewModel_PropertyChanged;
            favoriteStatusTimer.Stop();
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
            if (favoritesScrollViewer != null)
                favoritesScrollViewer.ViewChanged += FavoritesScrollViewer_ViewChanged;
            await viewModel.LoadInitialAsync();
            await TryLoadMoreIfNeededAsync();
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(viewModel.FavoriteStatusText))
            {
                favoriteStatusTimer.Stop();
                if (isActive && !viewModel.CanUndoRemoval && !string.IsNullOrWhiteSpace(viewModel.FavoriteStatusText))
                    favoriteStatusTimer.Start();
                return;
            }

            if (e.PropertyName == nameof(viewModel.IsLoading) && !viewModel.IsLoading)
                _ = TryLoadMoreIfNeededAsync();
        }

        private void FavoriteStatusTimer_Tick(object sender, object e)
        {
            favoriteStatusTimer.Stop();
            viewModel.FavoriteStatusText = string.Empty;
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
            viewModel.SubmitSearch(query);
            ResetScrollPosition();
            await TryLoadMoreIfNeededAsync();
        }

        private async void TypeFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (viewModel == null || isUpdatingTypeFilter || TypeFilter.SelectedItem is not ComboBoxItem item)
                return;
            var value = item.Tag?.ToString();
            viewModel.SetTypeFilter(value == "1" ? 1 : value == "2" ? 2 : (int?)null);
            ResetScrollPosition();
            await TryLoadMoreIfNeededAsync();
        }

        private async void SourceFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (viewModel == null || isUpdatingSourceFilter || SourceFilter.SelectedItem is not ComboBoxItem item)
                return;
            var value = item.Tag?.ToString();
            viewModel.SetSourceFilter(int.TryParse(value, out var source) ? source : (int?)null);
            ResetScrollPosition();
            await TryLoadMoreIfNeededAsync();
        }

        private async void ClearFiltersButton_Click(object sender, RoutedEventArgs e)
        {
            viewModel.ClearFilters();
            hasSearchDraft = false;
            isUpdatingTypeFilter = true;
            isUpdatingSourceFilter = true;
            TypeFilter.SelectedIndex = 0;
            SourceFilter.SelectedIndex = 0;
            isUpdatingTypeFilter = false;
            isUpdatingSourceFilter = false;
            ResetScrollPosition();
            await TryLoadMoreIfNeededAsync();
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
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

        private void FavoritesGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            _ = TryLoadMoreIfNeededAsync();
        }

        private void FavoritesScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            if (!e.IsIntermediate)
                _ = TryLoadMoreIfNeededAsync();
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

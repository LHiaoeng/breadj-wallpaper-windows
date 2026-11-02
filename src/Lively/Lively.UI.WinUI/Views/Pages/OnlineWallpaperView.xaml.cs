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
using System.Threading.Tasks;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class OnlineWallpaperView : Page
    {
        private readonly OnlineWallpaperViewModel viewModel;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IResourceService resources;
        private ScrollViewer wallpaperScrollViewer;
        private MainWindow mainWindow;
        private OnlineWallpaperPreviewWindow previewWindow;
        private bool? isCompactToolbar;
        private bool isUpdatingTypeFilter;
        private bool hasSearchDraft;

        public OnlineWallpaperView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<OnlineWallpaperViewModel>();
            desktopCore = App.Services.GetRequiredService<IDesktopCoreClient>();
            resources = App.Services.GetRequiredService<IResourceService>();
            DataContext = viewModel;
            hasSearchDraft = !string.IsNullOrEmpty(viewModel.SearchText);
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
            TypeFilter.SelectedIndex = 0;
            isUpdatingTypeFilter = false;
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
                Toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetRow(SearchField, 0);
                Grid.SetColumn(SearchField, 0);
                Grid.SetColumnSpan(SearchField, 3);
                Grid.SetRow(TypeFilter, 1);
                Grid.SetColumn(TypeFilter, 0);
                Grid.SetColumnSpan(TypeFilter, 1);
                Grid.SetRow(ClearFiltersButton, 1);
                Grid.SetColumn(ClearFiltersButton, 1);
                Grid.SetRow(RefreshButton, 1);
                Grid.SetColumn(RefreshButton, 2);
            }
            else
            {
                Toolbar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetRow(SearchField, 0);
                Grid.SetColumn(SearchField, 0);
                Grid.SetColumnSpan(SearchField, 1);
                Grid.SetRow(TypeFilter, 0);
                Grid.SetColumn(TypeFilter, 1);
                Grid.SetRow(ClearFiltersButton, 0);
                Grid.SetColumn(ClearFiltersButton, 2);
                Grid.SetRow(RefreshButton, 0);
                Grid.SetColumn(RefreshButton, 3);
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
    }
}

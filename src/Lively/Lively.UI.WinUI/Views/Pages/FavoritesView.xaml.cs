using Lively.Common.Services;
using Lively.UI.Shared.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class FavoritesView : Page
    {
        private readonly FavoritesViewModel viewModel;
        private MainWindow mainWindow;

        public FavoritesView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<FavoritesViewModel>();
            DataContext = viewModel;
            Loaded += FavoritesView_Loaded;
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            viewModel.OnNavigatedFrom();
            if (mainWindow != null)
                mainWindow.Activated -= MainWindow_Activated;
            base.OnNavigatedFrom(e);
        }

        private async void FavoritesView_Loaded(object sender, RoutedEventArgs e)
        {
            mainWindow = App.Services.GetRequiredService<MainWindow>();
            mainWindow.Activated += MainWindow_Activated;
            await viewModel.LoadInitialAsync();
        }

        private async void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated)
                await viewModel.RefreshFromBackgroundAsync();
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.RefreshAsync();
        }

        private async void LoadMoreButton_Click(object sender, RoutedEventArgs e)
        {
            await viewModel.LoadMoreCommand.ExecuteAsync(null);
        }

        private async void RemoveFavoriteButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is OnlineWallpaperItem item)
                await viewModel.RemoveFavoriteAsync(item);
        }

        private void CoverImage_ImageFailed(object sender, ExceptionRoutedEventArgs e)
        {
            if (sender is Image image && image.DataContext is OnlineWallpaperItem item)
                item.TryNextPoster();
        }
    }
}

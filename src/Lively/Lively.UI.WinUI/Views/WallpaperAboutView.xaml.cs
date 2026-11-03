using Lively.UI.Shared.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using Windows.System;

namespace Lively.UI.WinUI.Views
{
    public sealed partial class WallpaperAboutView : UserControl
    {
        public WallpaperAboutView()
        {
            InitializeComponent();
        }

        private async void SourceLinkButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is LibraryAboutViewModel viewModel && viewModel.SourceUrl != null)
                await Launcher.LaunchUriAsync(viewModel.SourceUrl);
        }

        private async void CopyrightLinkButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is LibraryAboutViewModel viewModel && viewModel.CopyrightLink != null)
                await Launcher.LaunchUriAsync(viewModel.CopyrightLink);
        }
    }
}

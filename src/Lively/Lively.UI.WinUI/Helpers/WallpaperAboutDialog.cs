using Lively.Common.Services;
using Lively.UI.Shared.ViewModels;
using Lively.UI.WinUI.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Threading.Tasks;

namespace Lively.UI.WinUI.Helpers
{
    internal static class WallpaperAboutDialog
    {
        public static async Task ShowAsync(XamlRoot xamlRoot, OnlineWallpaperItem item, IResourceService resources)
        {
            var viewModel = new LibraryAboutViewModel(item, resources);
            await Create(xamlRoot, viewModel, resources).ShowAsync();
        }

        public static ContentDialog Create(XamlRoot xamlRoot, LibraryAboutViewModel viewModel, IResourceService resources)
        {
            return new ContentDialog
            {
                Title = CreateTitle(resources.GetString("AboutMenu/Text"), "\uE946"),
                Content = new WallpaperAboutView { DataContext = viewModel },
                PrimaryButtonText = resources.GetString("TextOK"),
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = xamlRoot
            };
        }

        public static Grid CreateTitle(string text, string glyph)
        {
            var title = new TextBlock
            {
                Text = text,
                FontSize = 24,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.WrapWholeWords,
                VerticalAlignment = VerticalAlignment.Top
            };
            var header = new Grid
            {
                ColumnSpacing = 8,
                VerticalAlignment = VerticalAlignment.Top
            };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.Children.Add(new FontIcon { Glyph = glyph, FontSize = 20, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(title, 1);
            header.Children.Add(title);
            return header;
        }
    }
}

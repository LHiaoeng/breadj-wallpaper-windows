using Lively.Common.Services;
using Lively.UI.Shared.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Threading.Tasks;
using Windows.System;

namespace Lively.UI.WinUI.Helpers
{
    internal static class OnlineWallpaperAboutDialog
    {
        public static async Task ShowAsync(XamlRoot xamlRoot, OnlineWallpaperItem item, IResourceService resources)
        {
            var content = new StackPanel { Spacing = 8, MaxWidth = 560 };
            if (item.HasDescription)
                AddText(content, item.Description);
            if (item.HasSource)
                AddField(content, resources.GetString("OnlineWallpaperSourceLabel/Text"), item.SourceName);
            if (item.HasCopyright)
                AddField(content, resources.GetString("OnlineWallpaperCopyrightLabel/Text"), item.Copyright);
            if (item.HasLaunchTime)
                AddField(content, resources.GetString("OnlineWallpaperLaunchTimeLabel/Text"), item.LaunchTime);
            if (item.TitleLink != null)
                AddLink(content, resources.GetString("OnlineWallpaperTitleLink/Content"), item.TitleLink);
            if (item.CopyrightLink != null)
                AddLink(content, resources.GetString("OnlineWallpaperCopyrightLink/Content"), item.CopyrightLink);

            await new ContentDialog
            {
                Title = item.Title,
                Content = content,
                PrimaryButtonText = resources.GetString("TextOk"),
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = xamlRoot
            }.ShowAsync();
        }

        private static void AddField(Panel content, string label, string value) => AddText(content, $"{label} {value}");

        private static void AddText(Panel content, string value)
        {
            content.Children.Add(new TextBlock { Text = value, TextWrapping = TextWrapping.WrapWholeWords });
        }

        private static void AddLink(Panel content, string label, System.Uri uri)
        {
            var button = new HyperlinkButton { Content = label };
            button.Click += async (_, _) => await Launcher.LaunchUriAsync(uri);
            content.Children.Add(button);
        }
    }
}

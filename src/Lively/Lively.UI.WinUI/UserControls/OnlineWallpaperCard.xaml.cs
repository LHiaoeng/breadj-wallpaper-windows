using Lively.UI.Shared.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.ComponentModel;
using System.Numerics;
using System.Threading.Tasks;

namespace Lively.UI.WinUI.UserControls
{
    public enum OnlineWallpaperCardAction
    {
        Favorite,
        Download,
        CancelDownload,
        SetWallpaper,
        Preview,
        About,
        ShowOnDisk,
        Redownload
    }

    public sealed class OnlineWallpaperCardActionEventArgs(OnlineWallpaperItem item, OnlineWallpaperCardAction action) : EventArgs
    {
        public OnlineWallpaperItem Item { get; } = item;
        public OnlineWallpaperCardAction Action { get; } = action;
    }

    public sealed partial class OnlineWallpaperCard : UserControl
    {
        private long favoriteAnimationGeneration;
        private OnlineWallpaperItem observedItem;
        private bool isCardHovered;
        private bool isFavoriteFocused;

        public OnlineWallpaperCard()
        {
            InitializeComponent();
        }

        public event EventHandler<OnlineWallpaperCardActionEventArgs> ActionRequested;

        private void Card_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs e)
        {
            AttachObservedItem(DataContext as OnlineWallpaperItem);
            ResetHoverVisual();
        }

        private void Card_Unloaded(object sender, RoutedEventArgs e)
        {
            AttachObservedItem(null);
            isFavoriteFocused = false;
            ResetHoverVisual();
        }

        private void CardRoot_PointerEntered(object sender, PointerRoutedEventArgs e) => SetHoverVisual(true);

        private void CardRoot_PointerExited(object sender, PointerRoutedEventArgs e) => SetHoverVisual(false);

        private void FavoriteButton_GotFocus(object sender, RoutedEventArgs e)
        {
            isFavoriteFocused = true;
            UpdateFavoriteButtonOpacity();
        }

        private void FavoriteButton_LostFocus(object sender, RoutedEventArgs e)
        {
            isFavoriteFocused = false;
            UpdateFavoriteButtonOpacity();
        }

        private void AttachObservedItem(OnlineWallpaperItem nextItem)
        {
            if (ReferenceEquals(observedItem, nextItem))
                return;
            if (observedItem != null)
                observedItem.PropertyChanged -= ObservedItem_PropertyChanged;
            observedItem = nextItem;
            if (observedItem != null)
                observedItem.PropertyChanged += ObservedItem_PropertyChanged;
        }

        private void ObservedItem_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(OnlineWallpaperItem.IsFavorite))
                UpdateFavoriteButtonOpacity();
        }

        private void ResetHoverVisual()
        {
            SetHoverVisual(false);
            favoriteAnimationGeneration++;
            FavoriteIconHost.Scale = Vector3.One;
        }

        private void SetHoverVisual(bool isHovered)
        {
            isCardHovered = isHovered;
            HoverOverlay.Opacity = isHovered ? 1 : 0;
            HoverBorder.Opacity = isHovered ? 1 : 0;
            UpdateFavoriteButtonOpacity();
        }

        private void UpdateFavoriteButtonOpacity()
        {
            FavoriteButton.Opacity = (observedItem?.IsFavorite == true || isCardHovered || isFavoriteFocused)
                ? 1.0
                : 0.0;
        }

        private async void FavoriteButton_Click(object sender, RoutedEventArgs e)
        {
            var generation = ++favoriteAnimationGeneration;
            FavoriteIconHost.Scale = new Vector3(1.22f, 1.22f, 1f);
            RaiseAction(OnlineWallpaperCardAction.Favorite);
            await Task.Delay(110);
            if (generation == favoriteAnimationGeneration && IsLoaded)
                FavoriteIconHost.Scale = Vector3.One;
        }

        private void FavoriteMenuItem_Click(object sender, RoutedEventArgs e) => RaiseAction(OnlineWallpaperCardAction.Favorite);

        private void DownloadMenuItem_Click(object sender, RoutedEventArgs e) => RaiseAction(OnlineWallpaperCardAction.Download);
        private void RedownloadMenuItem_Click(object sender, RoutedEventArgs e) => RaiseAction(OnlineWallpaperCardAction.Redownload);

        private void CancelDownloadButton_Click(object sender, RoutedEventArgs e) => RaiseAction(OnlineWallpaperCardAction.CancelDownload);

        private void SetWallpaperMenuItem_Click(object sender, RoutedEventArgs e) => RaiseAction(OnlineWallpaperCardAction.SetWallpaper);

        private void PreviewMenuItem_Click(object sender, RoutedEventArgs e) => RaiseAction(OnlineWallpaperCardAction.Preview);

        private void AboutMenuItem_Click(object sender, RoutedEventArgs e) => RaiseAction(OnlineWallpaperCardAction.About);

        private void ShowOnDiskMenuItem_Click(object sender, RoutedEventArgs e) => RaiseAction(OnlineWallpaperCardAction.ShowOnDisk);

        private void MoreActionsButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is OnlineWallpaperItem { IsDownloading: false })
                CardRoot.ContextFlyout.ShowAt(button);
        }

        private void Card_ContextRequested(object sender, ContextRequestedEventArgs e)
        {
            if (DataContext is OnlineWallpaperItem { IsDownloading: true })
                e.Handled = true;
        }

        private void CoverImage_ImageFailed(object sender, ExceptionRoutedEventArgs e)
        {
            if (DataContext is OnlineWallpaperItem item)
                item.TryNextPoster();
        }

        private void RaiseAction(OnlineWallpaperCardAction action)
        {
            if (DataContext is OnlineWallpaperItem item)
                ActionRequested?.Invoke(this, new OnlineWallpaperCardActionEventArgs(item, action));
        }
    }
}

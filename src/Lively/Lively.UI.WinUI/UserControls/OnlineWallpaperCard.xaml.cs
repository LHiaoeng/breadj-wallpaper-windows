using Lively.UI.Shared.ViewModels;
using Lively.UI.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.ComponentModel;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Windows.UI.ViewManagement;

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
        private static readonly UISettings UiSettings = new();
        private static readonly AccessibilitySettings AccessibilitySettings = new();
        private readonly OnlineWallpaperCoverLoader coverLoader;
        private CancellationTokenSource coverLoadCts;
        private long coverLoadGeneration;
        private long favoriteAnimationGeneration;
        private OnlineWallpaperItem observedItem;
        private bool isCardHovered;
        private bool isFavoriteFocused;
        private bool isApplyingLoadedPoster;

        public OnlineWallpaperCard()
        {
            InitializeComponent();
            coverLoader = App.Services.GetRequiredService<OnlineWallpaperCoverLoader>();
        }

        public event EventHandler<OnlineWallpaperCardActionEventArgs> ActionRequested;

        private void Card_Loaded(object sender, RoutedEventArgs e)
        {
            AttachObservedItem(DataContext as OnlineWallpaperItem);
            UpdateFavoriteButtonOpacity();
            SyncCoverImageState();
        }

        private void Card_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs e)
        {
            CancelPendingCoverLoad();
            AttachObservedItem(DataContext as OnlineWallpaperItem);
            ResetHoverVisual();
            if (IsLoaded)
                SyncCoverImageState();
        }

        private void Card_Unloaded(object sender, RoutedEventArgs e)
        {
            CancelPendingCoverLoad();
            CoverFadeInStoryboard.Stop();
            AttachObservedItem(null);
            isFavoriteFocused = false;
            CoverShimmer.IsActive = false;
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
            if (isApplyingLoadedPoster)
                return;
            if (string.IsNullOrEmpty(e.PropertyName) ||
                e.PropertyName == nameof(OnlineWallpaperItem.PosterImage) ||
                e.PropertyName == nameof(OnlineWallpaperItem.HasCoverVisual) ||
                e.PropertyName == nameof(OnlineWallpaperItem.IsDownloading))
                SyncCoverImageState();
        }

        private void CancelPendingCoverLoad()
        {
            coverLoadGeneration++;
            var cts = coverLoadCts;
            coverLoadCts = null;
            if (cts != null)
            {
                try
                {
                    cts.Cancel();
                }
                catch
                {
                }
            }
        }

        private void SyncCoverImageState()
        {
            if (!IsLoaded)
                return;

            CancelPendingCoverLoad();
            CoverFadeInStoryboard.Stop();

            if (observedItem == null || observedItem.IsDownloading)
            {
                CardCover.Opacity = observedItem?.PosterImage != null ? 1 : 0;
                CoverGradient.Opacity = 1;
                CoverShimmer.IsActive = false;
                VisualStateManager.GoToState(this, "CoverVisual", false);
                return;
            }

            if (observedItem.HasCoverVisual && observedItem.PosterImage != null)
            {
                CardCover.Opacity = 1;
                CoverGradient.Opacity = 1;
                CoverShimmer.IsActive = false;
                VisualStateManager.GoToState(this, "CoverVisual", false);
                return;
            }

            if (observedItem.HasCoverVisual)
            {
                CardCover.Opacity = 0;
                CoverGradient.Opacity = 0;
                CoverShimmer.IsActive = false;
                VisualStateManager.GoToState(this, "LoadingVisual", false);
                CoverShimmer.IsActive = true;
                _ = LoadCoverForItemAsync(observedItem);
                return;
            }

            CardCover.Opacity = 0;
            CoverGradient.Opacity = 0;
            CoverShimmer.IsActive = false;
            VisualStateManager.GoToState(this, "PlaceholderVisual", false);
        }

        private async Task LoadCoverForItemAsync(OnlineWallpaperItem item)
        {
            var generation = ++coverLoadGeneration;
            using var cts = new CancellationTokenSource();
            coverLoadCts = cts;

            try
            {
                var candidates = item.PosterCandidates.ToArray();
                var (bitmap, fromCache) = await coverLoader.LoadCoverAsync(candidates, cts.Token);
                if (cts.IsCancellationRequested || generation != coverLoadGeneration || !IsLoaded || !ReferenceEquals(observedItem, item))
                    return;

                if (bitmap != null)
                {
                    try
                    {
                        isApplyingLoadedPoster = true;
                        item.SetLoadedPoster(bitmap);
                    }
                    finally
                    {
                        isApplyingLoadedPoster = false;
                    }

                    CoverFadeInStoryboard.Stop();
                    CoverShimmer.IsActive = false;
                    VisualStateManager.GoToState(this, "CoverVisual", false);
                    var animate = !fromCache && UiSettings.AnimationsEnabled && !AccessibilitySettings.HighContrast;
                    if (animate)
                    {
                        CoverFadeInStoryboard.Begin();
                    }
                    else
                    {
                        CardCover.Opacity = 1;
                        CoverGradient.Opacity = 1;
                    }
                }
                else
                {
                    try
                    {
                        isApplyingLoadedPoster = true;
                        item.MarkCoverLoadFailed();
                    }
                    finally
                    {
                        isApplyingLoadedPoster = false;
                    }

                    CoverShimmer.IsActive = false;
                    VisualStateManager.GoToState(this, "PlaceholderVisual", false);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
            }
            finally
            {
                if (ReferenceEquals(coverLoadCts, cts))
                    coverLoadCts = null;
            }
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

        private void RaiseAction(OnlineWallpaperCardAction action)
        {
            if (DataContext is OnlineWallpaperItem item)
                ActionRequested?.Invoke(this, new OnlineWallpaperCardActionEventArgs(item, action));
        }
    }
}

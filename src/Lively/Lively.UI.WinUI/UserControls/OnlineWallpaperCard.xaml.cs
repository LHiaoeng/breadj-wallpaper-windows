using Lively.UI.Shared.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using Windows.Media.Core;
using Windows.Media.Playback;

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
        ShowOnDisk
    }

    public sealed class OnlineWallpaperCardActionEventArgs(OnlineWallpaperItem item, OnlineWallpaperCardAction action) : EventArgs
    {
        public OnlineWallpaperItem Item { get; } = item;
        public OnlineWallpaperCardAction Action { get; } = action;
    }

    public sealed partial class OnlineWallpaperCard : UserControl
    {
        private MediaPlayer cardVideoPlayer;
        private OnlineWallpaperItem cardVideoItem;
        private int candidateIndex;

        public OnlineWallpaperCard()
        {
            InitializeComponent();
        }

        public event EventHandler<OnlineWallpaperCardActionEventArgs> ActionRequested;

        private void Card_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs e)
        {
            StopCardVideo();
            if (IsLoaded)
                StartCardVideo();
        }

        private void Card_Loaded(object sender, RoutedEventArgs e) => StartCardVideo();

        private void Card_Unloaded(object sender, RoutedEventArgs e) => StopCardVideo();

        private void StartCardVideo()
        {
            if (cardVideoPlayer != null ||
                DataContext is not OnlineWallpaperItem { IsVideo: true, IsUnavailable: false, HasMediaCandidates: true } item)
                return;

            cardVideoItem = item;
            candidateIndex = 0;
            cardVideoPlayer = new MediaPlayer { AutoPlay = false, IsMuted = true, IsLoopingEnabled = true };
            cardVideoPlayer.MediaOpened += CardVideo_MediaOpened;
            cardVideoPlayer.MediaFailed += CardVideo_MediaFailed;
            CardVideo.SetMediaPlayer(cardVideoPlayer);
            PlayCardVideoCandidate();
        }

        private void StopCardVideo()
        {
            if (cardVideoPlayer == null)
                return;

            cardVideoPlayer.MediaOpened -= CardVideo_MediaOpened;
            cardVideoPlayer.MediaFailed -= CardVideo_MediaFailed;
            cardVideoPlayer.Pause();
            cardVideoPlayer.Source = null;
            cardVideoPlayer.Dispose();
            cardVideoPlayer = null;
            cardVideoItem = null;
            CardVideo.SetMediaPlayer(null);
            CardVideo.Visibility = Visibility.Collapsed;
            CardCover.Visibility = Visibility.Visible;
        }

        private void CardVideo_MediaOpened(MediaPlayer sender, object args)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!ReferenceEquals(sender, cardVideoPlayer))
                    return;
                CardCover.Visibility = Visibility.Collapsed;
                CardVideo.Visibility = Visibility.Visible;
            });
        }

        private void CardVideo_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!ReferenceEquals(sender, cardVideoPlayer))
                    return;

                CardCover.Visibility = Visibility.Visible;
                CardVideo.Visibility = Visibility.Collapsed;
                if (cardVideoItem != null && ++candidateIndex < cardVideoItem.MediaCandidates.Count)
                    PlayCardVideoCandidate();
                else
                {
                    sender.Pause();
                    sender.Source = null;
                }
            });
        }

        private void PlayCardVideoCandidate()
        {
            cardVideoPlayer.Source = MediaSource.CreateFromUri(cardVideoItem.MediaCandidates[candidateIndex]);
            cardVideoPlayer.Play();
        }

        private void FavoriteButton_Click(object sender, RoutedEventArgs e) => RaiseAction(OnlineWallpaperCardAction.Favorite);

        private void FavoriteMenuItem_Click(object sender, RoutedEventArgs e) => RaiseAction(OnlineWallpaperCardAction.Favorite);

        private void DownloadMenuItem_Click(object sender, RoutedEventArgs e) => RaiseAction(OnlineWallpaperCardAction.Download);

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

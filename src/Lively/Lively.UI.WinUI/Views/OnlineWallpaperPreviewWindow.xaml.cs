using Lively.Common.Services;
using Lively.UI.Shared.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using Windows.Media.Core;
using Windows.Media.Playback;
using WinUIEx;

namespace Lively.UI.WinUI.Views
{
    public sealed partial class OnlineWallpaperPreviewWindow : WindowEx
    {
        private readonly IReadOnlyList<Uri> mediaCandidates;
        private readonly bool isVideo;
        private MediaPlayer videoPlayer;
        private int candidateIndex;
        private bool hasStartedVideo;

        public OnlineWallpaperPreviewWindow(OnlineWallpaperItem item, IResourceService resources)
        {
            if (item == null)
                throw new ArgumentNullException(nameof(item));
            InitializeComponent();
            Title = item.Title;
            ErrorText.Text = resources.GetString("OnlineWallpaperPreviewFailed");
            RetryButton.Content = resources.GetString("OnlineWallpaperRetryPreview/Content");
            PlayButtonText.Text = resources.GetString("OnlineWallpaperPlay/Content");
            mediaCandidates = item.MediaCandidates.ToArray();
            isVideo = item.IsVideo;

            if (isVideo)
            {
                VideoStage.Visibility = Visibility.Visible;
                VideoPoster.Source = item.PosterImage;
                videoPlayer = new MediaPlayer { AutoPlay = false, IsMuted = false };
                videoPlayer.MediaFailed += VideoPlayer_MediaFailed;
                VideoPreview.SetMediaPlayer(videoPlayer);
            }
            else if (mediaCandidates.Count > 0)
            {
                StillImage.Visibility = Visibility.Visible;
                ShowImageCandidate();
            }
            else
            {
                ShowError();
            }

            Closed += OnlineWallpaperPreviewWindow_Closed;
        }

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            hasStartedVideo = true;
            TryPlayVideo();
        }

        private void RetryButton_Click(object sender, RoutedEventArgs e)
        {
            candidateIndex = 0;
            ErrorPanel.Visibility = Visibility.Collapsed;
            if (isVideo)
            {
                VideoStage.Visibility = Visibility.Visible;
                PlayButton.Visibility = Visibility.Visible;
                hasStartedVideo = true;
                TryPlayVideo();
            }
            else
            {
                StillImage.Visibility = Visibility.Visible;
                ShowImageCandidate();
            }
        }

        private void StillImage_ImageFailed(object sender, ExceptionRoutedEventArgs e)
        {
            candidateIndex++;
            ShowImageCandidate();
        }

        private void VideoPlayer_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                candidateIndex++;
                TryPlayVideo();
            });
        }

        private void ShowImageCandidate()
        {
            if (candidateIndex >= mediaCandidates.Count)
            {
                ShowError();
                return;
            }
            StillImage.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(mediaCandidates[candidateIndex]);
        }

        private void TryPlayVideo()
        {
            if (videoPlayer == null || candidateIndex >= mediaCandidates.Count)
            {
                ShowError();
                return;
            }
            videoPlayer.Source = MediaSource.CreateFromUri(mediaCandidates[candidateIndex]);
            if (hasStartedVideo)
            {
                PlayButton.Visibility = Visibility.Collapsed;
                videoPlayer.Play();
            }
        }

        private void ShowError()
        {
            ErrorPanel.Visibility = Visibility.Visible;
            PlayButton.Visibility = isVideo && !hasStartedVideo && mediaCandidates.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnlineWallpaperPreviewWindow_Closed(object sender, WindowEventArgs args)
        {
            if (videoPlayer == null)
                return;
            videoPlayer.MediaFailed -= VideoPlayer_MediaFailed;
            videoPlayer.Pause();
            videoPlayer.Source = null;
            VideoPreview.SetMediaPlayer(null);
            videoPlayer.Dispose();
            videoPlayer = null;
        }
    }
}

using Lively.Common.Services;
using Lively.UI.Shared.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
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
        private readonly DispatcherTimer loadTimeout = new() { Interval = TimeSpan.FromSeconds(15) };
        private MediaPlayer videoPlayer;
        private int candidateIndex;
        private bool isClosed;

        public OnlineWallpaperPreviewWindow(OnlineWallpaperItem item, IResourceService resources)
        {
            if (item == null)
                throw new ArgumentNullException(nameof(item));
            InitializeComponent();
            loadTimeout.Tick += LoadTimeout_Tick;
            Title = item.Title;
            AutomationProperties.SetName(StillImage, item.Title);
            AutomationProperties.SetName(VideoPoster, item.Title);
            PlayVideoText.Text = resources.GetString("OnlineWallpaperPlay/Content");
            AutomationProperties.SetName(PlayVideoButton, PlayVideoText.Text);
            LoadingText.Text = resources.GetString("OnlineWallpaperPreviewLoading");
            ErrorText.Text = resources.GetString("OnlineWallpaperPreviewFailed");
            RetryButton.Content = resources.GetString("OnlineWallpaperRetryPreview/Content");
            mediaCandidates = item.MediaCandidates.ToArray();
            isVideo = item.IsVideo;

            if (isVideo && mediaCandidates.Count > 0)
            {
                VideoStage.Visibility = Visibility.Visible;
                VideoPoster.Source = item.PosterImage;
                PlayVideoButton.Visibility = Visibility.Visible;
            }
            else if (!isVideo && mediaCandidates.Count > 0)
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

        private void PlayVideoButton_Click(object sender, RoutedEventArgs e)
        {
            if (isClosed)
                return;
            PlayVideoButton.Visibility = Visibility.Collapsed;
            VideoPreview.Visibility = Visibility.Visible;
            EnsureVideoPlayer();
            TryPlayVideo();
        }

        private void RetryButton_Click(object sender, RoutedEventArgs e)
        {
            if (isClosed)
                return;
            candidateIndex = 0;
            ErrorPanel.Visibility = Visibility.Collapsed;
            if (isVideo)
            {
                VideoStage.Visibility = Visibility.Visible;
                VideoPoster.Visibility = Visibility.Visible;
                PlayVideoButton.Visibility = Visibility.Collapsed;
                VideoPreview.Visibility = Visibility.Visible;
                EnsureVideoPlayer();
                TryPlayVideo();
            }
            else
            {
                StillImage.Visibility = Visibility.Visible;
                ShowImageCandidate();
            }
        }

        private void EnsureVideoPlayer()
        {
            if (videoPlayer != null)
                return;
            videoPlayer = new MediaPlayer { AutoPlay = false, IsMuted = false, IsLoopingEnabled = true };
            videoPlayer.MediaOpened += VideoPlayer_MediaOpened;
            videoPlayer.MediaFailed += VideoPlayer_MediaFailed;
            VideoPreview.SetMediaPlayer(videoPlayer);
        }

        private void StillImage_ImageFailed(object sender, ExceptionRoutedEventArgs e)
        {
            if (isClosed)
                return;
            candidateIndex++;
            ShowImageCandidate();
        }

        private void StillImage_ImageOpened(object sender, RoutedEventArgs e) => StopLoading();

        private void VideoPlayer_MediaOpened(MediaPlayer sender, object args)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (isClosed)
                    return;
                StopLoading();
                VideoPoster.Visibility = Visibility.Collapsed;
            });
        }

        private void VideoPlayer_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (isClosed)
                    return;
                candidateIndex++;
                TryPlayVideo();
            });
        }

        private void ShowImageCandidate()
        {
            if (isClosed)
                return;
            if (candidateIndex >= mediaCandidates.Count)
            {
                ShowError();
                return;
            }
            BeginLoading();
            StillImage.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(mediaCandidates[candidateIndex]);
        }

        private void TryPlayVideo()
        {
            if (isClosed)
                return;
            if (videoPlayer == null || candidateIndex >= mediaCandidates.Count)
            {
                ShowError();
                return;
            }
            BeginLoading();
            videoPlayer.Source = MediaSource.CreateFromUri(mediaCandidates[candidateIndex]);
            videoPlayer.Play();
        }

        private void ShowError()
        {
            if (isClosed)
                return;
            StopLoading();
            PlayVideoButton.Visibility = Visibility.Collapsed;
            VideoPreview.Visibility = Visibility.Collapsed;
            ErrorPanel.Visibility = Visibility.Visible;
        }

        private void BeginLoading()
        {
            if (isClosed)
                return;
            ErrorPanel.Visibility = Visibility.Collapsed;
            LoadingPanel.Visibility = Visibility.Visible;
            loadTimeout.Stop();
            loadTimeout.Start();
        }

        private void StopLoading()
        {
            if (isClosed)
                return;
            loadTimeout.Stop();
            LoadingPanel.Visibility = Visibility.Collapsed;
            ErrorPanel.Visibility = Visibility.Collapsed;
        }

        private void LoadTimeout_Tick(object sender, object e) => ShowError();

        private void OnlineWallpaperPreviewWindow_Closed(object sender, WindowEventArgs args)
        {
            isClosed = true;
            loadTimeout.Stop();
            loadTimeout.Tick -= LoadTimeout_Tick;
            if (videoPlayer == null)
                return;
            videoPlayer.MediaOpened -= VideoPlayer_MediaOpened;
            videoPlayer.MediaFailed -= VideoPlayer_MediaFailed;
            videoPlayer.Pause();
            videoPlayer.Source = null;
            VideoPreview.SetMediaPlayer(null);
            videoPlayer.Dispose();
            videoPlayer = null;
        }
    }
}

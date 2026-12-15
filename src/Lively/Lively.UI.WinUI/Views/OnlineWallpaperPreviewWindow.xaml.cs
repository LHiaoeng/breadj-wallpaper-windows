using Lively.Common;
using Lively.Common.Helpers;
using Lively.Common.Services;
using Lively.UI.Shared.Helpers;
using Lively.UI.Shared.ViewModels;
using Lively.UI.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.UI;
using WinUIEx;

namespace Lively.UI.WinUI.Views
{
    public sealed partial class OnlineWallpaperPreviewWindow : WindowEx
    {
        private const long NativeDecodeStallTimeoutMs = 1500;
        private readonly IReadOnlyList<Uri> mediaCandidates;
        private readonly bool isVideo;
        private readonly DispatcherTimer loadTimeout = new() { Interval = TimeSpan.FromSeconds(15) };
        private readonly DispatcherTimer nativeFrameCheckTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
        private MediaPlayer videoPlayer;
        private WebView2 webVideoPreview;
        private Task<bool> webViewInitTask;
        private int candidateIndex;
        private int playbackAttemptId;
        private int activeNativeAttemptId;
        private long nativePlayingSinceTick;
        private bool usingWebViewFallback;
        private bool webViewEventsAttached;
        private bool isClosed;
        private CancellationTokenSource posterLoadCts;

        public OnlineWallpaperPreviewWindow(OnlineWallpaperItem item, IResourceService resources)
        {
            if (item == null)
                throw new ArgumentNullException(nameof(item));
            InitializeComponent();
            loadTimeout.Tick += LoadTimeout_Tick;
            nativeFrameCheckTimer.Tick += NativeFrameCheckTimer_Tick;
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
                if (item.PosterImage == null && item.HasCoverVisual)
                    _ = LoadVideoPosterAsync(item);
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
            VideoPreview.Opacity = 0;
            EnsureVideoPlayer();
            TryPlayVideo();
        }

        private void RetryButton_Click(object sender, RoutedEventArgs e)
        {
            if (isClosed)
                return;
            playbackAttemptId++;
            candidateIndex = 0;
            usingWebViewFallback = false;
            nativeFrameCheckTimer.Stop();
            nativePlayingSinceTick = 0;
            DisposeVideoPlayer();
            StopWebViewPlayback();
            ErrorPanel.Visibility = Visibility.Collapsed;
            if (isVideo)
            {
                VideoStage.Visibility = Visibility.Visible;
                VideoPoster.Visibility = Visibility.Visible;
                PlayVideoButton.Visibility = Visibility.Collapsed;
                VideoPreview.Visibility = Visibility.Visible;
                VideoPreview.Opacity = 0;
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

        private void DisposeVideoPlayer()
        {
            nativeFrameCheckTimer.Stop();
            nativePlayingSinceTick = 0;
            if (videoPlayer == null)
                return;
            var player = videoPlayer;
            videoPlayer = null;
            player.MediaOpened -= VideoPlayer_MediaOpened;
            player.MediaFailed -= VideoPlayer_MediaFailed;
            player.Pause();
            player.Source = null;
            VideoPreview.SetMediaPlayer(null);
            player.Dispose();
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
            var expectedAttempt = Volatile.Read(ref activeNativeAttemptId);
            DispatcherQueue.TryEnqueue(() =>
            {
                if (isClosed || usingWebViewFallback || !ReferenceEquals(sender, videoPlayer) || expectedAttempt != playbackAttemptId)
                    return;
                nativePlayingSinceTick = 0;
                nativeFrameCheckTimer.Start();
                CheckNativePlaybackProgress();
            });
        }

        private void NativeFrameCheckTimer_Tick(object sender, object e) => CheckNativePlaybackProgress();

        private void CheckNativePlaybackProgress()
        {
            if (isClosed || usingWebViewFallback || videoPlayer == null)
            {
                nativeFrameCheckTimer.Stop();
                return;
            }

            var session = videoPlayer.PlaybackSession;
            if (session.Position > TimeSpan.Zero)
            {
                nativeFrameCheckTimer.Stop();
                StopLoading();
                VideoPreview.Opacity = 1;
                VideoPoster.Visibility = Visibility.Collapsed;
                return;
            }

            if (session.PlaybackState == MediaPlaybackState.Playing)
            {
                if (nativePlayingSinceTick == 0)
                    nativePlayingSinceTick = Environment.TickCount64;
                if (Environment.TickCount64 - nativePlayingSinceTick >= NativeDecodeStallTimeoutMs)
                {
                    nativeFrameCheckTimer.Stop();
                    if (!usingWebViewFallback && WebViewUtil.IsWebView2Available())
                    {
                        SwitchToWebViewFallback();
                    }
                    else
                    {
                        candidateIndex++;
                        TryPlayVideo();
                    }
                }
            }
            else if (session.PlaybackState == MediaPlaybackState.Buffering)
            {
                nativePlayingSinceTick = 0;
            }
        }

        private void VideoPlayer_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            var expectedAttempt = Volatile.Read(ref activeNativeAttemptId);
            DispatcherQueue.TryEnqueue(() =>
            {
                if (isClosed || usingWebViewFallback || !ReferenceEquals(sender, videoPlayer) || expectedAttempt != playbackAttemptId)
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
            if (videoPlayer == null)
            {
                ShowError();
                return;
            }
            if (candidateIndex >= mediaCandidates.Count)
            {
                if (!usingWebViewFallback && WebViewUtil.IsWebView2Available())
                {
                    SwitchToWebViewFallback();
                    return;
                }

                ShowError();
                return;
            }
            nativeFrameCheckTimer.Stop();
            nativePlayingSinceTick = 0;
            var attemptId = ++playbackAttemptId;
            Volatile.Write(ref activeNativeAttemptId, attemptId);
            BeginLoading();
            videoPlayer.Source = MediaSource.CreateFromUri(mediaCandidates[candidateIndex]);
            videoPlayer.Play();
        }

        private void SwitchToWebViewFallback()
        {
            nativeFrameCheckTimer.Stop();
            DisposeVideoPlayer();
            VideoPreview.Visibility = Visibility.Collapsed;
            VideoPreview.Opacity = 0;
            usingWebViewFallback = true;
            candidateIndex = 0;
            _ = TryPlayVideoInWebViewAsync();
        }

        private async Task TryPlayVideoInWebViewAsync()
        {
            if (isClosed)
                return;
            if (candidateIndex >= mediaCandidates.Count)
            {
                ShowError();
                return;
            }

            var attemptId = ++playbackAttemptId;
            var uri = mediaCandidates[candidateIndex];
            BeginLoading();
            if (webVideoPreview != null)
            {
                webVideoPreview.Visibility = Visibility.Visible;
                webVideoPreview.Opacity = 0;
                webVideoPreview.IsHitTestVisible = false;
            }

            var initialized = await EnsureWebVideoPreviewAsync();
            if (isClosed || attemptId != playbackAttemptId)
                return;
            if (!initialized || webVideoPreview?.CoreWebView2 == null)
            {
                ShowError();
                return;
            }

            try
            {
                var stageCssColor = FormatCssColor(GetStageBackgroundColor());
                webVideoPreview.NavigateToString(BuildWebVideoHtml(uri, attemptId, stageCssColor));
            }
            catch
            {
                if (!isClosed && attemptId == playbackAttemptId)
                    ShowError();
            }
        }

        private async Task<bool> EnsureWebVideoPreviewAsync()
        {
            if (isClosed)
                return false;

            if (webVideoPreview?.CoreWebView2 != null && webViewEventsAttached)
                return true;

            if (webViewInitTask != null)
                return await webViewInitTask;

            var initTask = InitializeWebVideoPreviewCoreAsync();
            webViewInitTask = initTask;
            var result = await initTask;
            if (!result && ReferenceEquals(webViewInitTask, initTask))
                webViewInitTask = null;
            return result;
        }

        private async Task<bool> InitializeWebVideoPreviewCoreAsync()
        {
            if (isClosed)
                return false;

            try
            {
                var stageColor = GetStageBackgroundColor();
                if (webVideoPreview == null)
                {
                    webVideoPreview = new WebView2
                    {
                        Visibility = Visibility.Visible,
                        Opacity = 0,
                        IsHitTestVisible = false,
                        DefaultBackgroundColor = stageColor
                    };
                    var insertIndex = VideoStage.Children.IndexOf(VideoPreview);
                    if (insertIndex >= 0)
                        VideoStage.Children.Insert(insertIndex + 1, webVideoPreview);
                    else
                        VideoStage.Children.Add(webVideoPreview);
                }

                if (webVideoPreview.CoreWebView2 == null)
                {
                    var userDataFolder = ResolveWebView2UserDataFolder();
                    Directory.CreateDirectory(userDataFolder);
                    var options = new CoreWebView2EnvironmentOptions
                    {
                        AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required --disable-features=HardwareMediaKeyHandling"
                    };
                    var env = await CoreWebView2Environment.CreateWithOptionsAsync(null, userDataFolder, options);
                    if (isClosed)
                    {
                        DisposeWebVideoPreview();
                        return false;
                    }

                    await webVideoPreview.EnsureCoreWebView2Async(env);
                    if (isClosed)
                    {
                        DisposeWebVideoPreview();
                        return false;
                    }
                }

                var core = webVideoPreview?.CoreWebView2;
                if (core == null)
                    return false;

                if (!webViewEventsAttached)
                {
                    core.Settings.AreDefaultContextMenusEnabled = false;
                    core.Settings.AreDevToolsEnabled = false;
                    core.Settings.IsStatusBarEnabled = false;
                    core.Settings.IsBuiltInErrorPageEnabled = false;
                    core.NewWindowRequested += CoreWebView2_NewWindowRequested;
                    core.DownloadStarting += CoreWebView2_DownloadStarting;
                    core.NavigationStarting += CoreWebView2_NavigationStarting;
                    core.WebMessageReceived += CoreWebView2_WebMessageReceived;
                    webViewEventsAttached = true;
                }

                return true;
            }
            catch
            {
                if (isClosed)
                    DisposeWebVideoPreview();
                return false;
            }
        }

        private static string ResolveWebView2UserDataFolder()
        {
            var baseDir = Constants.CommonPaths.TempWebView2Dir;
            if (PackageUtil.IsRunningAsPackaged)
            {
                try
                {
                    baseDir = PackageUtil.ValidateAndResolvePath(baseDir);
                }
                catch
                {
                    // Fall back to default path if packaged path resolution fails.
                }
            }
            return Path.Combine(baseDir, "OnlinePreview");
        }

        private Color GetStageBackgroundColor()
        {
            return ((Content as Grid)?.Background as SolidColorBrush)?.Color ?? Colors.Transparent;
        }

        private static string FormatCssColor(Color color)
        {
            return string.Format(CultureInfo.InvariantCulture, "rgb({0}, {1}, {2})", color.R, color.G, color.B);
        }

        private static string BuildBlankPreviewHtml(string stageCssColor)
        {
            return $"<!doctype html><html><body style=\"margin:0;background:{stageCssColor};\"></body></html>";
        }

        private void CoreWebView2_NewWindowRequested(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args)
        {
            args.Handled = true;
        }

        private void CoreWebView2_DownloadStarting(CoreWebView2 sender, CoreWebView2DownloadStartingEventArgs args)
        {
            args.Cancel = true;
        }

        private void CoreWebView2_NavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
        {
            if (string.IsNullOrEmpty(args.Uri))
                return;
            if (!string.Equals(args.Uri, "about:blank", StringComparison.OrdinalIgnoreCase) &&
                !args.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                args.Cancel = true;
            }
        }

        private void CoreWebView2_WebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            if (isClosed)
                return;

            string message;
            try
            {
                message = args.TryGetWebMessageAsString();
            }
            catch
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(message))
                return;

            var separator = message.IndexOf(':');
            if (separator <= 0 || !int.TryParse(message.Substring(separator + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                return;
            if (id != playbackAttemptId)
                return;

            var status = message.Substring(0, separator);
            if (string.Equals(status, "ready", StringComparison.Ordinal))
            {
                StopLoading();
                VideoPoster.Visibility = Visibility.Collapsed;
                if (webVideoPreview != null)
                {
                    webVideoPreview.Visibility = Visibility.Visible;
                    webVideoPreview.Opacity = 1;
                    webVideoPreview.IsHitTestVisible = true;
                    try
                    {
                        _ = webVideoPreview.CoreWebView2?.ExecuteScriptAsync(
                            "var p=document.getElementById('player'); if(p && p.paused) { var r=p.play(); if(r && r.catch) r.catch(function(){}); }");
                    }
                    catch
                    {
                        // Ignore script errors if WebView2 is tearing down.
                    }
                }
            }
            else if (string.Equals(status, "error", StringComparison.Ordinal))
            {
                if (webVideoPreview != null)
                {
                    webVideoPreview.Opacity = 0;
                    webVideoPreview.IsHitTestVisible = false;
                }
                candidateIndex++;
                _ = TryPlayVideoInWebViewAsync();
            }
        }

        private static string BuildWebVideoHtml(Uri mediaUri, int attemptId, string stageCssColor)
        {
            var serializedUrl = JsonConvert.SerializeObject(mediaUri.AbsoluteUri);
            var idText = attemptId.ToString(CultureInfo.InvariantCulture);
            return $@"<!doctype html>
<html>
<head>
<meta charset=""utf-8"">
<style>
html, body {{ margin: 0; padding: 0; width: 100%; height: 100%; background: {stageCssColor}; overflow: hidden; display: flex; align-items: center; justify-content: center; }}
video {{ width: 100%; height: 100%; object-fit: contain; background: {stageCssColor}; outline: none; }}
</style>
</head>
<body>
<video id=""player"" controls autoplay loop playsinline controlsList=""nodownload noplaybackrate"" disablePictureInPicture></video>
<script>
(function() {{
    var player = document.getElementById('player');
    var reported = false;
    function post(kind) {{
        if (reported) return;
        reported = true;
        if (window.chrome && window.chrome.webview) {{
            window.chrome.webview.postMessage(kind + ':{idText}');
        }}
    }}
    player.addEventListener('loadeddata', function() {{
        if (player.videoWidth > 0 && player.videoHeight > 0) {{
            post('ready');
            var promise = player.play();
            if (promise && typeof promise.catch === 'function') {{
                promise.catch(function() {{}});
            }}
        }} else {{
            post('error');
        }}
    }}, {{ once: true }});
    player.addEventListener('error', function() {{
        post('error');
    }}, {{ once: true }});
    player.src = {serializedUrl};
}})();
</script>
</body>
</html>";
        }

        private void StopWebViewPlayback()
        {
            if (webVideoPreview == null)
                return;
            webVideoPreview.Opacity = 0;
            webVideoPreview.IsHitTestVisible = false;
            webVideoPreview.Visibility = Visibility.Collapsed;
            try
            {
                if (webVideoPreview.CoreWebView2 != null)
                    webVideoPreview.NavigateToString(BuildBlankPreviewHtml(FormatCssColor(GetStageBackgroundColor())));
            }
            catch
            {
                // Ignore cleanup errors when WebView2 is closing or uninitialized.
            }
        }

        private void DisposeWebVideoPreview()
        {
            webViewInitTask = null;
            if (webVideoPreview == null)
                return;

            var control = webVideoPreview;
            webVideoPreview = null;
            var attached = webViewEventsAttached;
            webViewEventsAttached = false;

            try
            {
                var core = control.CoreWebView2;
                if (core != null && attached)
                {
                    core.NewWindowRequested -= CoreWebView2_NewWindowRequested;
                    core.DownloadStarting -= CoreWebView2_DownloadStarting;
                    core.NavigationStarting -= CoreWebView2_NavigationStarting;
                    core.WebMessageReceived -= CoreWebView2_WebMessageReceived;
                }
            }
            catch
            {
                // Ignore if CoreWebView2 is already disposed.
            }

            try
            {
                control.Close();
            }
            catch
            {
                // Ignore close errors during window teardown.
            }

            VideoStage.Children.Remove(control);
        }

        private void ShowError()
        {
            if (isClosed)
                return;
            nativeFrameCheckTimer.Stop();
            StopLoading();
            PlayVideoButton.Visibility = Visibility.Collapsed;
            VideoPreview.Visibility = Visibility.Collapsed;
            VideoPreview.Opacity = 0;
            if (webVideoPreview != null)
            {
                webVideoPreview.Opacity = 0;
                webVideoPreview.IsHitTestVisible = false;
                webVideoPreview.Visibility = Visibility.Collapsed;
            }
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

        private void LoadTimeout_Tick(object sender, object e)
        {
            if (isClosed)
                return;
            playbackAttemptId++;
            DisposeVideoPlayer();
            StopWebViewPlayback();
            ShowError();
        }

        private async Task LoadVideoPosterAsync(OnlineWallpaperItem item)
        {
            using var cts = new CancellationTokenSource();
            posterLoadCts = cts;
            try
            {
                var candidates = item.PosterCandidates.ToArray();
                var coverLoader = App.Services.GetRequiredService<OnlineWallpaperCoverLoader>();
                var (bitmap, _) = await coverLoader.LoadCoverAsync(candidates, cts.Token);
                if (isClosed || cts.IsCancellationRequested || bitmap == null)
                    return;

                item.SetLoadedPoster(bitmap);
                VideoPoster.Source = bitmap;
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
            }
            finally
            {
                if (ReferenceEquals(posterLoadCts, cts))
                    posterLoadCts = null;
            }
        }

        private void OnlineWallpaperPreviewWindow_Closed(object sender, WindowEventArgs args)
        {
            isClosed = true;
            var cts = posterLoadCts;
            posterLoadCts = null;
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
            playbackAttemptId++;
            loadTimeout.Stop();
            loadTimeout.Tick -= LoadTimeout_Tick;
            nativeFrameCheckTimer.Stop();
            nativeFrameCheckTimer.Tick -= NativeFrameCheckTimer_Tick;
            DisposeWebVideoPreview();
            DisposeVideoPlayer();
        }
    }
}

using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using System;
using System.Numerics;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace Lively.UI.WinUI.UserControls
{
    public sealed partial class ShimmerOverlay : UserControl
    {
        private static readonly UISettings UiSettings = new();
        private static readonly AccessibilitySettings AccessibilitySettings = new();

        public static readonly DependencyProperty IsActiveProperty =
            DependencyProperty.Register(
                nameof(IsActive),
                typeof(bool),
                typeof(ShimmerOverlay),
                new PropertyMetadata(false, OnIsActiveChanged));

        public static readonly DependencyProperty DelayMsProperty =
            DependencyProperty.Register(
                nameof(DelayMs),
                typeof(int),
                typeof(ShimmerOverlay),
                new PropertyMetadata(0));

        private DispatcherQueueTimer delayTimer;
        private bool isAnimating;
        private bool isTranslationEnabled;

        public ShimmerOverlay()
        {
            InitializeComponent();
        }

        public bool IsActive
        {
            get => (bool)GetValue(IsActiveProperty);
            set => SetValue(IsActiveProperty, value);
        }

        public int DelayMs
        {
            get => (int)GetValue(DelayMsProperty);
            set => SetValue(DelayMsProperty, value);
        }

        private static void OnIsActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ShimmerOverlay overlay)
                overlay.UpdateAnimationState();
        }

        private void ShimmerOverlay_Loaded(object sender, RoutedEventArgs e)
        {
            EnsureTranslationEnabled();
            UpdateClip();
            UpdateAnimationState();
        }

        private void ShimmerOverlay_Unloaded(object sender, RoutedEventArgs e)
        {
            StopAnimation();
            if (delayTimer != null)
            {
                delayTimer.Tick -= DelayTimer_Tick;
                delayTimer = null;
            }
        }

        private void ShimmerOverlay_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateClip();
            if (isAnimating)
            {
                StartAnimation();
            }
            else if (IsActive && IsLoaded && delayTimer?.IsRunning != true)
            {
                UpdateAnimationState();
            }
        }

        private void EnsureTranslationEnabled()
        {
            if (isTranslationEnabled)
                return;
            ElementCompositionPreview.SetIsTranslationEnabled(ShimmerBand, true);
            isTranslationEnabled = true;
        }

        private void UpdateClip()
        {
            ShimmerClip.Rect = new Rect(
                0,
                0,
                Math.Max(0, ShimmerRoot.ActualWidth),
                Math.Max(0, ShimmerRoot.ActualHeight));
        }

        private void UpdateAnimationState()
        {
            if (!IsActive || !IsLoaded)
            {
                StopAnimation();
                return;
            }

            if (!UiSettings.AnimationsEnabled || AccessibilitySettings.HighContrast)
            {
                StopAnimation();
                return;
            }

            if (ShimmerRoot.ActualWidth <= 0)
                return;

            if (DelayMs > 0 && !isAnimating)
            {
                if (delayTimer == null)
                {
                    delayTimer = DispatcherQueue.CreateTimer();
                    delayTimer.IsRepeating = false;
                    delayTimer.Tick += DelayTimer_Tick;
                }

                if (!delayTimer.IsRunning)
                {
                    delayTimer.Interval = TimeSpan.FromMilliseconds(DelayMs);
                    delayTimer.Start();
                }

                return;
            }

            StartAnimation();
        }

        private void DelayTimer_Tick(DispatcherQueueTimer sender, object args)
        {
            sender.Stop();
            StartAnimation();
        }

        private void StartAnimation()
        {
            if (!IsActive || !IsLoaded || ShimmerRoot.ActualWidth <= 0 ||
                !UiSettings.AnimationsEnabled || AccessibilitySettings.HighContrast)
            {
                StopAnimation();
                return;
            }

            EnsureTranslationEnabled();
            var hostWidth = (float)ShimmerRoot.ActualWidth;
            var bandWidth = MathF.Max(120f, hostWidth * 0.65f);
            if (double.IsNaN(ShimmerBand.Width) || Math.Abs(ShimmerBand.Width - bandWidth) > 1.0)
                ShimmerBand.Width = bandWidth;
            ShimmerBand.Opacity = 1;

            var bandVisual = ElementCompositionPreview.GetElementVisual(ShimmerBand);
            var compositor = bandVisual.Compositor;
            var animation = compositor.CreateScalarKeyFrameAnimation();
            var easing = compositor.CreateCubicBezierEasingFunction(new Vector2(0.4f, 0f), new Vector2(0.2f, 1f));
            animation.InsertKeyFrame(0f, -bandWidth);
            animation.InsertKeyFrame(1f, hostWidth, easing);
            animation.Duration = TimeSpan.FromMilliseconds(1400);
            animation.IterationBehavior = AnimationIterationBehavior.Forever;

            bandVisual.StartAnimation("Translation.X", animation);
            isAnimating = true;
        }

        private void StopAnimation()
        {
            delayTimer?.Stop();
            if (isAnimating)
            {
                var bandVisual = ElementCompositionPreview.GetElementVisual(ShimmerBand);
                bandVisual.StopAnimation("Translation.X");
                bandVisual.Properties.InsertVector3("Translation", Vector3.Zero);
                isAnimating = false;
            }

            ShimmerBand.Opacity = 0;
        }
    }
}

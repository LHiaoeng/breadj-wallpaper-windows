using Lively.Common.Helpers;
using Lively.Common.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using System;
using Windows.ApplicationModel.DataTransfer;

namespace Lively.UI.WinUI.UserControls
{
    public sealed partial class MiniProgramQrControl : UserControl
    {
        public static readonly DependencyProperty IsHorizontalProperty = DependencyProperty.Register(
            nameof(IsHorizontal), typeof(bool), typeof(MiniProgramQrControl),
            new PropertyMetadata(false, (sender, _) => ((MiniProgramQrControl)sender).UpdateLayoutMode()));

        public static readonly DependencyProperty ShowTitleProperty = DependencyProperty.Register(
            nameof(ShowTitle), typeof(bool), typeof(MiniProgramQrControl),
            new PropertyMetadata(true, (sender, _) => ((MiniProgramQrControl)sender).UpdateTitleVisibility()));

        private readonly IResourceService resources;
        private readonly DispatcherQueueTimer copyFeedbackTimer;

        public MiniProgramQrControl()
        {
            InitializeComponent();
            resources = App.Services.GetRequiredService<IResourceService>();
            copyFeedbackTimer = DispatcherQueue.CreateTimer();
            copyFeedbackTimer.Interval = TimeSpan.FromSeconds(2);
            copyFeedbackTimer.IsRepeating = false;
            copyFeedbackTimer.Tick += (_, _) => ResetCopyState();

            ToolTipService.SetToolTip(CopyButton, resources.GetString("MiniProgramCopyTooltip"));
            ResetCopyState();
        }

        public bool IsHorizontal
        {
            get => (bool)GetValue(IsHorizontalProperty);
            set => SetValue(IsHorizontalProperty, value);
        }

        public bool ShowTitle
        {
            get => (bool)GetValue(ShowTitleProperty);
            set => SetValue(ShowTitleProperty, value);
        }

        public void ResetCopyState()
        {
            copyFeedbackTimer.Stop();
            var tooltip = resources.GetString("MiniProgramCopyTooltip");
            ToolTipService.SetToolTip(CopyButton, tooltip);
            SetCopyState("\uE8C8", "MiniProgramCopyName");
            AutomationProperties.SetName(CopyButton, tooltip);
        }

        private void Control_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateLayoutMode();
            ResetCopyState();
        }

        private void Control_Unloaded(object sender, RoutedEventArgs e) => ResetCopyState();

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            copyFeedbackTimer.Stop();
            var data = new DataPackage();
            data.SetText(EcosystemLinks.MiniProgramSearchName);
            try
            {
                Clipboard.SetContent(data);
            }
            catch (Exception)
            {
                SetCopyState("\uE783", "MiniProgramCopyFailed");
                copyFeedbackTimer.Start();
                return;
            }

            SetCopyState("\uE73E", "MiniProgramCopied");
            copyFeedbackTimer.Start();
        }

        private void SetCopyState(string glyph, string resourceKey)
        {
            CopyIcon.Glyph = glyph;
            CopyLabel.Text = resources.GetString(resourceKey);
            AutomationProperties.SetName(CopyButton, CopyLabel.Text);
        }

        private void UpdateLayoutMode()
        {
            var horizontal = IsHorizontal;
            RootGrid.RowSpacing = horizontal ? 0 : 12;
            Grid.SetColumnSpan(QuietZone, horizontal ? 1 : 2);
            QuietZone.HorizontalAlignment = horizontal ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            QuietZone.Padding = new Thickness(horizontal ? 8 : 10);
            Grid.SetRow(Details, horizontal ? 0 : 1);
            Grid.SetColumn(Details, horizontal ? 1 : 0);
            Grid.SetColumnSpan(Details, horizontal ? 1 : 2);
            QrImage.Width = QrImage.Height = horizontal ? 128 : 160;
            QrBitmap.DecodePixelWidth = horizontal ? 256 : 320;
            Title.TextAlignment = Description.TextAlignment = horizontal ? TextAlignment.Left : TextAlignment.Center;
            Description.Text = resources.GetString(horizontal ? "MiniProgramSearchGuidance" : "MiniProgramDescription/Text");
            CopyButton.HorizontalAlignment = horizontal ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        }

        private void UpdateTitleVisibility() => Title.Visibility = ShowTitle ? Visibility.Visible : Visibility.Collapsed;
    }
}

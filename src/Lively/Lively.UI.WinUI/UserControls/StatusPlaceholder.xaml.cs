using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Lively.UI.WinUI.UserControls
{
    public sealed partial class StatusPlaceholder : UserControl
    {
        public static readonly DependencyProperty GlyphProperty =
            DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(StatusPlaceholder),
                new PropertyMetadata("\uE946"));

        public static readonly DependencyProperty ToneProperty =
            DependencyProperty.Register(nameof(Tone), typeof(string), typeof(StatusPlaceholder),
                new PropertyMetadata("Neutral", OnVisualPropertyChanged));

        public static readonly DependencyProperty TitleProperty =
            DependencyProperty.Register(nameof(Title), typeof(string), typeof(StatusPlaceholder),
                new PropertyMetadata(string.Empty));

        public static readonly DependencyProperty DescriptionProperty =
            DependencyProperty.Register(nameof(Description), typeof(string), typeof(StatusPlaceholder),
                new PropertyMetadata(string.Empty, OnVisualPropertyChanged));

        public static readonly DependencyProperty ActionContentProperty =
            DependencyProperty.Register(nameof(ActionContent), typeof(object), typeof(StatusPlaceholder),
                new PropertyMetadata(null, OnVisualPropertyChanged));

        public StatusPlaceholder()
        {
            InitializeComponent();
        }

        public string Glyph
        {
            get => (string)GetValue(GlyphProperty);
            set => SetValue(GlyphProperty, value);
        }

        public string Tone
        {
            get => (string)GetValue(ToneProperty);
            set => SetValue(ToneProperty, value);
        }

        public string Title
        {
            get => (string)GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }

        public string Description
        {
            get => (string)GetValue(DescriptionProperty);
            set => SetValue(DescriptionProperty, value);
        }

        public object ActionContent
        {
            get => GetValue(ActionContentProperty);
            set => SetValue(ActionContentProperty, value);
        }

        private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is StatusPlaceholder control)
                control.UpdateVisualState();
        }

        private void StatusPlaceholder_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateVisualState();
        }

        private void UpdateVisualState()
        {
            var toneState = Tone switch
            {
                "Brand" => "Brand",
                "Warning" => "Warning",
                _ => "Neutral"
            };
            VisualStateManager.GoToState(this, toneState, false);

            DescriptionText.Visibility = string.IsNullOrWhiteSpace(Description)
                ? Visibility.Collapsed
                : Visibility.Visible;
            ActionPresenter.Visibility = ActionContent != null
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }
}

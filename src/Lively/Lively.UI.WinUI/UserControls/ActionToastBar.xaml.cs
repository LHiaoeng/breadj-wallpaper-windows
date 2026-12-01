using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.Windows.Input;

namespace Lively.UI.WinUI.UserControls
{
    public sealed partial class ActionToastBar : UserControl
    {
        public static readonly DependencyProperty IsOpenProperty =
            DependencyProperty.Register(nameof(IsOpen), typeof(bool), typeof(ActionToastBar),
                new PropertyMetadata(false, OnVisualPropertyChanged));

        public static readonly DependencyProperty MessageProperty =
            DependencyProperty.Register(nameof(Message), typeof(string), typeof(ActionToastBar),
                new PropertyMetadata(string.Empty));

        public static readonly DependencyProperty SeverityProperty =
            DependencyProperty.Register(nameof(Severity), typeof(string), typeof(ActionToastBar),
                new PropertyMetadata("Informational", OnVisualPropertyChanged));

        public static readonly DependencyProperty ActionTextProperty =
            DependencyProperty.Register(nameof(ActionText), typeof(string), typeof(ActionToastBar),
                new PropertyMetadata(string.Empty, OnVisualPropertyChanged));

        public static readonly DependencyProperty ActionCommandProperty =
            DependencyProperty.Register(nameof(ActionCommand), typeof(ICommand), typeof(ActionToastBar),
                new PropertyMetadata(null));

        public static readonly DependencyProperty HasActionProperty =
            DependencyProperty.Register(nameof(HasAction), typeof(bool), typeof(ActionToastBar),
                new PropertyMetadata(false, OnVisualPropertyChanged));

        public static readonly DependencyProperty IsUndoActionProperty =
            DependencyProperty.Register(nameof(IsUndoAction), typeof(bool), typeof(ActionToastBar),
                new PropertyMetadata(false, OnVisualPropertyChanged));

        public event EventHandler CloseRequested;
        public event EventHandler PointerPauseChanged;

        public ActionToastBar()
        {
            InitializeComponent();
        }

        public bool IsOpen
        {
            get => (bool)GetValue(IsOpenProperty);
            set => SetValue(IsOpenProperty, value);
        }

        public string Message
        {
            get => (string)GetValue(MessageProperty);
            set => SetValue(MessageProperty, value);
        }

        public string Severity
        {
            get => (string)GetValue(SeverityProperty);
            set => SetValue(SeverityProperty, value);
        }

        public string ActionText
        {
            get => (string)GetValue(ActionTextProperty);
            set => SetValue(ActionTextProperty, value);
        }

        public ICommand ActionCommand
        {
            get => (ICommand)GetValue(ActionCommandProperty);
            set => SetValue(ActionCommandProperty, value);
        }

        public bool HasAction
        {
            get => (bool)GetValue(HasActionProperty);
            set => SetValue(HasActionProperty, value);
        }

        public bool IsUndoAction
        {
            get => (bool)GetValue(IsUndoActionProperty);
            set => SetValue(IsUndoActionProperty, value);
        }

        public bool IsPointerOverToast { get; private set; }

        public void AttachShadowReceiver(UIElement receiver)
        {
            if (receiver != null && !ToastShadow.Receivers.Contains(receiver))
                ToastShadow.Receivers.Add(receiver);
        }

        private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ActionToastBar control)
                control.UpdateVisualState();
        }

        private void ActionToastBar_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateVisualState();
        }

        private void ActionToastBar_Unloaded(object sender, RoutedEventArgs e)
        {
            SetPointerOver(false);
        }

        private void UpdateVisualState()
        {
            ToastRoot.Visibility = IsOpen ? Visibility.Visible : Visibility.Collapsed;
            if (!IsOpen)
                SetPointerOver(false);

            var severityState = Severity switch
            {
                "Success" => "Success",
                "Warning" => "Warning",
                "Error" => "Error",
                _ => "Informational"
            };
            VisualStateManager.GoToState(this, severityState, false);

            var showAction = HasAction && !string.IsNullOrWhiteSpace(ActionText);
            ActionHost.Visibility = showAction ? Visibility.Visible : Visibility.Collapsed;
            UndoActionButton.Visibility = showAction && IsUndoAction ? Visibility.Visible : Visibility.Collapsed;
            PrimaryActionButton.Visibility = showAction && !IsUndoAction ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ToastRoot_PointerEntered(object sender, PointerRoutedEventArgs e) => SetPointerOver(true);

        private void ToastRoot_PointerExited(object sender, PointerRoutedEventArgs e) => SetPointerOver(false);

        private void SetPointerOver(bool isOver)
        {
            if (IsPointerOverToast == isOver)
                return;
            IsPointerOverToast = isOver;
            PointerPauseChanged?.Invoke(this, EventArgs.Empty);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}

using Lively.Common.Services;
using Lively.UI.Shared.ViewModels;
using Lively.UI.WinUI.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.ComponentModel;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class ClientAccountView : UserControl
    {
        private readonly ClientAccountViewModel viewModel;
        private bool isPasswordPanelOpen;
        private bool isSignOutConfirmOpen;

        public ClientAccountView()
        {
            InitializeComponent();
            viewModel = App.Services.GetRequiredService<ClientAccountViewModel>();
            DataContext = viewModel;
            UpdatePresentation();
        }

        private void ClientAccountView_Loaded(object sender, RoutedEventArgs e)
        {
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            viewModel.PasswordChangeCompleted += ViewModel_PasswordChangeCompleted;
            UpdatePresentation();
            _ = viewModel.RestoreAsync();
        }

        private void ClientAccountView_Unloaded(object sender, RoutedEventArgs e)
        {
            ClearSensitiveInputs();
            viewModel.PropertyChanged -= ViewModel_PropertyChanged;
            viewModel.PasswordChangeCompleted -= ViewModel_PasswordChangeCompleted;
        }

        public void ClearSensitiveInputs()
        {
            isPasswordPanelOpen = false;
            viewModel.NewPassword = string.Empty;
            viewModel.ConfirmPassword = string.Empty;
            NewPasswordBox.Password = string.Empty;
            ConfirmPasswordBox.Password = string.Empty;
            PasswordMismatchBanner.Visibility = Visibility.Collapsed;
            UpdatePresentation();
        }

        private void ChangePasswordButton_Click(object sender, RoutedEventArgs e)
        {
            if (viewModel.IsBusy || !viewModel.IsSignedIn)
                return;

            ClearSensitiveInputs();
            viewModel.ClearStatus();
            isPasswordPanelOpen = true;
            UpdatePresentation();
            NewPasswordBox.Focus(FocusState.Programmatic);
        }

        private async void SignOutButton_Click(object sender, RoutedEventArgs e)
        {
            if (isSignOutConfirmOpen || viewModel.IsBusy || !viewModel.IsSignedIn)
                return;

            isSignOutConfirmOpen = true;
            try
            {
                var resources = App.Services.GetRequiredService<IResourceService>();
                var mainWindow = App.Services.GetRequiredService<MainWindow>();
                var xamlRoot = mainWindow.Content?.XamlRoot ?? XamlRoot;
                if (xamlRoot == null)
                    return;

                var theme = (mainWindow.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default;
                var dialog = new ContentDialog
                {
                    Title = resources.GetString("ClientAccountSignOutConfirmTitle"),
                    Content = new TextBlock
                    {
                        Text = resources.GetString("ClientAccountSignOutConfirmMessage"),
                        TextWrapping = TextWrapping.WrapWholeWords
                    },
                    PrimaryButtonText = resources.GetString("ClientAccountSignOut/Content"),
                    CloseButtonText = resources.GetString("Cancel/Content"),
                    DefaultButton = ContentDialogButton.Close,
                    RequestedTheme = theme,
                    XamlRoot = xamlRoot
                };
                if (Application.Current.Resources.TryGetValue("BreadJDestructiveButtonStyle", out var styleObj)
                    && styleObj is Style destructiveStyle)
                {
                    dialog.PrimaryButtonStyle = destructiveStyle;
                }

                var result = await dialog.ShowAsyncQueue();
                if (result == ContentDialogResult.Primary && viewModel.IsSignedIn && !viewModel.IsBusy)
                    await viewModel.SignOutCommand.ExecuteAsync(null);
            }
            finally
            {
                isSignOutConfirmOpen = false;
            }
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (viewModel.IsBusy)
                return;

            ClearSensitiveInputs();
            viewModel.ClearStatus();
            ChangePasswordButton.Focus(FocusState.Programmatic);
        }

        private void UpdatePasswordButton_Click(object sender, RoutedEventArgs e)
        {
            if (viewModel.IsBusy)
                return;

            PasswordMismatchBanner.Visibility = Visibility.Collapsed;
            if (string.IsNullOrWhiteSpace(NewPasswordBox.Password)
                || !string.Equals(NewPasswordBox.Password, ConfirmPasswordBox.Password, StringComparison.Ordinal))
            {
                PasswordMismatchBanner.Visibility = Visibility.Visible;
                ConfirmPasswordBox.Focus(FocusState.Programmatic);
                return;
            }

            viewModel.NewPassword = NewPasswordBox.Password;
            viewModel.ConfirmPassword = ConfirmPasswordBox.Password;
            viewModel.ChangePasswordCommand.Execute(null);
        }

        private void NewPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            viewModel.NewPassword = NewPasswordBox.Password;
            PasswordMismatchBanner.Visibility = Visibility.Collapsed;
        }

        private void ConfirmPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            viewModel.ConfirmPassword = ConfirmPasswordBox.Password;
            PasswordMismatchBanner.Visibility = Visibility.Collapsed;
        }

        private void ViewModel_PasswordChangeCompleted(object sender, EventArgs e)
        {
            ClearSensitiveInputs();
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ClientAccountViewModel.NewPassword) && string.IsNullOrEmpty(viewModel.NewPassword))
                NewPasswordBox.Password = string.Empty;
            if (e.PropertyName == nameof(ClientAccountViewModel.ConfirmPassword) && string.IsNullOrEmpty(viewModel.ConfirmPassword))
                ConfirmPasswordBox.Password = string.Empty;

            UpdatePresentation();
        }

        private void UpdatePresentation()
        {
            AccountPanel.Visibility = isPasswordPanelOpen ? Visibility.Collapsed : Visibility.Visible;
            PasswordPanel.Visibility = isPasswordPanelOpen ? Visibility.Visible : Visibility.Collapsed;
            BackButton.IsEnabled = !viewModel.IsBusy;
            UpdatePasswordButton.IsEnabled = !viewModel.IsBusy;

            if (isPasswordPanelOpen)
                return;

            GuestPanel.Visibility = !viewModel.IsSignedIn && !viewModel.IsWaitingForBrowser
                ? Visibility.Visible
                : Visibility.Collapsed;
            WaitingPanel.Visibility = viewModel.IsWaitingForBrowser && !viewModel.IsSignedIn
                ? Visibility.Visible
                : Visibility.Collapsed;
            SignedInPanel.Visibility = viewModel.IsSignedIn ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}

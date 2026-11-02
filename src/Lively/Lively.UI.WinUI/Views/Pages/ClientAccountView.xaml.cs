using Lively.UI.Shared.ViewModels;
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
            PasswordMismatchText.Visibility = Visibility.Collapsed;
            UpdatePresentation();
        }

        private void ChangePasswordButton_Click(object sender, RoutedEventArgs e)
        {
            if (viewModel.IsBusy || !viewModel.IsSignedIn)
                return;

            ClearSensitiveInputs();
            viewModel.StatusText = string.Empty;
            isPasswordPanelOpen = true;
            UpdatePresentation();
            NewPasswordBox.Focus(FocusState.Programmatic);
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (viewModel.IsBusy)
                return;

            ClearSensitiveInputs();
            viewModel.StatusText = string.Empty;
            ChangePasswordButton.Focus(FocusState.Programmatic);
        }

        private void UpdatePasswordButton_Click(object sender, RoutedEventArgs e)
        {
            if (viewModel.IsBusy)
                return;

            PasswordMismatchText.Visibility = Visibility.Collapsed;
            if (string.IsNullOrWhiteSpace(NewPasswordBox.Password)
                || !string.Equals(NewPasswordBox.Password, ConfirmPasswordBox.Password, StringComparison.Ordinal))
            {
                PasswordMismatchText.Visibility = Visibility.Visible;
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
            PasswordMismatchText.Visibility = Visibility.Collapsed;
        }

        private void ConfirmPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            viewModel.ConfirmPassword = ConfirmPasswordBox.Password;
            PasswordMismatchText.Visibility = Visibility.Collapsed;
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

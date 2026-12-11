using Lively.Common.Services;
using Lively.UI.Shared.ViewModels;
using Lively.UI.WinUI.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.ComponentModel;
using Windows.System;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class ClientAccountView : UserControl
    {
        private readonly ClientAccountViewModel viewModel;
        private bool isChangePasswordDialogOpen;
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
            UpdatePresentation();
            _ = viewModel.RestoreAsync();
        }

        private void ClientAccountView_Unloaded(object sender, RoutedEventArgs e)
        {
            ClearSensitiveInputs();
            viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        }

        public void ClearSensitiveInputs()
        {
            viewModel.NewPassword = string.Empty;
            viewModel.ConfirmPassword = string.Empty;
        }

        private async void ChangePasswordButton_Click(object sender, RoutedEventArgs e)
        {
            if (isChangePasswordDialogOpen || viewModel.IsBusy || !viewModel.IsSignedIn)
                return;

            isChangePasswordDialogOpen = true;
            try
            {
                var resources = App.Services.GetRequiredService<IResourceService>();
                var mainWindow = App.Services.GetRequiredService<MainWindow>();
                mainWindow.HideClientAccountFlyout();

                var xamlRoot = mainWindow.Content?.XamlRoot ?? XamlRoot;
                if (xamlRoot == null)
                    return;

                var theme = (mainWindow.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default;
                var isSubmitting = false;
                var passwordChanged = false;
                var showPolicyError = false;

                var descriptionText = new TextBlock
                {
                    Text = resources.GetString("ClientAccountPasswordChangeDescription"),
                    TextWrapping = TextWrapping.WrapWholeWords
                };
                if (Application.Current.Resources.TryGetValue("CaptionTextBlockStyle", out var captionStyleObj)
                    && captionStyleObj is Style captionStyle)
                {
                    descriptionText.Style = captionStyle;
                }
                if (Application.Current.Resources.TryGetValue("TextFillColorSecondaryBrush", out var secondaryBrushObj)
                    && secondaryBrushObj is Brush secondaryBrush)
                {
                    descriptionText.Foreground = secondaryBrush;
                }

                var newPasswordBox = new PasswordBox
                {
                    Header = resources.GetString("ClientAccountNewPasswordLabel/Text"),
                    PlaceholderText = resources.GetString("ClientAccountNewPasswordPlaceholder"),
                    MaxLength = ClientAccountViewModel.PasswordMaxLength
                };

                var passwordRuleHint = new TextBlock
                {
                    Text = resources.GetString("ClientAccountPasswordRuleHint"),
                    TextWrapping = TextWrapping.WrapWholeWords
                };
                if (captionStyleObj is Style ruleCaptionStyle)
                {
                    passwordRuleHint.Style = ruleCaptionStyle;
                }
                if (secondaryBrushObj is Brush ruleSecondaryBrush)
                {
                    passwordRuleHint.Foreground = ruleSecondaryBrush;
                }

                var newPasswordGroup = new StackPanel
                {
                    Spacing = 4
                };
                newPasswordGroup.Children.Add(newPasswordBox);
                newPasswordGroup.Children.Add(passwordRuleHint);

                var confirmPasswordBox = new PasswordBox
                {
                    Header = resources.GetString("ClientAccountConfirmPasswordLabel/Text"),
                    PlaceholderText = resources.GetString("ClientAccountConfirmPasswordPlaceholder"),
                    MaxLength = ClientAccountViewModel.PasswordMaxLength
                };

                var validationText = new TextBlock
                {
                    TextWrapping = TextWrapping.WrapWholeWords,
                    Visibility = Visibility.Collapsed
                };
                if (captionStyleObj is Style validationCaptionStyle)
                {
                    validationText.Style = validationCaptionStyle;
                }
                if (Application.Current.Resources.TryGetValue("SystemFillColorCriticalBrush", out var criticalBrushObj)
                    && criticalBrushObj is Brush criticalBrush)
                {
                    validationText.Foreground = criticalBrush;
                }

                var errorBar = new InfoBar
                {
                    IsClosable = false,
                    IsOpen = false,
                    Severity = InfoBarSeverity.Error,
                    Visibility = Visibility.Collapsed
                };

                var submittingBar = new ProgressBar
                {
                    Height = 2,
                    MinHeight = 2,
                    IsIndeterminate = true,
                    Visibility = Visibility.Collapsed
                };

                var contentPanel = new StackPanel
                {
                    Width = 340,
                    Spacing = 12
                };
                contentPanel.Children.Add(descriptionText);
                contentPanel.Children.Add(newPasswordGroup);
                contentPanel.Children.Add(confirmPasswordBox);
                contentPanel.Children.Add(validationText);
                contentPanel.Children.Add(errorBar);
                contentPanel.Children.Add(submittingBar);

                var dialog = new ContentDialog
                {
                    Title = resources.GetString("ClientAccountPasswordChangeTitle/Text"),
                    Content = contentPanel,
                    PrimaryButtonText = resources.GetString("ClientAccountUpdatePassword/Content"),
                    CloseButtonText = resources.GetString("Cancel/Content"),
                    DefaultButton = ContentDialogButton.Primary,
                    IsPrimaryButtonEnabled = false,
                    RequestedTheme = theme,
                    XamlRoot = xamlRoot
                };

                void SetValidationMessage(string message)
                {
                    if (string.IsNullOrWhiteSpace(message))
                    {
                        validationText.Text = string.Empty;
                        validationText.Visibility = Visibility.Collapsed;
                    }
                    else
                    {
                        validationText.Text = message;
                        validationText.Visibility = Visibility.Visible;
                    }
                }

                void UpdateValidationState()
                {
                    errorBar.IsOpen = false;
                    errorBar.Visibility = Visibility.Collapsed;

                    var newPwd = newPasswordBox.Password;
                    var confirmPwd = confirmPasswordBox.Password;
                    var hasNew = !string.IsNullOrWhiteSpace(newPwd);
                    var hasConfirm = !string.IsNullOrEmpty(confirmPwd);
                    var policyOk = ClientAccountViewModel.IsPasswordPolicySatisfied(newPwd);

                    if (policyOk)
                    {
                        showPolicyError = false;
                    }

                    if (showPolicyError && hasNew && !policyOk)
                    {
                        SetValidationMessage(resources.GetString("ClientAccountPasswordPolicyError"));
                    }
                    else if (hasConfirm && !string.Equals(newPwd, confirmPwd, StringComparison.Ordinal))
                    {
                        SetValidationMessage(resources.GetString("ClientAccountPasswordsDoNotMatch"));
                    }
                    else
                    {
                        SetValidationMessage(string.Empty);
                    }

                    dialog.IsPrimaryButtonEnabled = !isSubmitting && viewModel.IsSignedIn && hasNew && hasConfirm;
                }

                bool ValidateBeforeSubmit()
                {
                    var newPwd = newPasswordBox.Password;
                    var confirmPwd = confirmPasswordBox.Password;

                    if (string.IsNullOrWhiteSpace(newPwd))
                    {
                        SetValidationMessage(resources.GetString("ClientAccountPasswordRequired"));
                        newPasswordBox.Focus(FocusState.Programmatic);
                        return false;
                    }

                    if (!ClientAccountViewModel.IsPasswordPolicySatisfied(newPwd))
                    {
                        showPolicyError = true;
                        SetValidationMessage(resources.GetString("ClientAccountPasswordPolicyError"));
                        newPasswordBox.Focus(FocusState.Programmatic);
                        return false;
                    }

                    if (!string.Equals(newPwd, confirmPwd, StringComparison.Ordinal))
                    {
                        SetValidationMessage(resources.GetString("ClientAccountPasswordsDoNotMatch"));
                        confirmPasswordBox.Focus(FocusState.Programmatic);
                        return false;
                    }

                    SetValidationMessage(string.Empty);
                    return true;
                }

                newPasswordBox.PasswordChanged += (_, _) => UpdateValidationState();
                confirmPasswordBox.PasswordChanged += (_, _) => UpdateValidationState();
                newPasswordBox.LostFocus += (_, _) =>
                {
                    if (!string.IsNullOrWhiteSpace(newPasswordBox.Password)
                        && !ClientAccountViewModel.IsPasswordPolicySatisfied(newPasswordBox.Password))
                    {
                        showPolicyError = true;
                        UpdateValidationState();
                    }
                };

                newPasswordBox.KeyDown += (_, keyArgs) =>
                {
                    if (keyArgs.Key == VirtualKey.Enter)
                    {
                        keyArgs.Handled = true;
                        confirmPasswordBox.Focus(FocusState.Programmatic);
                    }
                };

                confirmPasswordBox.KeyDown += (_, keyArgs) =>
                {
                    if (keyArgs.Key == VirtualKey.Enter && !dialog.IsPrimaryButtonEnabled)
                    {
                        keyArgs.Handled = true;
                        ValidateBeforeSubmit();
                    }
                };

                dialog.Opened += (_, _) => newPasswordBox.Focus(FocusState.Programmatic);

                dialog.PrimaryButtonClick += async (_, args) =>
                {
                    if (isSubmitting)
                    {
                        args.Cancel = true;
                        return;
                    }

                    if (!ValidateBeforeSubmit())
                    {
                        args.Cancel = true;
                        return;
                    }

                    var deferral = args.GetDeferral();
                    isSubmitting = true;
                    newPasswordBox.IsEnabled = false;
                    confirmPasswordBox.IsEnabled = false;
                    dialog.IsPrimaryButtonEnabled = false;
                    errorBar.IsOpen = false;
                    errorBar.Visibility = Visibility.Collapsed;
                    submittingBar.Visibility = Visibility.Visible;

                    try
                    {
                        var (succeeded, errorMessage) = await viewModel.SubmitPasswordChangeAsync(
                            newPasswordBox.Password,
                            confirmPasswordBox.Password);

                        if (succeeded)
                        {
                            passwordChanged = true;
                            newPasswordBox.Password = string.Empty;
                            confirmPasswordBox.Password = string.Empty;
                        }
                        else
                        {
                            args.Cancel = true;
                            errorBar.Severity = !viewModel.IsSignedIn ? InfoBarSeverity.Warning : InfoBarSeverity.Error;
                            errorBar.Message = string.IsNullOrWhiteSpace(errorMessage)
                                ? resources.GetString("ClientAccountPasswordChangeFailed")
                                : errorMessage;
                            errorBar.IsOpen = true;
                            errorBar.Visibility = Visibility.Visible;
                        }
                    }
                    finally
                    {
                        submittingBar.Visibility = Visibility.Collapsed;
                        newPasswordBox.IsEnabled = viewModel.IsSignedIn;
                        confirmPasswordBox.IsEnabled = viewModel.IsSignedIn;
                        isSubmitting = false;
                        if (!passwordChanged)
                        {
                            dialog.IsPrimaryButtonEnabled = viewModel.IsSignedIn
                                && !string.IsNullOrWhiteSpace(newPasswordBox.Password)
                                && !string.IsNullOrEmpty(confirmPasswordBox.Password);
                        }
                        deferral.Complete();
                    }
                };

                try
                {
                    await dialog.ShowAsyncQueue();
                }
                finally
                {
                    newPasswordBox.Password = string.Empty;
                    confirmPasswordBox.Password = string.Empty;
                    ClearSensitiveInputs();
                }

                if (passwordChanged)
                {
                    mainWindow.ShowClientAccountFlyout();
                    await viewModel.BeginPostPasswordChangeReauthorizeAsync();
                }
            }
            finally
            {
                isChangePasswordDialogOpen = false;
            }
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
                mainWindow.HideClientAccountFlyout();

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
                {
                    await viewModel.SignOutCommand.ExecuteAsync(null);
                    if (viewModel.HasBannerStatus
                        && (string.Equals(viewModel.StatusSeverity, "Warning", StringComparison.Ordinal)
                            || string.Equals(viewModel.StatusSeverity, "Error", StringComparison.Ordinal)))
                    {
                        mainWindow.ShowClientAccountFlyout();
                    }
                }
            }
            finally
            {
                isSignOutConfirmOpen = false;
            }
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            UpdatePresentation();
        }

        private void UpdatePresentation()
        {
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

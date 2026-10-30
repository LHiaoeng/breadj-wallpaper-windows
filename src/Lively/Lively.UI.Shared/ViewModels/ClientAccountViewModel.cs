using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common.Services;
using Lively.UI.Shared.Services;
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.UI.Shared.ViewModels
{
    public sealed partial class ClientAccountViewModel : ObservableObject
    {
        private readonly ClientAccountService accountService;
        private readonly IResourceService resources;
        private CancellationTokenSource loginCancellation;

        public ClientAccountViewModel(ClientAccountService accountService, IResourceService resources)
        {
            this.accountService = accountService;
            this.resources = resources;
            IsSignedIn = accountService.IsSignedIn;
            Username = accountService.Username;
            PasswordChangeRequired = accountService.PasswordChangeRequired;
            StatusText = IsSignedIn ? GetAccountStatus() : resources.GetString("ClientAccountGuest");
        }

        [ObservableProperty]
        private string username;

        [ObservableProperty]
        private string statusText;

        [ObservableProperty]
        private string newPassword;

        [ObservableProperty]
        private string confirmPassword;

        [ObservableProperty]
        private bool isSignedIn;

        [ObservableProperty]
        private bool passwordChangeRequired;

        [ObservableProperty]
        private bool isBusy;

        [RelayCommand]
        private async Task SignIn()
        {
            if (IsBusy)
                return;
            loginCancellation = new CancellationTokenSource();
            IsBusy = true;
            StatusText = resources.GetString("ClientAccountOpeningBrowser");
            try
            {
                await SignInCoreAsync(loginCancellation.Token);
            }
            catch (OperationCanceledException)
            {
                StatusText = resources.GetString("ClientAccountSignInCancelled");
            }
            catch (Exception ex)
            {
                StatusText = string.Format(resources.GetString("ClientAccountSignInFailed"), ex.Message);
                SyncState();
            }
            finally
            {
                loginCancellation?.Dispose();
                loginCancellation = null;
                IsBusy = false;
            }
        }

        [RelayCommand]
        private void CancelSignIn()
        {
            loginCancellation?.Cancel();
        }

        [RelayCommand]
        private async Task ChangePassword()
        {
            if (IsBusy)
                return;
            if (string.IsNullOrWhiteSpace(NewPassword) || !string.Equals(NewPassword, ConfirmPassword, StringComparison.Ordinal))
            {
                StatusText = resources.GetString("ClientAccountPasswordsDoNotMatch");
                return;
            }

            IsBusy = true;
            loginCancellation = new CancellationTokenSource();
            try
            {
                await accountService.ChangePasswordAsync(NewPassword, loginCancellation.Token);
                NewPassword = string.Empty;
                ConfirmPassword = string.Empty;
                SyncState();
                StatusText = resources.GetString("ClientAccountPasswordChangedReauthorize");
                await SignInCoreAsync(loginCancellation.Token);
            }
            catch (OperationCanceledException)
            {
                StatusText = resources.GetString("ClientAccountSignInCancelled");
                SyncState();
            }
            catch (Exception ex)
            {
                StatusText = string.Format(resources.GetString("ClientAccountSignInFailed"), ex.Message);
                SyncState();
            }
            finally
            {
                loginCancellation?.Dispose();
                loginCancellation = null;
                IsBusy = false;
            }
        }

        [RelayCommand]
        private async Task SignOut()
        {
            if (IsBusy)
                return;
            IsBusy = true;
            try
            {
                var revoked = await accountService.SignOutAsync(CancellationToken.None);
                SyncState();
                StatusText = revoked ? resources.GetString("ClientAccountSignedOut") : resources.GetString("ClientAccountRevokeUnconfirmed");
            }
            finally
            {
                IsBusy = false;
            }
        }

        public void CancelPendingLogin()
        {
            loginCancellation?.Cancel();
        }

        private async Task SignInCoreAsync(CancellationToken cancellationToken)
        {
            await accountService.SignInAsync(cancellationToken);
            SyncState();
            StatusText = GetAccountStatus();
        }

        private void SyncState()
        {
            IsSignedIn = accountService.IsSignedIn;
            Username = accountService.Username;
            PasswordChangeRequired = accountService.PasswordChangeRequired;
        }

        private string GetAccountStatus()
        {
            var resource = PasswordChangeRequired ? "ClientAccountMustChangePassword" : "ClientAccountSignedIn";
            return string.Format(CultureInfo.CurrentCulture, resources.GetString(resource), Username);
        }
    }
}

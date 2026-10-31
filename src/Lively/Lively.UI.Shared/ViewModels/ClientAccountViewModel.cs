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
        private readonly WallpaperCatalogService catalogService;
        private readonly IResourceService resources;
        private CancellationTokenSource loginCancellation;
        private long? pendingFavoriteId;

        public ClientAccountViewModel(ClientAccountService accountService, WallpaperCatalogService catalogService,
            IResourceService resources)
        {
            this.accountService = accountService;
            this.catalogService = catalogService;
            this.resources = resources;
            IsSignedIn = accountService.IsSignedIn;
            Username = accountService.Username;
            PasswordChangeRequired = accountService.PasswordChangeRequired;
            StatusText = IsSignedIn ? GetAccountStatus() : resources.GetString("ClientAccountGuest");
            accountService.StateChanged += AccountService_StateChanged;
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
                pendingFavoriteId = null;
                StatusText = resources.GetString("ClientAccountSignInCancelled");
            }
            catch (Exception ex)
            {
                pendingFavoriteId = null;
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
            pendingFavoriteId = null;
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
                ClearPasswordFields();
                SyncState();
                StatusText = resources.GetString("ClientAccountPasswordChangedReauthorize");
                await SignInCoreAsync(loginCancellation.Token);
            }
            catch (OperationCanceledException)
            {
                pendingFavoriteId = null;
                StatusText = resources.GetString("ClientAccountSignInCancelled");
                SyncState();
            }
            catch (Exception ex)
            {
                pendingFavoriteId = null;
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
                var result = await accountService.SignOutAsync(CancellationToken.None);
                pendingFavoriteId = null;
                SyncState();
                StatusText = result switch
                {
                    ClientAccountSignOutResult.Completed => resources.GetString("ClientAccountSignedOut"),
                    ClientAccountSignOutResult.RevokeUnconfirmed => resources.GetString("ClientAccountRevokeUnconfirmed"),
                    ClientAccountSignOutResult.LocalCredentialCleanupFailed => resources.GetString("ClientAccountLocalClearFailed"),
                    _ => resources.GetString("ClientAccountLocalAndRevokeUnconfirmed")
                };
            }
            finally
            {
                IsBusy = false;
            }
        }

        public void CancelPendingLogin()
        {
            loginCancellation?.Cancel();
            pendingFavoriteId = null;
        }

        public void SetPendingFavorite(long wallpaperId)
        {
            pendingFavoriteId = wallpaperId > 0 ? wallpaperId : (long?)null;
        }

        public async Task RestoreAsync()
        {
            try
            {
                await accountService.RestoreAsync(CancellationToken.None);
                SyncState();
                StatusText = IsSignedIn ? GetAccountStatus() : resources.GetString("ClientAccountGuest");
            }
            catch (Exception ex)
            {
                SyncState();
                StatusText = string.Format(resources.GetString("ClientAccountSignInFailed"), ex.Message);
            }
        }

        private async Task SignInCoreAsync(CancellationToken cancellationToken)
        {
            await accountService.SignInAsync(cancellationToken);
            SyncState();
            StatusText = GetAccountStatus();
            if (!PasswordChangeRequired)
                await ResumePendingFavoriteAsync(cancellationToken);
        }

        private async Task ResumePendingFavoriteAsync(CancellationToken cancellationToken)
        {
            var wallpaperId = pendingFavoriteId;
            pendingFavoriteId = null;
            if (!wallpaperId.HasValue)
                return;

            try
            {
                if (await catalogService.GetAvailableWallpaperAsync(wallpaperId.Value, cancellationToken) == null)
                {
                    StatusText = resources.GetString("OnlineWallpaperFavoriteUnavailable");
                    return;
                }
                await accountService.AddFavoriteAsync(wallpaperId.Value, cancellationToken);
                StatusText = resources.GetString("OnlineWallpaperFavoriteAdded");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                StatusText = string.Format(resources.GetString("OnlineWallpaperFavoriteFailed"), ex.Message);
            }
        }

        private void SyncState()
        {
            var previousUsername = Username;
            var wasSignedIn = IsSignedIn;
            IsSignedIn = accountService.IsSignedIn;
            Username = accountService.Username;
            PasswordChangeRequired = accountService.PasswordChangeRequired;
            if (wasSignedIn && (!IsSignedIn || !string.Equals(previousUsername, Username, StringComparison.Ordinal)))
                ClearPasswordFields();
        }

        private void ClearPasswordFields()
        {
            NewPassword = string.Empty;
            ConfirmPassword = string.Empty;
        }

        private void AccountService_StateChanged(object sender, EventArgs e)
        {
            SyncState();
            if (!IsBusy)
                StatusText = IsSignedIn ? GetAccountStatus() : resources.GetString("ClientAccountGuest");
        }

        private string GetAccountStatus()
        {
            var resource = PasswordChangeRequired ? "ClientAccountMustChangePassword" : "ClientAccountSignedIn";
            return string.Format(CultureInfo.CurrentCulture, resources.GetString(resource), Username);
        }
    }
}

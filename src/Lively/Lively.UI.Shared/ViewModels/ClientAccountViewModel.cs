using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common.Services;
using Lively.UI.Shared.Services;
using System;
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
        private bool hasRestoredAccountState;

        public event Action<long, bool> PendingFavoriteCompleted;
        public event EventHandler PasswordChangeCompleted;

        public ClientAccountViewModel(ClientAccountService accountService, WallpaperCatalogService catalogService,
            IResourceService resources)
        {
            this.accountService = accountService;
            this.catalogService = catalogService;
            this.resources = resources;
            IsSignedIn = accountService.IsSignedIn;
            Username = accountService.Username;
            PasswordChangeRequired = accountService.PasswordChangeRequired;
            StatusText = IsSignedIn ? string.Empty : resources.GetString("ClientAccountGuest");
            accountService.StateChanged += AccountService_StateChanged;
        }

        public string AccountIdentity => IsSignedIn && !string.IsNullOrWhiteSpace(Username)
            ? Username
            : resources.GetString("ClientAccountIdentityTitle");

        public string AccountStateText
        {
            get
            {
                if (IsWaitingForBrowser && !IsSignedIn)
                    return resources.GetString("ClientAccountWaitingForBrowser");
                if (IsRestoring)
                    return resources.GetString("ClientAccountRestoring");
                if (IsSignedIn)
                    return string.IsNullOrWhiteSpace(Username)
                        ? resources.GetString("ClientAccountUsernameUnavailable")
                        : resources.GetString("ClientAccountSignedIn");
                return resources.GetString("ClientAccountGuestState");
            }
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

        [ObservableProperty]
        private bool isWaitingForBrowser;

        [ObservableProperty]
        private bool isRestoring;

        [ObservableProperty]
        private bool isSignInRetryAvailable;

        [ObservableProperty]
        private bool hasPendingFavorite;

        partial void OnUsernameChanged(string value)
        {
            OnPropertyChanged(nameof(AccountIdentity));
            OnPropertyChanged(nameof(AccountStateText));
        }

        partial void OnIsSignedInChanged(bool value)
        {
            OnPropertyChanged(nameof(AccountIdentity));
            OnPropertyChanged(nameof(AccountStateText));
        }

        partial void OnIsWaitingForBrowserChanged(bool value) => OnPropertyChanged(nameof(AccountStateText));

        partial void OnIsRestoringChanged(bool value) => OnPropertyChanged(nameof(AccountStateText));

        [RelayCommand]
        private async Task SignIn()
        {
            if (IsBusy)
                return;
            loginCancellation = new CancellationTokenSource();
            IsBusy = true;
            IsSignInRetryAvailable = false;
            IsWaitingForBrowser = true;
            StatusText = resources.GetString("ClientAccountOpeningBrowser");
            try
            {
                await SignInCoreAsync(loginCancellation.Token);
            }
            catch (OperationCanceledException)
            {
                ClearPendingFavorite();
                StatusText = resources.GetString("ClientAccountSignInCancelled");
                IsSignInRetryAvailable = true;
            }
            catch (Exception)
            {
                ClearPendingFavorite();
                StatusText = resources.GetString("ClientAccountSignInFailed");
                SyncState();
                IsSignInRetryAvailable = true;
            }
            finally
            {
                IsWaitingForBrowser = false;
                loginCancellation?.Dispose();
                loginCancellation = null;
                IsBusy = false;
            }
        }

        [RelayCommand]
        private void CancelSignIn()
        {
            ClearPendingFavorite();
            loginCancellation?.Cancel();
        }

        [RelayCommand]
        private async Task ChangePassword()
        {
            if (IsBusy || !IsSignedIn)
                return;
            if (string.IsNullOrWhiteSpace(NewPassword) || !string.Equals(NewPassword, ConfirmPassword, StringComparison.Ordinal))
            {
                StatusText = resources.GetString("ClientAccountPasswordsDoNotMatch");
                return;
            }

            var passwordChanged = false;
            IsBusy = true;
            loginCancellation = new CancellationTokenSource();
            StatusText = resources.GetString("ClientAccountChangingPassword");
            try
            {
                await accountService.ChangePasswordAsync(NewPassword, loginCancellation.Token);
                passwordChanged = true;
                ClearPasswordFields();
                SyncState();
                StatusText = resources.GetString("ClientAccountPasswordChangedReauthorize");
                IsSignInRetryAvailable = false;
                IsWaitingForBrowser = true;
                PasswordChangeCompleted?.Invoke(this, EventArgs.Empty);
                await SignInCoreAsync(loginCancellation.Token);
            }
            catch (OperationCanceledException)
            {
                ClearPendingFavorite();
                StatusText = resources.GetString("ClientAccountSignInCancelled");
                SyncState();
                IsSignInRetryAvailable = passwordChanged;
            }
            catch (Exception)
            {
                ClearPendingFavorite();
                StatusText = resources.GetString(passwordChanged
                    ? "ClientAccountSignInFailed"
                    : "ClientAccountPasswordChangeFailed");
                SyncState();
                IsSignInRetryAvailable = passwordChanged;
            }
            finally
            {
                IsWaitingForBrowser = false;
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
            StatusText = resources.GetString("ClientAccountSigningOut");
            try
            {
                var result = await accountService.SignOutAsync(CancellationToken.None);
                ClearPendingFavorite();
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
            ClearPendingFavorite();
        }

        public void SetPendingFavorite(long wallpaperId)
        {
            pendingFavoriteId = wallpaperId > 0 ? wallpaperId : (long?)null;
            HasPendingFavorite = pendingFavoriteId.HasValue;
        }

        public async Task RestoreAsync()
        {
            if (hasRestoredAccountState)
                return;

            hasRestoredAccountState = true;
            var hadStoredSession = IsSignedIn;
            IsRestoring = hadStoredSession;
            IsBusy = true;
            try
            {
                await accountService.RestoreAsync(CancellationToken.None);
                SyncState();
                var sessionExpired = hadStoredSession && !IsSignedIn;
                StatusText = sessionExpired
                    ? resources.GetString("ClientAccountSessionExpired")
                    : IsSignedIn ? string.Empty : resources.GetString("ClientAccountGuest");
                IsSignInRetryAvailable = sessionExpired;
            }
            catch (Exception)
            {
                SyncState();
                StatusText = resources.GetString("ClientAccountSignInFailed");
                IsSignInRetryAvailable = !IsSignedIn;
            }
            finally
            {
                IsRestoring = false;
                IsBusy = false;
            }
        }

        private async Task SignInCoreAsync(CancellationToken cancellationToken)
        {
            await accountService.SignInAsync(cancellationToken);
            SyncState();
            IsSignInRetryAvailable = false;
            IsWaitingForBrowser = false;
            StatusText = string.Empty;
            await ResumePendingFavoriteAsync(cancellationToken);
        }

        private async Task ResumePendingFavoriteAsync(CancellationToken cancellationToken)
        {
            var wallpaperId = pendingFavoriteId;
            var generation = accountService.SessionGeneration;
            ClearPendingFavorite();
            if (!wallpaperId.HasValue)
                return;

            try
            {
                var wallpaper = await catalogService.GetAvailableWallpaperAsync(wallpaperId.Value, cancellationToken);
                if (generation != accountService.SessionGeneration)
                    return;
                if (wallpaper == null)
                {
                    StatusText = resources.GetString("OnlineWallpaperFavoriteUnavailable");
                    PendingFavoriteCompleted?.Invoke(wallpaperId.Value, false);
                    return;
                }
                await accountService.AddFavoriteAsync(wallpaperId.Value, wallpaper, cancellationToken, generation);
                if (generation != accountService.SessionGeneration)
                    return;
                PendingFavoriteCompleted?.Invoke(wallpaperId.Value, true);
                StatusText = resources.GetString("OnlineWallpaperFavoriteAdded");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                if (generation != accountService.SessionGeneration)
                    return;
                StatusText = resources.GetString("ClientAccountFavoriteFailed");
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

        private void ClearPendingFavorite()
        {
            pendingFavoriteId = null;
            HasPendingFavorite = false;
        }

        private void AccountService_StateChanged(object sender, EventArgs e)
        {
            SyncState();
            if (!IsBusy)
                StatusText = IsSignedIn ? string.Empty : resources.GetString("ClientAccountGuest");
        }
    }
}

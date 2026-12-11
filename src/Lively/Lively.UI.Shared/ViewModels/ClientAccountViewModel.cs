using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common.Services;
using Lively.UI.Shared.Services;
using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.UI.Shared.ViewModels
{
    public sealed partial class ClientAccountViewModel : ObservableObject
    {
        public const int PasswordMinLength = 8;
        public const int PasswordMaxLength = 64;

        private readonly ClientAccountService accountService;
        private readonly WallpaperCatalogService catalogService;
        private readonly IResourceService resources;
        private CancellationTokenSource loginCancellation;
        private ClientAccountAuthIntent lastAuthIntent = ClientAccountAuthIntent.SignIn;
        private long? pendingFavoriteId;
        private bool hasRestoredAccountState;

        public event Action<long, bool> PendingFavoriteCompleted;
        public event EventHandler PasswordChangeCompleted;

        public static bool IsPasswordPolicySatisfied(string password)
        {
            if (string.IsNullOrEmpty(password) || password.Length < PasswordMinLength || password.Length > PasswordMaxLength)
                return false;

            var hasLetter = false;
            var hasDigit = false;
            foreach (var ch in password)
            {
                if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'))
                    hasLetter = true;
                else if (ch >= '0' && ch <= '9')
                    hasDigit = true;

                if (hasLetter && hasDigit)
                    return true;
            }

            return false;
        }

        public ClientAccountViewModel(ClientAccountService accountService, WallpaperCatalogService catalogService,
            IResourceService resources)
        {
            this.accountService = accountService;
            this.catalogService = catalogService;
            this.resources = resources;
            IsSignedIn = accountService.IsSignedIn;
            Username = accountService.Username;
            PasswordChangeRequired = accountService.PasswordChangeRequired;
            SetStatus(IsSignedIn ? string.Empty : resources.GetString("ClientAccountGuest"));
            accountService.StateChanged += AccountService_StateChanged;
        }

        public string AccountIdentity => IsSignedIn && !string.IsNullOrWhiteSpace(Username)
            ? Username
            : resources.GetString("ClientAccountIdentityTitle");

        public bool HasAccountInitial => IsSignedIn && !string.IsNullOrWhiteSpace(Username);

        public string AccountInitial => HasAccountInitial
            ? StringInfo.GetNextTextElement(Username.Trim()).ToUpper(CultureInfo.CurrentCulture)
            : string.Empty;

        public string AccountStateText
        {
            get
            {
                if (IsWaitingForBrowser && !IsSignedIn)
                    return resources.GetString(lastAuthIntent == ClientAccountAuthIntent.Register
                        ? "ClientAccountWaitingForBrowserRegistration"
                        : "ClientAccountWaitingForBrowser");
                if (IsRestoring)
                    return resources.GetString("ClientAccountRestoring");
                if (IsSignedIn)
                    return string.IsNullOrWhiteSpace(Username)
                        ? resources.GetString("ClientAccountUsernameUnavailable")
                        : resources.GetString("ClientAccountSignedIn");
                return resources.GetString("ClientAccountGuestState");
            }
        }

        public string AccountSubtitleText
        {
            get
            {
                if (IsWaitingForBrowser && !IsSignedIn)
                    return resources.GetString(lastAuthIntent == ClientAccountAuthIntent.Register
                        ? "ClientAccountWaitingForBrowserRegistration"
                        : "ClientAccountWaitingForBrowser");
                if (IsRestoring)
                    return resources.GetString("ClientAccountRestoring");
                if (IsSignedIn)
                    return string.IsNullOrWhiteSpace(Username)
                        ? resources.GetString("ClientAccountUsernameUnavailable")
                        : resources.GetString("ClientAccountSignedInSubtitle");
                return resources.GetString("ClientAccountGuestSubtitle");
            }
        }

        public bool IsHeaderSpinnerVisible => IsBusy && !IsWaitingForBrowser;

        [ObservableProperty]
        private string username;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasBannerStatus))]
        [NotifyPropertyChangedFor(nameof(HasPlainStatus))]
        private string statusText;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasBannerStatus))]
        [NotifyPropertyChangedFor(nameof(HasPlainStatus))]
        private string statusSeverity = "None";

        public bool HasBannerStatus => !string.IsNullOrWhiteSpace(StatusText) &&
            !string.Equals(StatusSeverity, "None", StringComparison.Ordinal);

        public bool HasPlainStatus => !string.IsNullOrWhiteSpace(StatusText) && !HasBannerStatus;

        public void ClearStatus() => SetStatus(string.Empty, "None");

        private void SetStatus(string text, string severity = "None")
        {
            StatusSeverity = severity;
            StatusText = text;
        }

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
            OnPropertyChanged(nameof(HasAccountInitial));
            OnPropertyChanged(nameof(AccountInitial));
            OnPropertyChanged(nameof(AccountStateText));
            OnPropertyChanged(nameof(AccountSubtitleText));
        }

        partial void OnIsSignedInChanged(bool value)
        {
            OnPropertyChanged(nameof(AccountIdentity));
            OnPropertyChanged(nameof(HasAccountInitial));
            OnPropertyChanged(nameof(AccountInitial));
            OnPropertyChanged(nameof(AccountStateText));
            OnPropertyChanged(nameof(AccountSubtitleText));
        }

        partial void OnIsSignInRetryAvailableChanged(bool value) => NotifyGuestActionVisibility();

        public bool IsRegisterActionVisible => !(IsSignInRetryAvailable && lastAuthIntent == ClientAccountAuthIntent.Register);

        public bool IsSignInSecondaryActionVisible => IsSignInRetryAvailable && lastAuthIntent == ClientAccountAuthIntent.Register;

        private void SetLastAuthIntent(ClientAccountAuthIntent intent)
        {
            lastAuthIntent = intent;
            OnPropertyChanged(nameof(AccountStateText));
            OnPropertyChanged(nameof(AccountSubtitleText));
            NotifyGuestActionVisibility();
        }

        private void NotifyGuestActionVisibility()
        {
            OnPropertyChanged(nameof(IsRegisterActionVisible));
            OnPropertyChanged(nameof(IsSignInSecondaryActionVisible));
        }

        partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(IsHeaderSpinnerVisible));

        partial void OnIsWaitingForBrowserChanged(bool value)
        {
            OnPropertyChanged(nameof(AccountStateText));
            OnPropertyChanged(nameof(AccountSubtitleText));
            OnPropertyChanged(nameof(IsHeaderSpinnerVisible));
        }

        partial void OnIsRestoringChanged(bool value)
        {
            OnPropertyChanged(nameof(AccountStateText));
            OnPropertyChanged(nameof(AccountSubtitleText));
        }

        [RelayCommand]
        private async Task SignIn()
        {
            await StartAuthAsync(ClientAccountAuthIntent.SignIn);
        }

        [RelayCommand]
        private async Task Retry()
        {
            await StartAuthAsync(lastAuthIntent);
        }

        [RelayCommand]
        private async Task Register()
        {
            await StartAuthAsync(ClientAccountAuthIntent.Register);
        }

        private async Task StartAuthAsync(ClientAccountAuthIntent intent)
        {
            if (IsBusy)
                return;
            SetLastAuthIntent(intent);
            loginCancellation = new CancellationTokenSource();
            IsBusy = true;
            IsSignInRetryAvailable = false;
            IsWaitingForBrowser = true;
            SetStatus(resources.GetString(intent == ClientAccountAuthIntent.Register
                ? "ClientAccountOpeningBrowserRegistration"
                : "ClientAccountOpeningBrowser"));
            try
            {
                await SignInCoreAsync(loginCancellation.Token, intent);
            }
            catch (OperationCanceledException)
            {
                ClearPendingFavorite();
                SetStatus(resources.GetString(intent == ClientAccountAuthIntent.Register
                    ? "ClientAccountRegistrationCancelled"
                    : "ClientAccountSignInCancelled"), "Warning");
                IsSignInRetryAvailable = true;
            }
            catch (Exception)
            {
                ClearPendingFavorite();
                SetStatus(resources.GetString(intent == ClientAccountAuthIntent.Register
                    ? "ClientAccountRegistrationFailed"
                    : "ClientAccountSignInFailed"), "Error");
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

        public async Task<(bool Succeeded, string ErrorMessage)> SubmitPasswordChangeAsync(string newPassword, string confirmPassword)
        {
            if (IsBusy || !IsSignedIn)
                return (false, string.Empty);
            if (string.IsNullOrWhiteSpace(newPassword))
                return (false, resources.GetString("ClientAccountPasswordRequired"));
            if (!IsPasswordPolicySatisfied(newPassword))
                return (false, resources.GetString("ClientAccountPasswordPolicyError"));
            if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
                return (false, resources.GetString("ClientAccountPasswordsDoNotMatch"));

            IsBusy = true;
            SetStatus(resources.GetString("ClientAccountChangingPassword"));
            try
            {
                await accountService.ChangePasswordAsync(newPassword, CancellationToken.None);
                ClearPasswordFields();
                SyncState();
                SetStatus(resources.GetString("ClientAccountPasswordChangedReauthorize"), "Warning");
                SetLastAuthIntent(ClientAccountAuthIntent.SignIn);
                IsSignInRetryAvailable = false;
                PasswordChangeCompleted?.Invoke(this, EventArgs.Empty);
                return (true, string.Empty);
            }
            catch (Exception ex)
            {
                SyncState();
                var (errorMessage, severity) = ResolvePasswordChangeError(ex);
                SetStatus(errorMessage, severity);
                return (false, errorMessage);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private (string Message, string Severity) ResolvePasswordChangeError(Exception ex)
        {
            if (ex is ClientAccountApiException apiEx)
            {
                if (apiEx.StatusCode == HttpStatusCode.Unauthorized)
                {
                    SetLastAuthIntent(ClientAccountAuthIntent.SignIn);
                    IsSignInRetryAvailable = !IsSignedIn;
                    return (resources.GetString("ClientAccountSessionExpired"), "Warning");
                }

                if (!string.IsNullOrWhiteSpace(apiEx.ServerMessage))
                    return (apiEx.ServerMessage, "Error");

                if (apiEx.StatusCode == HttpStatusCode.BadRequest || apiEx.StatusCode == HttpStatusCode.UnprocessableEntity)
                    return (resources.GetString("ClientAccountPasswordPolicyError"), "Error");

                return (resources.GetString("ClientAccountPasswordChangeFailed"), "Error");
            }

            if (ex is HttpRequestException || ex is TaskCanceledException)
                return (resources.GetString("ClientAccountPasswordChangeNetworkFailed"), "Error");

            return (resources.GetString("ClientAccountPasswordChangeFailed"), "Error");
        }

        public async Task BeginPostPasswordChangeReauthorizeAsync()
        {
            if (IsBusy)
                return;

            loginCancellation = new CancellationTokenSource();
            IsBusy = true;
            SetLastAuthIntent(ClientAccountAuthIntent.SignIn);
            IsSignInRetryAvailable = false;
            IsWaitingForBrowser = true;
            SetStatus(resources.GetString("ClientAccountPasswordChangedReauthorize"), "Warning");
            try
            {
                await SignInCoreAsync(loginCancellation.Token, ClientAccountAuthIntent.SignIn);
            }
            catch (OperationCanceledException)
            {
                ClearPendingFavorite();
                SetStatus(resources.GetString("ClientAccountSignInCancelled"), "Warning");
                SyncState();
                IsSignInRetryAvailable = true;
            }
            catch (Exception)
            {
                ClearPendingFavorite();
                SetStatus(resources.GetString("ClientAccountSignInFailed"), "Error");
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
        private async Task ChangePassword()
        {
            if (IsBusy || !IsSignedIn)
                return;
            if (string.IsNullOrWhiteSpace(NewPassword))
            {
                SetStatus(resources.GetString("ClientAccountPasswordRequired"), "Error");
                return;
            }
            if (!IsPasswordPolicySatisfied(NewPassword))
            {
                SetStatus(resources.GetString("ClientAccountPasswordPolicyError"), "Error");
                return;
            }
            if (!string.Equals(NewPassword, ConfirmPassword, StringComparison.Ordinal))
            {
                SetStatus(resources.GetString("ClientAccountPasswordsDoNotMatch"), "Error");
                return;
            }

            var passwordChanged = false;
            IsBusy = true;
            loginCancellation = new CancellationTokenSource();
            SetStatus(resources.GetString("ClientAccountChangingPassword"));
            try
            {
                await accountService.ChangePasswordAsync(NewPassword, loginCancellation.Token);
                passwordChanged = true;
                ClearPasswordFields();
                SyncState();
                SetStatus(resources.GetString("ClientAccountPasswordChangedReauthorize"), "Warning");
                SetLastAuthIntent(ClientAccountAuthIntent.SignIn);
                IsSignInRetryAvailable = false;
                IsWaitingForBrowser = true;
                PasswordChangeCompleted?.Invoke(this, EventArgs.Empty);
                await SignInCoreAsync(loginCancellation.Token, ClientAccountAuthIntent.SignIn);
            }
            catch (OperationCanceledException)
            {
                ClearPendingFavorite();
                SetStatus(resources.GetString("ClientAccountSignInCancelled"), "Warning");
                SyncState();
                IsSignInRetryAvailable = passwordChanged;
            }
            catch (Exception ex)
            {
                ClearPendingFavorite();
                SyncState();
                if (passwordChanged)
                {
                    SetStatus(resources.GetString("ClientAccountSignInFailed"), "Error");
                    IsSignInRetryAvailable = true;
                }
                else
                {
                    var (errorMessage, severity) = ResolvePasswordChangeError(ex);
                    SetStatus(errorMessage, severity);
                }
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
            SetStatus(resources.GetString("ClientAccountSigningOut"));
            try
            {
                var result = await accountService.SignOutAsync(CancellationToken.None);
                ClearPendingFavorite();
                SyncState();
                var (statusMessage, severity) = result switch
                {
                    ClientAccountSignOutResult.Completed => (resources.GetString("ClientAccountSignedOut"), "Success"),
                    ClientAccountSignOutResult.RevokeUnconfirmed => (resources.GetString("ClientAccountRevokeUnconfirmed"), "Warning"),
                    ClientAccountSignOutResult.LocalCredentialCleanupFailed => (resources.GetString("ClientAccountLocalClearFailed"), "Error"),
                    _ => (resources.GetString("ClientAccountLocalAndRevokeUnconfirmed"), "Error")
                };
                SetStatus(statusMessage, severity);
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
                SetStatus(
                    sessionExpired
                        ? resources.GetString("ClientAccountSessionExpired")
                        : IsSignedIn ? string.Empty : resources.GetString("ClientAccountGuest"),
                    sessionExpired ? "Warning" : "None");
                SetLastAuthIntent(ClientAccountAuthIntent.SignIn);
                IsSignInRetryAvailable = sessionExpired;
            }
            catch (Exception)
            {
                SyncState();
                SetStatus(resources.GetString("ClientAccountSignInFailed"), "Error");
                SetLastAuthIntent(ClientAccountAuthIntent.SignIn);
                IsSignInRetryAvailable = !IsSignedIn;
            }
            finally
            {
                IsRestoring = false;
                IsBusy = false;
            }
        }

        private async Task SignInCoreAsync(CancellationToken cancellationToken, ClientAccountAuthIntent intent)
        {
            await accountService.SignInAsync(cancellationToken, intent);
            SyncState();
            IsSignInRetryAvailable = false;
            IsWaitingForBrowser = false;
            ClearStatus();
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
                    SetStatus(resources.GetString("OnlineWallpaperFavoriteUnavailable"), "Warning");
                    PendingFavoriteCompleted?.Invoke(wallpaperId.Value, false);
                    return;
                }
                await accountService.AddFavoriteAsync(wallpaperId.Value, wallpaper, cancellationToken, generation);
                if (generation != accountService.SessionGeneration)
                    return;
                PendingFavoriteCompleted?.Invoke(wallpaperId.Value, true);
                SetStatus(resources.GetString("OnlineWallpaperFavoriteAdded"), "Success");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                if (generation != accountService.SessionGeneration)
                    return;
                SetStatus(resources.GetString("ClientAccountFavoriteFailed"), "Error");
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
                SetStatus(IsSignedIn ? string.Empty : resources.GetString("ClientAccountGuest"));
        }
    }
}

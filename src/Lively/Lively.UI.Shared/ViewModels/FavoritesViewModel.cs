using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common.Services;
using Lively.Models.Enums;
using Lively.Models.OnlineWallpaper;
using Lively.UI.Shared.Services;
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.UI.Shared.ViewModels
{
    public sealed partial class FavoritesViewModel : ObservableObject
    {
        private const int PageSize = 20;
        private readonly ClientAccountService accountService;
        private readonly IMainNavigator navigator;
        private readonly IResourceService resources;
        private CancellationTokenSource request;
        private int currentPage;
        private long requestId;
        private long observedSessionGeneration;
        private string observedUsername;
        private bool loaded;

        public FavoritesViewModel(ClientAccountService accountService, IMainNavigator navigator, IResourceService resources)
        {
            this.accountService = accountService;
            this.navigator = navigator;
            this.resources = resources;
            StatusText = resources.GetString("FavoritesLoading");
            observedSessionGeneration = accountService.SessionGeneration;
            observedUsername = accountService.Username;
            ShowAccountAction = !accountService.IsSignedIn || accountService.PasswordChangeRequired;
            accountService.StateChanged += AccountService_StateChanged;
        }

        public ObservableCollection<OnlineWallpaperItem> Favorites { get; } = new();

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanLoadMore))]
        private bool isLoading;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanLoadMore))]
        private bool hasMore;

        [ObservableProperty]
        private string statusText;

        [ObservableProperty]
        private string favoriteStatusText;

        [ObservableProperty]
        private bool showAccountAction;

        public bool CanLoadMore => HasMore && !IsLoading;

        [RelayCommand]
        private void SignIn()
        {
            navigator.NavigateTo(ContentPageType.clientAccount);
        }

        [RelayCommand]
        private async Task Refresh()
        {
            await LoadAsync(true);
        }

        [RelayCommand]
        private async Task LoadMore()
        {
            if (CanLoadMore)
                await LoadPageAsync(false);
        }

        public async Task LoadInitialAsync()
        {
            if (loaded)
                return;
            loaded = true;
            await LoadAsync(true);
        }

        public async Task RefreshAsync()
        {
            await LoadAsync(true);
        }

        public async Task RefreshFromBackgroundAsync()
        {
            await LoadAsync(true, false);
        }

        public async Task RemoveFavoriteAsync(OnlineWallpaperItem item)
        {
            if (item == null || !item.IsFavorite)
                return;
            var generation = accountService.SessionGeneration;
            try
            {
                await accountService.RemoveFavoriteAsync(item.Id, CancellationToken.None);
                if (generation != accountService.SessionGeneration)
                    return;
                CancelPageRequest();
                Favorites.Remove(item);
                await LoadAsync(true, false);
                if (generation == accountService.SessionGeneration)
                    FavoriteStatusText = resources.GetString("OnlineWallpaperFavoriteRemoved");
            }
            catch (Exception ex)
            {
                if (generation == accountService.SessionGeneration)
                    FavoriteStatusText = string.Format(CultureInfo.CurrentCulture,
                        resources.GetString("OnlineWallpaperFavoriteFailed"), GetErrorMessage(ex));
            }
        }

        public void OnNavigatedFrom()
        {
            CancelPageRequest();
            accountService.StateChanged -= AccountService_StateChanged;
        }

        private async Task LoadAsync(bool refresh, bool confirmActiveUse = true)
        {
            var generation = accountService.SessionGeneration;
            try
            {
                await accountService.RestoreAsync(CancellationToken.None);
                ShowAccountAction = !accountService.IsSignedIn || accountService.PasswordChangeRequired;
                if (!accountService.IsSignedIn || accountService.PasswordChangeRequired)
                {
                    CancelPageRequest();
                    Favorites.Clear();
                    currentPage = 0;
                    HasMore = false;
                    StatusText = resources.GetString("FavoritesSignInRequired");
                    return;
                }
                await LoadPageAsync(refresh, confirmActiveUse);
            }
            catch (Exception ex)
            {
                if (generation != accountService.SessionGeneration)
                    return;
                var error = GetErrorMessage(ex);
                StatusText = Favorites.Count > 0
                    ? string.Format(CultureInfo.CurrentCulture, resources.GetString("FavoritesRefreshFailed"), error)
                    : error;
            }
        }

        private async Task LoadPageAsync(bool refresh, bool confirmActiveUse = true)
        {
            if (IsLoading && !refresh || !refresh && !HasMore)
                return;
            request?.Cancel();
            request?.Dispose();
            request = new CancellationTokenSource();
            var token = request.Token;
            var id = ++requestId;
            var generation = accountService.SessionGeneration;
            var page = refresh ? 1 : currentPage + 1;
            IsLoading = true;
            if (Favorites.Count == 0)
                StatusText = resources.GetString("FavoritesLoading");

            try
            {
                WallpaperFavoritePage result = await accountService.GetFavoritesPageAsync(page, token, confirmActiveUse);
                if (token.IsCancellationRequested || id != requestId || generation != accountService.SessionGeneration)
                    return;
                if (refresh)
                {
                    Favorites.Clear();
                    currentPage = 0;
                }
                foreach (WallpaperFavoriteRecord record in result.Records)
                {
                    if (record?.Id == null || record.Id <= 0)
                        continue;
                    var wallpaper = record.Wallpaper ?? new WallpaperCatalogRecord { Id = record.Id, Title = record.Title };
                    var item = new OnlineWallpaperItem(record.Id.Value, wallpaper, resources) { IsFavorite = true };
                    if (!record.Available)
                        item.MarkUnavailable();
                    Favorites.Add(item);
                }
                currentPage = page;
                HasMore = result.Records.Count > 0 && (long)page * PageSize < result.Total.Value;
                StatusText = Favorites.Count == 0 ? resources.GetString("FavoritesEmpty") :
                    HasMore ? string.Empty : resources.GetString("FavoritesNoMore");
                FavoriteStatusText = string.Empty;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                if (id != requestId || generation != accountService.SessionGeneration)
                    return;
                var error = GetErrorMessage(ex);
                StatusText = refresh && Favorites.Count > 0 ?
                    string.Format(CultureInfo.CurrentCulture, resources.GetString("FavoritesRefreshFailed"), error) : error;
            }
            finally
            {
                if (id == requestId)
                    IsLoading = false;
            }
        }

        private void AccountService_StateChanged(object sender, EventArgs e)
        {
            var generation = accountService.SessionGeneration;
            var username = accountService.Username;
            if (generation == observedSessionGeneration && string.Equals(username, observedUsername, StringComparison.Ordinal))
                return;

            observedSessionGeneration = generation;
            observedUsername = username;
            ShowAccountAction = !accountService.IsSignedIn || accountService.PasswordChangeRequired;
            CancelPageRequest();
            Favorites.Clear();
            currentPage = 0;
            HasMore = false;
            StatusText = accountService.IsSignedIn ? resources.GetString("FavoritesLoading") :
                resources.GetString("FavoritesSignInRequired");
        }

        private void CancelPageRequest()
        {
            requestId++;
            request?.Cancel();
            request?.Dispose();
            request = null;
            IsLoading = false;
        }

        private string GetErrorMessage(Exception exception)
        {
            if (exception is OperationCanceledException)
                return resources.GetString("OnlineWallpaperTimeoutError");
            if (exception is FormatException || exception is Newtonsoft.Json.JsonException)
                return resources.GetString("OnlineWallpaperFormatError");
            if (exception is InvalidOperationException)
                return string.Format(CultureInfo.CurrentCulture, resources.GetString("OnlineWallpaperBusinessError"), exception.Message);
            return string.Format(CultureInfo.CurrentCulture, resources.GetString("OnlineWallpaperHttpError"), exception.Message);
        }
    }
}

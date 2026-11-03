using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common.Services;
using Lively.Models.Enums;
using Lively.Models.OnlineWallpaper;
using Lively.UI.Shared.Services;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.UI.Shared.ViewModels
{
    public sealed partial class FavoritesViewModel : ObservableObject
    {
        private const int PageSize = 20;
        private static readonly TimeSpan UndoDelay = TimeSpan.FromSeconds(5);
        private readonly ClientAccountService accountService;
        private readonly IMainNavigator navigator;
        private readonly IResourceService resources;
        private readonly IDialogService dialogService;
        private readonly LibraryViewModel libraryViewModel;
        private readonly OnlineWallpaperViewModel onlineWallpaperViewModel;
        private readonly HashSet<long> loadedIds = new();
        private CancellationTokenSource request;
        private CancellationTokenSource pendingRemovalRequest;
        private OnlineWallpaperItem pendingRemoval;
        private int pendingRemovalIndex;
        private long pendingRemovalSession;
        private int currentPage;
        private long requestId;
        private long observedSessionGeneration;
        private string observedUsername;
        private string submittedSearchText = string.Empty;
        private int? typeFilter;
        private int? sourceFilter;
        private bool loaded;
        private bool isPageActive;
        private bool retryRefresh;

        public FavoritesViewModel(ClientAccountService accountService, IMainNavigator navigator,
            IResourceService resources, IDialogService dialogService, LibraryViewModel libraryViewModel,
            OnlineWallpaperViewModel onlineWallpaperViewModel)
        {
            this.accountService = accountService;
            this.navigator = navigator;
            this.resources = resources;
            this.dialogService = dialogService;
            this.libraryViewModel = libraryViewModel;
            this.onlineWallpaperViewModel = onlineWallpaperViewModel;
            libraryViewModel.OnlineWallpaperDeleted += LibraryViewModel_OnlineWallpaperDeleted;
            Favorites.CollectionChanged += Favorites_CollectionChanged;
            StatusText = resources.GetString("FavoritesLoading");
            observedSessionGeneration = accountService.SessionGeneration;
            observedUsername = accountService.Username;
            ShowAccountAction = !accountService.IsSignedIn;
        }

        public ObservableCollection<OnlineWallpaperItem> Favorites { get; } = new();
        public ObservableCollection<OnlineWallpaperItem> FilteredFavorites { get; } = new();

        [ObservableProperty]
        private string searchText = string.Empty;

        private void LibraryViewModel_OnlineWallpaperDeleted(object sender, long remoteId)
        {
            foreach (var item in Favorites)
            {
                if (item.Id == remoteId)
                    item.SetDownloadedWallpaper(null);
            }
        }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPageStatus))]
        [NotifyPropertyChangedFor(nameof(PageStatusMessage))]
        [NotifyPropertyChangedFor(nameof(CanLoadMore))]
        [NotifyPropertyChangedFor(nameof(CanRetry))]
        [NotifyPropertyChangedFor(nameof(EndOfListMessage))]
        [NotifyPropertyChangedFor(nameof(EmptyStateMessage))]
        private bool isLoading;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanLoadMore))]
        [NotifyPropertyChangedFor(nameof(EndOfListMessage))]
        [NotifyPropertyChangedFor(nameof(EmptyStateMessage))]
        private bool hasMore;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPageStatus))]
        [NotifyPropertyChangedFor(nameof(CanLoadMore))]
        [NotifyPropertyChangedFor(nameof(CanRetry))]
        [NotifyPropertyChangedFor(nameof(EndOfListMessage))]
        [NotifyPropertyChangedFor(nameof(EmptyStateMessage))]
        private bool hasLoadError;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPageStatus))]
        [NotifyPropertyChangedFor(nameof(PageStatusMessage))]
        [NotifyPropertyChangedFor(nameof(EndOfListMessage))]
        [NotifyPropertyChangedFor(nameof(EmptyStateMessage))]
        private string statusText;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPageStatus))]
        [NotifyPropertyChangedFor(nameof(PageStatusMessage))]
        private string favoriteStatusText;

        [ObservableProperty]
        private bool showAccountAction;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPageStatus))]
        private bool canUndoRemoval;

        public bool CanLoadMore => HasMore && !IsLoading && !HasLoadError;
        public bool CanRetry => HasLoadError && !IsLoading;
        public bool HasActiveFilters => !string.IsNullOrWhiteSpace(submittedSearchText) || typeFilter.HasValue || sourceFilter.HasValue;
        public bool HasPageStatus => IsLoading || HasLoadError ||
            (!IsEmptyState && !IsNoMoreStatus && !string.IsNullOrWhiteSpace(StatusText)) ||
            !string.IsNullOrWhiteSpace(FavoriteStatusText);
        public string PageStatusMessage => IsLoading ? resources.GetString("FavoritesLoading") :
            !string.IsNullOrWhiteSpace(FavoriteStatusText) ? FavoriteStatusText :
            IsNoMoreStatus ? (Favorites.Count == 0 ? resources.GetString("FavoritesEmpty") :
                HasActiveFilters && FilteredFavorites.Count == 0 ? resources.GetString("FavoritesFilterEmpty") : string.Empty) : StatusText;
        public string EndOfListMessage => IsEndOfList && FilteredFavorites.Count > 0 ? resources.GetString("FavoritesNoMore") : null;
        public string EmptyStateMessage => IsLoading || HasLoadError ? null :
            StatusText == resources.GetString("FavoritesEmpty") ? StatusText :
            IsNoMoreStatus && Favorites.Count == 0 ? resources.GetString("FavoritesEmpty") :
            IsNoMoreStatus && HasActiveFilters && FilteredFavorites.Count == 0 ? resources.GetString("FavoritesFilterEmpty") : null;
        private bool IsNoMoreStatus => StatusText == resources.GetString("FavoritesNoMore");
        private bool IsEmptyState => StatusText == resources.GetString("FavoritesEmpty") ||
            IsNoMoreStatus && (Favorites.Count == 0 || HasActiveFilters && FilteredFavorites.Count == 0);
        private bool IsEndOfList => !IsLoading && !HasLoadError && !HasMore && Favorites.Count > 0 && IsNoMoreStatus;

        public void SubmitSearch(string title)
        {
            SearchText = title?.Trim() ?? string.Empty;
            if (string.Equals(submittedSearchText, SearchText, StringComparison.Ordinal))
                return;
            submittedSearchText = SearchText;
            FiltersChanged();
        }

        public void SetTypeFilter(int? type)
        {
            if (typeFilter == type)
                return;
            typeFilter = type;
            FiltersChanged();
        }

        public void SetSourceFilter(int? source)
        {
            if (sourceFilter == source)
                return;
            sourceFilter = source;
            FiltersChanged();
        }

        public void ClearFilters()
        {
            SearchText = string.Empty;
            submittedSearchText = string.Empty;
            typeFilter = null;
            sourceFilter = null;
            FiltersChanged();
        }

        private void Favorites_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            UpdateFilteredFavorites();
            OnPropertyChanged(nameof(HasPageStatus));
            OnPropertyChanged(nameof(PageStatusMessage));
            OnPropertyChanged(nameof(EndOfListMessage));
            OnPropertyChanged(nameof(EmptyStateMessage));
        }

        private void FiltersChanged()
        {
            UpdateFilteredFavorites();
            OnPropertyChanged(nameof(HasActiveFilters));
            OnPropertyChanged(nameof(HasPageStatus));
            OnPropertyChanged(nameof(PageStatusMessage));
            OnPropertyChanged(nameof(EndOfListMessage));
            OnPropertyChanged(nameof(EmptyStateMessage));
        }

        private void UpdateFilteredFavorites()
        {
            var filtered = Favorites.Where(item =>
                (string.IsNullOrWhiteSpace(submittedSearchText) || item.Title?.Contains(submittedSearchText, StringComparison.OrdinalIgnoreCase) == true) &&
                (!typeFilter.HasValue || item.Type == typeFilter) &&
                (!sourceFilter.HasValue || item.Source == sourceFilter)).ToList();
            var prefix = 0;
            while (prefix < FilteredFavorites.Count && prefix < filtered.Count &&
                ReferenceEquals(FilteredFavorites[prefix], filtered[prefix]))
                prefix++;
            var oldTail = FilteredFavorites.Count - 1;
            var newTail = filtered.Count - 1;
            while (oldTail >= prefix && newTail >= prefix && ReferenceEquals(FilteredFavorites[oldTail], filtered[newTail]))
            {
                oldTail--;
                newTail--;
            }
            for (var i = oldTail; i >= prefix; i--)
                FilteredFavorites.RemoveAt(i);
            for (var i = prefix; i <= newTail; i++)
                FilteredFavorites.Insert(i, filtered[i]);
        }

        [RelayCommand]
        private void SignIn() => navigator.OpenAccount();

        [RelayCommand]
        private async Task Refresh() => await LoadAsync(true);

        [RelayCommand]
        private async Task RetryLoading()
        {
            if (CanRetry)
                await LoadAsync(retryRefresh, false);
        }

        public void OnNavigatedTo()
        {
            isPageActive = true;
            accountService.StateChanged -= AccountService_StateChanged;
            accountService.StateChanged += AccountService_StateChanged;
            if (accountService.SessionGeneration != observedSessionGeneration ||
                !string.Equals(accountService.Username, observedUsername, StringComparison.Ordinal))
                AccountService_StateChanged(accountService, EventArgs.Empty);
            if (!loaded)
                _ = LoadInitialAsync();
        }

        public void OnNavigatedFrom()
        {
            isPageActive = false;
            accountService.StateChanged -= AccountService_StateChanged;
            if (IsLoading && Favorites.Count == 0)
                loaded = false;
            CancelPageRequest();
        }

        [RelayCommand]
        private async Task LoadMore()
        {
            if (isPageActive && CanLoadMore)
                await LoadPageAsync(false, false);
        }

        public async Task LoadInitialAsync()
        {
            if (!isPageActive || loaded)
                return;
            loaded = true;
            await LoadAsync(true);
        }

        public async Task RefreshAsync() => await LoadAsync(true);

        public async Task RefreshFromBackgroundAsync() => await LoadAsync(true, false);

        public Task DownloadItemAsync(OnlineWallpaperItem item) => onlineWallpaperViewModel.DownloadCommand.ExecuteAsync(item);

        public void CancelDownloadItem(OnlineWallpaperItem item) => onlineWallpaperViewModel.CancelDownloadItemCommand.Execute(item);

        public Task SetDownloadedWallpaperAsync(OnlineWallpaperItem item) => onlineWallpaperViewModel.SetDownloadedWallpaperAsync(item);

        public Task ShowOnDiskAsync(OnlineWallpaperItem item) => onlineWallpaperViewModel.ShowOnDiskAsync(item);

        public async Task RemoveFavoriteAsync(OnlineWallpaperItem item)
        {
            if (item == null || !item.IsFavorite || !Favorites.Contains(item))
                return;
            var generation = accountService.SessionGeneration;
            if (item.IsUnavailable)
            {
                if (!await dialogService.ShowConfirmationDialogAsync(
                    resources.GetString("FavoritesUnavailableRemoveConfirmation")))
                    return;
                if (generation != accountService.SessionGeneration || !Favorites.Contains(item))
                    return;
            }

            if (pendingRemoval != null)
                await CommitPendingRemovalAsync();
            if (generation != accountService.SessionGeneration || !Favorites.Contains(item) || !item.IsFavorite)
                return;

            var index = Favorites.IndexOf(item);
            Favorites.Remove(item);
            if (item.IsUnavailable)
            {
                await RemoveUnavailableFavoriteAsync(item, index, generation);
                return;
            }

            pendingRemoval = item;
            pendingRemovalIndex = index;
            pendingRemovalSession = generation;
            pendingRemovalRequest = new CancellationTokenSource();
            CanUndoRemoval = true;
            FavoriteStatusText = resources.GetString("FavoritesRemovedUndo");
            _ = CommitPendingRemovalAfterDelayAsync(item, index, generation, pendingRemovalRequest);
        }

        [RelayCommand]
        private void UndoRemoval()
        {
            if (pendingRemoval == null)
                return;
            pendingRemovalRequest?.Cancel();
            RestoreFavorite(pendingRemoval, pendingRemovalIndex);
            ClearPendingRemoval();
            FavoriteStatusText = resources.GetString("FavoritesRemovalUndone");
        }

        private async Task LoadAsync(bool refresh, bool confirmActiveUse = true)
        {
            var generation = accountService.SessionGeneration;
            try
            {
                await accountService.RestoreAsync(CancellationToken.None);
                ShowAccountAction = !accountService.IsSignedIn;
                if (!accountService.IsSignedIn)
                {
                    CancelPageRequest();
                    Favorites.Clear();
                    loadedIds.Clear();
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
                retryRefresh = refresh;
                HasLoadError = true;
                var error = GetErrorMessage(ex);
                StatusText = Favorites.Count > 0
                    ? string.Format(CultureInfo.CurrentCulture, resources.GetString("FavoritesRefreshFailed"), error)
                    : error;
            }
        }

        private async Task LoadPageAsync(bool refresh, bool confirmActiveUse = true)
        {
            if (!isPageActive)
                return;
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
            HasLoadError = false;
            retryRefresh = refresh;
            if (Favorites.Count == 0)
                StatusText = resources.GetString("FavoritesLoading");

            try
            {
                WallpaperFavoritePage result = await accountService.GetFavoritesPageAsync(page, token, confirmActiveUse);
                if (token.IsCancellationRequested || id != requestId || generation != accountService.SessionGeneration)
                    return;
                var pageIds = refresh ? new HashSet<long>() : new HashSet<long>(loadedIds);
                var received = new List<OnlineWallpaperItem>(result.Records.Count);
                foreach (WallpaperFavoriteRecord record in result.Records)
                {
                    if (record?.Id == null || record.Id <= 0 || !pageIds.Add(record.Id.Value))
                        continue;
                    if (pendingRemoval?.Id == record.Id.Value)
                        continue;

                    var wallpaper = record.Wallpaper ?? new WallpaperCatalogRecord { Id = record.Id, Title = record.Title };
                    var item = new OnlineWallpaperItem(record.Id.Value, wallpaper, resources) { IsFavorite = true };
                    if (!record.Available)
                        item.MarkUnavailable();
                    item.SetDownloadedWallpaper(await libraryViewModel.FindOnlineWallpaperAsync(item.Id, token));
                    if (token.IsCancellationRequested || id != requestId || generation != accountService.SessionGeneration)
                        return;
                    received.Add(item);
                }
                if (refresh)
                    Favorites.Clear();
                loadedIds.Clear();
                loadedIds.UnionWith(pageIds);
                foreach (var item in received)
                    Favorites.Add(item);
                currentPage = page;
                HasMore = result.Records.Count > 0 && (long)page * PageSize < result.Total.Value;
                HasLoadError = false;
                StatusText = Favorites.Count == 0 ? resources.GetString("FavoritesEmpty") :
                    HasMore ? string.Empty : resources.GetString("FavoritesNoMore");
                FavoriteStatusText = pendingRemoval == null ? string.Empty : FavoriteStatusText;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                if (id != requestId || generation != accountService.SessionGeneration)
                    return;
                retryRefresh = refresh;
                HasLoadError = true;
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

        private async Task CommitPendingRemovalAfterDelayAsync(OnlineWallpaperItem item, int index,
            long generation, CancellationTokenSource cancellation)
        {
            try
            {
                await Task.Delay(UndoDelay, cancellation.Token);
                if (pendingRemoval == item)
                    await CommitFavoriteRemovalAsync(item, index, generation);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }
        }

        private async Task CommitPendingRemovalAsync()
        {
            var item = pendingRemoval;
            if (item == null)
                return;
            pendingRemovalRequest?.Cancel();
            await CommitFavoriteRemovalAsync(item, pendingRemovalIndex, pendingRemovalSession);
        }

        private async Task CommitFavoriteRemovalAsync(OnlineWallpaperItem item, int index, long generation)
        {
            if (pendingRemoval != item)
                return;
            ClearPendingRemoval();
            try
            {
                await accountService.RemoveFavoriteAsync(item.Id, CancellationToken.None, generation);
                if (generation == accountService.SessionGeneration)
                    FavoriteStatusText = string.Empty;
            }
            catch (Exception ex)
            {
                if (generation != accountService.SessionGeneration)
                    return;
                RestoreFavorite(item, index);
                FavoriteStatusText = string.Format(CultureInfo.CurrentCulture,
                    resources.GetString("OnlineWallpaperFavoriteFailed"), GetErrorMessage(ex));
            }
        }

        private async Task RemoveUnavailableFavoriteAsync(OnlineWallpaperItem item, int index, long generation)
        {
            try
            {
                await accountService.RemoveFavoriteAsync(item.Id, CancellationToken.None, generation);
                if (generation == accountService.SessionGeneration)
                    FavoriteStatusText = resources.GetString("OnlineWallpaperFavoriteRemoved");
            }
            catch (Exception ex)
            {
                if (generation == accountService.SessionGeneration)
                {
                    RestoreFavorite(item, index);
                    FavoriteStatusText = string.Format(CultureInfo.CurrentCulture,
                        resources.GetString("OnlineWallpaperFavoriteFailed"), GetErrorMessage(ex));
                }
            }
        }

        private void RestoreFavorite(OnlineWallpaperItem item, int index)
        {
            if (Favorites.Contains(item))
                return;
            Favorites.Insert(Math.Min(index, Favorites.Count), item);
            StatusText = string.Empty;
        }

        private void ClearPendingRemoval()
        {
            CanUndoRemoval = false;
            pendingRemovalRequest?.Dispose();
            pendingRemovalRequest = null;
            pendingRemoval = null;
        }

        private void AccountService_StateChanged(object sender, EventArgs e)
        {
            var generation = accountService.SessionGeneration;
            var username = accountService.Username;
            if (generation == observedSessionGeneration && string.Equals(username, observedUsername, StringComparison.Ordinal))
                return;

            observedSessionGeneration = generation;
            observedUsername = username;
            CancelPendingRemoval();
            CancelPageRequest();
            Favorites.Clear();
            loadedIds.Clear();
            currentPage = 0;
            HasMore = false;
            HasLoadError = false;
            loaded = false;
            ShowAccountAction = !accountService.IsSignedIn;
            StatusText = accountService.IsSignedIn ? resources.GetString("FavoritesLoading") :
                resources.GetString("FavoritesSignInRequired");
            if (isPageActive && accountService.IsSignedIn)
                _ = LoadInitialAsync();
        }

        private void CancelPendingRemoval()
        {
            pendingRemovalRequest?.Cancel();
            ClearPendingRemoval();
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

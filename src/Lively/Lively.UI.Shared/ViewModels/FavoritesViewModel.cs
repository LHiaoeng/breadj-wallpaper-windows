using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common.Services;
using Lively.Grpc.Client;
using Lively.Models;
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
        private readonly IDesktopCoreClient desktopCore;
        private readonly IDispatcherService dispatcher;
        private readonly TimeProvider timeProvider;
        private readonly HashSet<long> loadedIds = new();
        private readonly HashSet<long> removalsInFlight = new();
        private CancellationTokenSource request;
        private CancellationTokenSource pendingRemovalRequest;
        private OnlineWallpaperItem pendingRemoval;
        private int pendingRemovalIndex;
        private long pendingRemovalSession;
        private long? loadedServerPrefix;
        private long favoriteRevision;
        private long requestId;
        private long observedSessionGeneration;
        private string observedUsername;
        private string submittedSearchText = string.Empty;
        private int? typeFilter;
        private int? sourceFilter;
        private bool loaded;
        private bool isPageActive;
        private bool retryRefresh;
        private bool suppressCollectionNotifications;

        public FavoritesViewModel(ClientAccountService accountService, IMainNavigator navigator,
            IResourceService resources, IDialogService dialogService, LibraryViewModel libraryViewModel,
            OnlineWallpaperViewModel onlineWallpaperViewModel, IDesktopCoreClient desktopCore, IDispatcherService dispatcher)
            : this(accountService, navigator, resources, dialogService, libraryViewModel, onlineWallpaperViewModel,
                desktopCore, dispatcher, TimeProvider.System)
        {
        }

        internal FavoritesViewModel(ClientAccountService accountService, IMainNavigator navigator,
            IResourceService resources, IDialogService dialogService, LibraryViewModel libraryViewModel,
            OnlineWallpaperViewModel onlineWallpaperViewModel, IDesktopCoreClient desktopCore, IDispatcherService dispatcher,
            TimeProvider timeProvider)
        {
            this.accountService = accountService;
            this.navigator = navigator;
            this.resources = resources;
            this.dialogService = dialogService;
            this.libraryViewModel = libraryViewModel;
            this.onlineWallpaperViewModel = onlineWallpaperViewModel;
            this.desktopCore = desktopCore;
            this.dispatcher = dispatcher;
            this.timeProvider = timeProvider;
            libraryViewModel.OnlineWallpaperChanged += LibraryViewModel_OnlineWallpaperChanged;
            Favorites.CollectionChanged += Favorites_CollectionChanged;
            StatusText = resources.GetString("FavoritesLoading");
            observedSessionGeneration = accountService.SessionGeneration;
            observedUsername = accountService.Username;
            ShowAccountAction = !accountService.IsSignedIn;
            accountService.StateChanged += AccountService_StateChanged;
            accountService.FavoriteChanged += AccountService_FavoriteChanged;
        }

        public ObservableCollection<OnlineWallpaperItem> Favorites { get; } = new();
        public ObservableCollection<OnlineWallpaperItem> FilteredFavorites { get; } = new();

        [ObservableProperty]
        private string searchText = string.Empty;

        private void LibraryViewModel_OnlineWallpaperChanged(object sender, (long RemoteId, LibraryModel Model) change)
        {
            dispatcher.TryEnqueue(() => OnlineWallpaperViewModel.UpdateDownloadedWallpaper(Favorites, change, desktopCore));
        }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPageErrorBanner))]
        [NotifyPropertyChangedFor(nameof(PageErrorMessage))]
        [NotifyPropertyChangedFor(nameof(ShowLoadMoreLoading))]
        [NotifyPropertyChangedFor(nameof(CanLoadMore))]
        [NotifyPropertyChangedFor(nameof(CanRetry))]
        [NotifyPropertyChangedFor(nameof(EndOfListMessage))]
        [NotifyPropertyChangedFor(nameof(EmptyStateMessage))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyState))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyClearFilters))]
        [NotifyPropertyChangedFor(nameof(ShowInitialLoading))]
        private bool isLoading;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanLoadMore))]
        [NotifyPropertyChangedFor(nameof(EndOfListMessage))]
        [NotifyPropertyChangedFor(nameof(EmptyStateMessage))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyState))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyClearFilters))]
        private bool hasMore;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPageErrorBanner))]
        [NotifyPropertyChangedFor(nameof(PageErrorMessage))]
        [NotifyPropertyChangedFor(nameof(CanLoadMore))]
        [NotifyPropertyChangedFor(nameof(CanRetry))]
        [NotifyPropertyChangedFor(nameof(EndOfListMessage))]
        [NotifyPropertyChangedFor(nameof(EmptyStateMessage))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyState))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyClearFilters))]
        private bool hasLoadError;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPageErrorBanner))]
        [NotifyPropertyChangedFor(nameof(PageErrorMessage))]
        [NotifyPropertyChangedFor(nameof(EndOfListMessage))]
        [NotifyPropertyChangedFor(nameof(EmptyStateMessage))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyState))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyClearFilters))]
        private string statusText;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasActionNotice))]
        private string actionNoticeText;

        [ObservableProperty]
        private string actionNoticeSeverity = "Informational";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasActionNoticeAction))]
        [NotifyPropertyChangedFor(nameof(ActionNoticeActionText))]
        private OnlineWallpaperItem actionNoticeSetWallpaperItem;

        [ObservableProperty]
        private long actionNoticeVersion;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowContentGrid))]
        [NotifyPropertyChangedFor(nameof(HasPageErrorBanner))]
        [NotifyPropertyChangedFor(nameof(ShowLoadMoreLoading))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyState))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyClearFilters))]
        [NotifyPropertyChangedFor(nameof(ShowInitialLoading))]
        private bool showAccountAction;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasActionNoticeAction))]
        [NotifyPropertyChangedFor(nameof(ActionNoticeActionText))]
        [NotifyPropertyChangedFor(nameof(ActionNoticeCommand))]
        private bool canUndoRemoval;

        public bool CanLoadMore => HasMore && !IsLoading && !HasLoadError;
        public bool CanRetry => HasLoadError && !IsLoading;
        public bool ShowContentGrid => !ShowAccountAction;
        public bool ShowInitialLoading => !ShowAccountAction && IsLoading && Favorites.Count == 0;
        public bool ShowLoadMoreLoading => !ShowAccountAction && IsLoading && Favorites.Count > 0;
        public bool HasPageErrorBanner => !ShowAccountAction && HasLoadError && !string.IsNullOrWhiteSpace(StatusText);
        public string PageErrorMessage => HasLoadError ? StatusText : null;
        public string LoadingMessage => resources.GetString("FavoritesLoading");
        public bool HasActionNotice => !string.IsNullOrWhiteSpace(ActionNoticeText);
        public bool HasActionNoticeAction => CanUndoRemoval ||
            (ActionNoticeSetWallpaperItem != null && ActionNoticeSetWallpaperItem.CanSetWallpaper);
        public IRelayCommand ActionNoticeCommand => CanUndoRemoval ? UndoRemovalCommand : ApplyActionNoticeWallpaperCommand;
        public string ActionNoticeActionText => CanUndoRemoval
            ? resources.GetString("FavoritesUndo/Content")
            : resources.GetString("OnlineWallpaperSetDownloaded/Content");
        public bool HasActiveFilters => !string.IsNullOrWhiteSpace(submittedSearchText) || typeFilter.HasValue || sourceFilter.HasValue;
        public string EndOfListMessage => IsEndOfList && FilteredFavorites.Count > 0 ? resources.GetString("FavoritesNoMore") : null;
        public string EmptyStateMessage => IsLoading || HasLoadError ? null :
            StatusText == resources.GetString("FavoritesEmpty") ? StatusText :
            IsNoMoreStatus && Favorites.Count == 0 ? resources.GetString("FavoritesEmpty") :
            IsNoMoreStatus && HasActiveFilters && FilteredFavorites.Count == 0 ? resources.GetString("FavoritesFilterEmpty") : null;
        public bool ShowEmptyState => !ShowAccountAction && !string.IsNullOrWhiteSpace(EmptyStateMessage);
        public bool ShowEmptyClearFilters => ShowEmptyState && HasActiveFilters;
        private bool IsNoMoreStatus => StatusText == resources.GetString("FavoritesNoMore");
        private bool IsEndOfList => !IsLoading && !HasLoadError && !HasMore && Favorites.Count > 0 && IsNoMoreStatus;

        private void ShowActionNotice(string message, string severity = "Informational", OnlineWallpaperItem setWallpaperItem = null)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            ActionNoticeSetWallpaperItem = CanUndoRemoval ? null : setWallpaperItem;
            ActionNoticeSeverity = severity;
            ActionNoticeText = message;
            ActionNoticeVersion++;
        }

        public void ClearActionNotice()
        {
            if (CanUndoRemoval)
                return;
            ClearActionNoticeCore();
        }

        public void DismissActionNotice()
        {
            if (CanUndoRemoval)
            {
                _ = CommitPendingRemovalAsync();
                return;
            }

            ClearActionNoticeCore();
        }

        private void ClearActionNoticeCore()
        {
            ActionNoticeSetWallpaperItem = null;
            ActionNoticeText = string.Empty;
            ActionNoticeSeverity = "Informational";
        }

        [RelayCommand]
        private async Task ApplyActionNoticeWallpaper()
        {
            var item = ActionNoticeSetWallpaperItem;
            ClearActionNotice();
            if (item != null)
                await SetDownloadedWallpaperAsync(item);
        }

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
            if (suppressCollectionNotifications)
                return;

            if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems.Count == 1)
            {
                var item = (OnlineWallpaperItem)e.NewItems[0];
                if (MatchesFilters(item))
                    FilteredFavorites.Insert(Favorites.Take(e.NewStartingIndex).Count(MatchesFilters), item);
            }
            else if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems.Count == 1)
            {
                FilteredFavorites.Remove((OnlineWallpaperItem)e.OldItems[0]);
            }
            else
            {
                UpdateFilteredFavorites();
            }
            NotifyFavoritesDerivedState();
        }

        private void NotifyFavoritesDerivedState()
        {
            OnPropertyChanged(nameof(HasPageErrorBanner));
            OnPropertyChanged(nameof(PageErrorMessage));
            OnPropertyChanged(nameof(ShowLoadMoreLoading));
            OnPropertyChanged(nameof(EndOfListMessage));
            OnPropertyChanged(nameof(EmptyStateMessage));
            OnPropertyChanged(nameof(ShowEmptyState));
            OnPropertyChanged(nameof(ShowEmptyClearFilters));
            OnPropertyChanged(nameof(ShowInitialLoading));
        }

        private void FiltersChanged()
        {
            UpdateFilteredFavorites();
            OnPropertyChanged(nameof(HasActiveFilters));
            OnPropertyChanged(nameof(HasPageErrorBanner));
            OnPropertyChanged(nameof(PageErrorMessage));
            OnPropertyChanged(nameof(ShowLoadMoreLoading));
            OnPropertyChanged(nameof(EndOfListMessage));
            OnPropertyChanged(nameof(EmptyStateMessage));
            OnPropertyChanged(nameof(ShowEmptyState));
            OnPropertyChanged(nameof(ShowEmptyClearFilters));
            OnPropertyChanged(nameof(ShowInitialLoading));
        }

        private void UpdateFilteredFavorites()
        {
            var filtered = Favorites.Where(MatchesFilters).ToList();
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

        private bool MatchesFilters(OnlineWallpaperItem item) =>
            (string.IsNullOrWhiteSpace(submittedSearchText) || item.Title?.Contains(submittedSearchText, StringComparison.OrdinalIgnoreCase) == true) &&
            (!typeFilter.HasValue || item.Type == typeFilter) &&
            (!sourceFilter.HasValue || item.Source == sourceFilter);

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
            onlineWallpaperViewModel.ActionNoticeRaised -= OnlineWallpaperViewModel_ActionNoticeRaised;
            onlineWallpaperViewModel.ActionNoticeRaised += OnlineWallpaperViewModel_ActionNoticeRaised;
            desktopCore.WallpaperChanged -= DesktopCore_WallpaperChanged;
            desktopCore.WallpaperChanged += DesktopCore_WallpaperChanged;
            OnlineWallpaperViewModel.SyncActiveWallpaperStates(Favorites, desktopCore);
            if (accountService.SessionGeneration != observedSessionGeneration ||
                !string.Equals(accountService.Username, observedUsername, StringComparison.Ordinal))
                AccountService_StateChanged(accountService, EventArgs.Empty);
        }

        public void OnNavigatedFrom()
        {
            isPageActive = false;
            onlineWallpaperViewModel.ActionNoticeRaised -= OnlineWallpaperViewModel_ActionNoticeRaised;
            desktopCore.WallpaperChanged -= DesktopCore_WallpaperChanged;
            ClearActionNotice();
            if (IsLoading && !loadedServerPrefix.HasValue)
                loaded = false;
            CancelPageRequest();
        }

        private void DesktopCore_WallpaperChanged(object sender, EventArgs e)
        {
            dispatcher.TryEnqueue(() => OnlineWallpaperViewModel.SyncActiveWallpaperStates(Favorites, desktopCore));
        }

        private void OnlineWallpaperViewModel_ActionNoticeRaised(string message, string severity, OnlineWallpaperItem setWallpaperItem)
        {
            if (isPageActive && !CanUndoRemoval)
                ShowActionNotice(message, severity, setWallpaperItem);
        }

        private void AccountService_FavoriteChanged(long generation, long wallpaperId, WallpaperCatalogRecord wallpaper)
        {
            if (generation != observedSessionGeneration)
                return;

            favoriteRevision++;
            var awaitingUndo = pendingRemoval?.Id == wallpaperId ? pendingRemoval : null;
            var restoreIndex = pendingRemovalIndex;
            if (awaitingUndo != null)
            {
                CancelPendingRemoval();
                ClearActionNoticeCore();
            }

            if (wallpaper == null)
            {
                // A deletion can move an unread item into the previous server page.
                if (loadedServerPrefix > 0)
                    loadedServerPrefix--;
                loadedIds.Remove(wallpaperId);
                var item = Favorites.FirstOrDefault(favorite => favorite.Id == wallpaperId);
                if (item != null)
                    Favorites.Remove(item);
            }
            else if (awaitingUndo != null)
            {
                RestoreFavorite(awaitingUndo, restoreIndex);
            }
            else if (loadedIds.Add(wallpaperId) || !Favorites.Any(item => item.Id == wallpaperId))
            {
                var item = new OnlineWallpaperItem(wallpaperId, wallpaper, resources) { IsFavorite = true };
                Favorites.Insert(0, item);
                _ = PopulateDownloadedWallpapersAsync(new[] { item }, null, generation, CancellationToken.None);
            }

            UpdateFavoritesStatus();
        }

        private void UpdateFavoritesStatus()
        {
            if (!loadedServerPrefix.HasValue || HasLoadError)
                return;
            StatusText = HasMore ? string.Empty : Favorites.Count == 0 ?
                resources.GetString("FavoritesEmpty") : resources.GetString("FavoritesNoMore");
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

        public Task RedownloadItemAsync(OnlineWallpaperItem item) => onlineWallpaperViewModel.RedownloadAsync(item);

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
            onlineWallpaperViewModel.SetFavoriteRemovalPending(item.Id, true);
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
            ShowActionNotice(resources.GetString("FavoritesRemovedUndo"), "Informational");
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
            ShowActionNotice(resources.GetString("FavoritesRemovalUndone"), "Success");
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
                    loadedServerPrefix = null;
                    HasMore = false;
                    StatusText = resources.GetString("FavoritesSignInRequired");
                    return;
                }
                if (confirmActiveUse)
                    _ = accountService.ConfirmActiveUseAsync(CancellationToken.None);
                await LoadPageAsync(refresh, false);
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
            IsLoading = true;
            HasLoadError = false;
            retryRefresh = refresh;
            if (Favorites.Count == 0)
                StatusText = resources.GetString("FavoritesLoading");

            try
            {
                int page;
                long revision;
                WallpaperFavoritePage result;
                do
                {
                    revision = favoriteRevision;
                    page = refresh ? 1 : (int)(loadedServerPrefix.GetValueOrDefault() / PageSize) + 1;
                    result = await accountService.GetFavoritesPageAsync(page, token, confirmActiveUse);
                    if (token.IsCancellationRequested || id != requestId || generation != accountService.SessionGeneration)
                        return;
                }
                while (revision != favoriteRevision);
                var pageIds = refresh ? new HashSet<long>() : new HashSet<long>(loadedIds);
                var received = new List<OnlineWallpaperItem>(result.Records.Count);
                foreach (WallpaperFavoriteRecord record in result.Records)
                {
                    if (record?.Id == null || record.Id <= 0 || !pageIds.Add(record.Id.Value))
                        continue;
                    if (pendingRemoval?.Id == record.Id.Value || removalsInFlight.Contains(record.Id.Value))
                        continue;

                    var wallpaper = record.Wallpaper ?? new WallpaperCatalogRecord { Id = record.Id, Title = record.Title };
                    var item = new OnlineWallpaperItem(record.Id.Value, wallpaper, resources) { IsFavorite = true };
                    if (!record.Available)
                        item.MarkUnavailable();
                    received.Add(item);
                }

                suppressCollectionNotifications = true;
                try
                {
                    if (refresh)
                        Favorites.Clear();
                    loadedIds.Clear();
                    loadedIds.UnionWith(pageIds);
                    foreach (var item in received)
                        Favorites.Add(item);
                }
                finally
                {
                    suppressCollectionNotifications = false;
                    UpdateFilteredFavorites();
                    NotifyFavoritesDerivedState();
                }

                loadedServerPrefix = (long)page * PageSize;
                HasMore = result.Records.Count > 0 && (long)page * PageSize < result.Total.Value;
                HasLoadError = false;
                UpdateFavoritesStatus();

                if (received.Count > 0)
                    _ = PopulateDownloadedWallpapersAsync(received, id, generation, token);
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

        private async Task PopulateDownloadedWallpapersAsync(
            IReadOnlyList<OnlineWallpaperItem> items,
            long? id,
            long generation,
            CancellationToken token)
        {
            try
            {
                var ids = items.Where(item => !item.IsUnavailable).Select(item => item.Id).ToArray();
                if (ids.Length == 0)
                    return;
                var downloaded = await libraryViewModel.FindOnlineWallpapersAsync(ids, token);
                if (token.IsCancellationRequested || (id.HasValue && id.Value != requestId) || generation != accountService.SessionGeneration)
                    return;

                foreach (var item in items)
                {
                    if (downloaded.TryGetValue(item.Id, out var model) && !item.IsDownloading && libraryViewModel.LibraryItems.Contains(model))
                        item.SetDownloadedWallpaper(model);
                }
                OnlineWallpaperViewModel.SyncActiveWallpaperStates(items, desktopCore);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch
            {
            }
        }

        private async Task CommitPendingRemovalAfterDelayAsync(OnlineWallpaperItem item, int index,
            long generation, CancellationTokenSource cancellation)
        {
            try
            {
                await Task.Delay(UndoDelay, timeProvider, cancellation.Token);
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
            removalsInFlight.Add(item.Id);
            ClearPendingRemoval();
            ClearActionNoticeCore();
            try
            {
                await accountService.RemoveFavoriteAsync(item.Id, CancellationToken.None, generation);
            }
            catch (Exception ex)
            {
                if (generation != accountService.SessionGeneration)
                    return;
                RestoreFavorite(item, index);
                ShowActionNotice(string.Format(CultureInfo.CurrentCulture,
                    resources.GetString("OnlineWallpaperFavoriteFailed"), GetErrorMessage(ex)), "Error");
            }
            finally
            {
                if (generation == accountService.SessionGeneration)
                    removalsInFlight.Remove(item.Id);
            }
        }

        private async Task RemoveUnavailableFavoriteAsync(OnlineWallpaperItem item, int index, long generation)
        {
            removalsInFlight.Add(item.Id);
            try
            {
                await accountService.RemoveFavoriteAsync(item.Id, CancellationToken.None, generation);
                if (generation == accountService.SessionGeneration)
                    ShowActionNotice(resources.GetString("OnlineWallpaperFavoriteRemoved"), "Informational");
            }
            catch (Exception ex)
            {
                if (generation == accountService.SessionGeneration)
                {
                    RestoreFavorite(item, index);
                    ShowActionNotice(string.Format(CultureInfo.CurrentCulture,
                        resources.GetString("OnlineWallpaperFavoriteFailed"), GetErrorMessage(ex)), "Error");
                }
            }
            finally
            {
                if (generation == accountService.SessionGeneration)
                    removalsInFlight.Remove(item.Id);
            }
        }

        private void RestoreFavorite(OnlineWallpaperItem item, int index)
        {
            onlineWallpaperViewModel.SetFavoriteRemovalPending(item.Id, false);
            if (Favorites.Any(favorite => favorite.Id == item.Id))
                return;
            loadedIds.Add(item.Id);
            Favorites.Insert(Math.Min(index, Favorites.Count), item);
            UpdateFavoritesStatus();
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
            ClearActionNoticeCore();
            CancelPageRequest();
            Favorites.Clear();
            loadedIds.Clear();
            removalsInFlight.Clear();
            loadedServerPrefix = null;
            HasMore = false;
            HasLoadError = false;
            loaded = false;
            ShowAccountAction = !accountService.IsSignedIn;
            StatusText = accountService.IsSignedIn ? resources.GetString("FavoritesLoading") :
                resources.GetString("FavoritesSignInRequired");
            if (isPageActive && accountService.IsSignedIn)
            {
                loaded = true;
                _ = RefreshFromBackgroundAsync();
            }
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

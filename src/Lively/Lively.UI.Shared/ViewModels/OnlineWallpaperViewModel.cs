using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common;
using Lively.Common.Services;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.OnlineWallpaper;
using Lively.Grpc.Client;
using Lively.UI.Shared.Services;
using Newtonsoft.Json;
using NLog;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.UI.Shared.ViewModels
{
    public sealed partial class OnlineWallpaperViewModel : ObservableObject
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private const int PageSize = 20;
        private readonly WallpaperCatalogService catalogService;
        private readonly ClientAccountService accountService;
        private readonly ClientAccountViewModel accountViewModel;
        private readonly IMainNavigator navigator;
        private readonly IResourceService resources;
        private readonly IDownloadService downloader;
        private readonly IDialogService dialogService;
        private readonly LibraryViewModel libraryViewModel;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IDispatcherService dispatcher;
        private readonly HashSet<long> loadedIds = new();
        private readonly HashSet<(long Generation, long WallpaperId)> favoriteWrites = new();
        private readonly Dictionary<long, CancellationTokenSource> downloadRequests = new();
        private CancellationTokenSource listRequest;
        private string submittedTitle = string.Empty;
        private int? typeFilter;
        private int? sourceFilter;
        private int currentPage;
        private long listRequestId;
        private readonly HashSet<long> pendingFavoriteRemovals = new();
        private readonly HashSet<OnlineWallpaperItem> uncheckedFavorites = new();
        private CancellationTokenSource favoriteStatusRequest;
        private WallpaperData[] syncedDesktopWallpapers;
        private static readonly TimeSpan FavoriteStatusRefreshInterval = TimeSpan.FromMinutes(1);
        private const int BrowsingActivityIntervalMs = 5000;
        private long lastFavoriteCheck;
        private long lastBrowsingActivity;
        private long observedSessionGeneration;
        private string observedUsername;
        private bool isPageActive;
        private bool retryRefresh;
        private bool suppressCollectionNotifications;

        public OnlineWallpaperViewModel(WallpaperCatalogService catalogService, ClientAccountService accountService,
            ClientAccountViewModel accountViewModel, IMainNavigator navigator, IResourceService resources, IDownloadService downloader,
            IDialogService dialogService, LibraryViewModel libraryViewModel, IDesktopCoreClient desktopCore, IDispatcherService dispatcher)
        {
            this.catalogService = catalogService;
            this.accountService = accountService;
            this.accountViewModel = accountViewModel;
            this.navigator = navigator;
            this.resources = resources;
            this.downloader = downloader;
            this.dialogService = dialogService;
            this.libraryViewModel = libraryViewModel;
            this.desktopCore = desktopCore;
            this.dispatcher = dispatcher;
            StatusText = resources.GetString("OnlineWallpaperLoading");
            observedSessionGeneration = accountService.SessionGeneration;
            observedUsername = accountService.Username;
            accountService.StateChanged += AccountService_StateChanged;
            accountService.FavoriteChanged += AccountService_FavoriteChanged;
            accountViewModel.PendingFavoriteCompleted += AccountViewModel_PendingFavoriteCompleted;
            libraryViewModel.OnlineWallpaperChanged += LibraryViewModel_OnlineWallpaperChanged;
            desktopCore.WallpaperChanged += DesktopCore_WallpaperChanged;
            Wallpapers.CollectionChanged += (_, _) =>
            {
                if (!suppressCollectionNotifications)
                    NotifyCollectionDerivedProperties();
            };
        }

        public event Action<string, string, OnlineWallpaperItem> ActionNoticeRaised;

        private void NotifyCollectionDerivedProperties()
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

        public ObservableCollection<OnlineWallpaperItem> Wallpapers { get; } = new();

        [ObservableProperty]
        private string searchText;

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
        [NotifyPropertyChangedFor(nameof(EndOfListMessage))]
        [NotifyPropertyChangedFor(nameof(EmptyStateMessage))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyState))]
        [NotifyPropertyChangedFor(nameof(ShowEmptyClearFilters))]
        private string statusText;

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
        [NotifyPropertyChangedFor(nameof(HasActionNotice))]
        private string actionNoticeText;

        [ObservableProperty]
        private string actionNoticeSeverity = "Informational";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasActionNoticeAction))]
        private OnlineWallpaperItem actionNoticeSetWallpaperItem;

        [ObservableProperty]
        private long actionNoticeVersion;

        public bool CanLoadMore => HasMore && !IsLoading && !HasLoadError;
        public bool CanRetry => HasLoadError && !IsLoading;
        public bool ShowInitialLoading => IsLoading && Wallpapers.Count == 0;
        public bool ShowLoadMoreLoading => IsLoading && Wallpapers.Count > 0;
        public bool HasPageErrorBanner => HasLoadError && !string.IsNullOrWhiteSpace(StatusText);
        public string PageErrorMessage => HasLoadError ? StatusText : null;
        public string LoadingMessage => resources.GetString("OnlineWallpaperLoading");
        public bool HasActionNotice => !string.IsNullOrWhiteSpace(ActionNoticeText);
        public bool HasActionNoticeAction => ActionNoticeSetWallpaperItem != null && ActionNoticeSetWallpaperItem.CanSetWallpaper;
        public string ActionNoticeActionText => resources.GetString("OnlineWallpaperSetDownloaded/Content");
        public string EndOfListMessage => IsEndOfList ? resources.GetString("OnlineWallpaperNoMore") : null;
        public string EmptyStateMessage => IsLoading || HasLoadError ? null :
            IsNoMoreStatus && Wallpapers.Count == 0 ? resources.GetString(HasActiveFilters ? "OnlineWallpaperEmpty" : "OnlineWallpaperEmptyUnfiltered") :
            IsEmptyStatus ? StatusText : null;
        public bool ShowEmptyState => !string.IsNullOrWhiteSpace(EmptyStateMessage);
        public bool ShowEmptyClearFilters => ShowEmptyState && HasActiveFilters;
        public bool HasActiveFilters => !string.IsNullOrWhiteSpace(submittedTitle) || typeFilter.HasValue || sourceFilter.HasValue;
        private bool IsNoMoreStatus => StatusText == resources.GetString("OnlineWallpaperNoMore");
        private bool IsEndOfList => !IsLoading && !HasLoadError && !HasMore && Wallpapers.Count > 0 && IsNoMoreStatus;
        private bool IsEmptyStatus => StatusText == resources.GetString("OnlineWallpaperEmpty") ||
            StatusText == resources.GetString("OnlineWallpaperEmptyUnfiltered");

        private void ShowActionNotice(string message, string severity = "Informational", OnlineWallpaperItem setWallpaperItem = null)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            ActionNoticeRaised?.Invoke(message, severity, setWallpaperItem);
            if (!isPageActive)
                return;

            ActionNoticeSetWallpaperItem = setWallpaperItem;
            ActionNoticeSeverity = severity;
            ActionNoticeText = message;
            ActionNoticeVersion++;
        }

        public void ClearActionNotice()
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

        public void OnNavigatedTo()
        {
            isPageActive = true;
            SyncActiveWallpaperStatesIfChanged();
        }

        public async Task LoadInitialAsync()
        {
            if (!isPageActive)
                return;
            if (currentPage == 0 && Wallpapers.Count == 0 && !IsLoading)
            {
                _ = accountService.ConfirmActiveUseAsync(CancellationToken.None);
                await LoadPageAsync(true);
            }
            else if (!IsLoading && Wallpapers.Count > 0)
            {
                await CheckUnknownFavoriteStatusesAsync();
            }
        }

        public async Task RefreshAsync()
        {
            _ = accountService.ConfirmActiveUseAsync(CancellationToken.None);
            await LoadPageAsync(true);
        }

        public async Task SubmitSearchAsync(string title)
        {
            _ = accountService.ConfirmActiveUseAsync(CancellationToken.None);
            var value = (title ?? string.Empty).Trim();
            if (string.Equals(value, submittedTitle, StringComparison.Ordinal))
                return;
            submittedTitle = value;
            SearchText = value;
            NotifyFilterStateChanged();
            await ResetQueryAsync();
        }

        public async Task SetTypeFilterAsync(int? type)
        {
            _ = accountService.ConfirmActiveUseAsync(CancellationToken.None);
            if (typeFilter == type)
                return;
            typeFilter = type;
            NotifyFilterStateChanged();
            await ResetQueryAsync();
        }

        public async Task SetSourceFilterAsync(int? source)
        {
            _ = accountService.ConfirmActiveUseAsync(CancellationToken.None);
            if (sourceFilter == source)
                return;
            sourceFilter = source;
            NotifyFilterStateChanged();
            await ResetQueryAsync();
        }

        public async Task ClearFiltersAsync()
        {
            _ = accountService.ConfirmActiveUseAsync(CancellationToken.None);
            submittedTitle = string.Empty;
            typeFilter = null;
            sourceFilter = null;
            SearchText = string.Empty;
            NotifyFilterStateChanged();
            await ResetQueryAsync();
        }

        private void NotifyFilterStateChanged()
        {
            OnPropertyChanged(nameof(HasActiveFilters));
            OnPropertyChanged(nameof(ShowEmptyState));
            OnPropertyChanged(nameof(ShowEmptyClearFilters));
        }

        public async Task LoadMoreAsync()
        {
            if (!isPageActive || !CanLoadMore)
                return;
            await LoadPageAsync(false);
        }

        public Task ConfirmBrowsingActivityAsync()
        {
            var now = Environment.TickCount64;
            var generation = accountService.SessionGeneration;
            if (!isPageActive || !accountService.IsSignedIn ||
                (lastBrowsingActivity != 0 && now - lastBrowsingActivity < BrowsingActivityIntervalMs))
                return Task.CompletedTask;

            lastBrowsingActivity = now;
            return accountService.ConfirmActiveUseAsync(CancellationToken.None, generation);
        }

        public async Task RetryLoadingAsync()
        {
            if (!CanRetry)
                return;
            _ = accountService.ConfirmActiveUseAsync(CancellationToken.None);
            await LoadPageAsync(retryRefresh);
        }

        public Task ShowOnDiskAsync(OnlineWallpaperItem item)
        {
            return item?.DownloadedWallpaper == null
                ? Task.CompletedTask
                : libraryViewModel.WallpaperShowOnDisk(item.DownloadedWallpaper);
        }

        public async Task SetDownloadedWallpaperAsync(OnlineWallpaperItem item)
        {
            if (item?.DownloadedWallpaper == null || item.IsUnavailable)
                return;

            try
            {
                var result = await libraryViewModel.SetOnlineWallpaperAsync(item.DownloadedWallpaper);
                SyncActiveWallpaperStatesIfChanged();
                item.IsActiveWallpaper = desktopCore.Wallpapers.Any(x => x.MatchesWallpaper(item.DownloadedWallpaper));
                item.DownloadStatusText = null;
                switch (result)
                {
                    case OnlineWallpaperSetResult.Succeeded:
                        ShowActionNotice(resources.GetString("OnlineWallpaperSetSucceeded"), "Success");
                        break;
                    case OnlineWallpaperSetResult.Cancelled:
                        ShowActionNotice(resources.GetString("OnlineWallpaperSetCancelled"), "Informational");
                        break;
                    case OnlineWallpaperSetResult.Failed:
                        ShowActionNotice(resources.GetString("OnlineWallpaperSetFailed"), "Error");
                        break;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                item.DownloadStatusText = null;
                ShowActionNotice(string.Format(CultureInfo.CurrentCulture,
                    resources.GetString("OnlineWallpaperSetFailedDetails"), GetErrorMessage(ex)), "Error");
            }
        }

        public async Task ToggleFavoriteAsync(OnlineWallpaperItem item)
        {
            if (item == null || !item.CanChangeFavorite)
                return;
            if (!accountService.IsSignedIn)
            {
                accountViewModel.SetPendingFavorite(item.Id);
                navigator.OpenAccount();
                return;
            }

            var generation = accountService.SessionGeneration;
            var write = (generation, item.Id);
            if (!favoriteWrites.Add(write))
                return;
            var shouldAdd = !item.IsFavorite;
            try
            {
                if (shouldAdd)
                    await accountService.AddFavoriteAsync(item.Id, item.CatalogRecord, CancellationToken.None, generation);
                else
                    await accountService.RemoveFavoriteAsync(item.Id, CancellationToken.None, generation);
                if (generation != accountService.SessionGeneration)
                    return;

                item.IsFavorite = shouldAdd;
                ShowActionNotice(resources.GetString(shouldAdd ? "OnlineWallpaperFavoriteAdded" : "OnlineWallpaperFavoriteRemoved"),
                    shouldAdd ? "Success" : "Informational");
            }
            catch (Exception ex)
            {
                if (generation == accountService.SessionGeneration)
                    ShowActionNotice(string.Format(CultureInfo.CurrentCulture,
                        resources.GetString("OnlineWallpaperFavoriteFailed"), GetErrorMessage(ex)), "Error");
            }
            finally
            {
                favoriteWrites.Remove(write);
            }
        }

        public Task RefreshFavoriteStatusesAsync()
        {
            if (!isPageActive || !accountService.IsSignedIn || Wallpapers.Count == 0 || favoriteStatusRequest != null ||
                (lastFavoriteCheck != 0 && Environment.TickCount64 - lastFavoriteCheck < FavoriteStatusRefreshInterval.TotalMilliseconds))
                return Task.CompletedTask;

            lastFavoriteCheck = Environment.TickCount64;
            uncheckedFavorites.UnionWith(Wallpapers);
            return CheckUnknownFavoriteStatusesAsync();
        }

        private async Task CheckUnknownFavoriteStatusesAsync()
        {
            if (uncheckedFavorites.Count == 0 || favoriteStatusRequest != null || !isPageActive || !accountService.IsSignedIn)
                return;

            using var request = new CancellationTokenSource();
            favoriteStatusRequest = request;
            var generation = accountService.SessionGeneration;
            try
            {
                while (uncheckedFavorites.Count > 0 && isPageActive && generation == accountService.SessionGeneration)
                {
                    var unknown = uncheckedFavorites.ToArray();
                    if (lastFavoriteCheck == 0)
                        lastFavoriteCheck = Environment.TickCount64;
                    foreach (var pendingBatch in unknown.Chunk(100))
                    {
                        if (request.IsCancellationRequested || !isPageActive || generation != accountService.SessionGeneration)
                            return;
                        var batch = pendingBatch.Where(uncheckedFavorites.Contains).ToArray();
                        if (batch.Length == 0)
                            continue;
                        var revisions = batch.Select(item => item.FavoriteStatusRevision).ToArray();
                        var ids = await accountService.GetFavoriteStatusesAsync(batch.Select(item => item.Id), request.Token);
                        if (request.IsCancellationRequested || generation != accountService.SessionGeneration)
                            return;
                        for (var index = 0; index < batch.Length; index++)
                        {
                            var item = batch[index];
                            if (revisions[index] != item.FavoriteStatusRevision || !uncheckedFavorites.Remove(item))
                                continue;
                            item.IsFavorite = !pendingFavoriteRemovals.Contains(item.Id) && ids.Contains(item.Id);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                if (isPageActive && generation == accountService.SessionGeneration)
                    ShowActionNotice(string.Format(CultureInfo.CurrentCulture,
                        resources.GetString("OnlineWallpaperFavoriteFailed"), GetErrorMessage(ex)), "Error");
            }
            finally
            {
                favoriteStatusRequest = null;
                if (request.IsCancellationRequested || generation != accountService.SessionGeneration)
                    _ = CheckUnknownFavoriteStatusesAsync();
            }
        }

        [RelayCommand(CanExecute = nameof(CanDownloadItem))]
        private async Task DownloadAsync(OnlineWallpaperItem item)
        {
            await DownloadWallpaperAsync(item);
        }

        public async Task RedownloadAsync(OnlineWallpaperItem item)
        {
            if (item?.CanRedownload != true || downloadRequests.ContainsKey(item.Id))
                return;
            if (await dialogService.ShowConfirmationDialogAsync(resources.GetString("OnlineWallpaperRedownloadConfirmation")))
                await DownloadWallpaperAsync(item, replace: true);
        }

        [RelayCommand(CanExecute = nameof(CanCancelDownloadItem))]
        private void CancelDownloadItem(OnlineWallpaperItem item)
        {
            if (item == null || !downloadRequests.TryGetValue(item.Id, out var cts))
                return;
            cts.Cancel();
            item.ResetDownloadProgress();
            item.DownloadStatusText = resources.GetString("OnlineWallpaperCancelling");
        }

        private bool CanDownloadItem(OnlineWallpaperItem item)
        {
            return item?.CanDownload == true;
        }

        private bool CanCancelDownloadItem(OnlineWallpaperItem item) => item?.IsDownloading == true;

        private async Task DownloadWallpaperAsync(OnlineWallpaperItem item, bool replace = false)
        {
            if (item == null || item.IsDownloading || downloadRequests.ContainsKey(item.Id))
                return;

            var cts = new CancellationTokenSource();
            downloadRequests[item.Id] = cts;
            var token = cts.Token;
            string downloadedFile = null;
            item.IsDownloading = true;
            item.IsDownloadSuccess = false;
            item.ResetDownloadProgress();
            item.DownloadStatusText = resources.GetString("OnlineWallpaperPreparingDownload");
            try
            {
                await accountService.ConfirmActiveUseAsync(token);
                var record = await catalogService.GetAvailableWallpaperAsync(item.Id, token);
                token.ThrowIfCancellationRequested();
                if (record == null)
                {
                    item.MarkUnavailable();
                    item.DownloadStatusText = null;
                    ShowActionNotice(resources.GetString("OnlineWallpaperUnavailable"), "Warning");
                    return;
                }
                if (record.Id != item.Id)
                    throw new FormatException("The wallpaper detail ID does not match the requested ID.");

                item.ApplyDetails(record);
                item.SetDownloadedWallpaper(await libraryViewModel.FindOnlineWallpaperAsync(item.Id, token));
                if (item.IsDownloaded && !replace)
                {
                    item.DownloadStatusText = null;
                    ShowActionNotice(resources.GetString("OnlineWallpaperAlreadyDownloaded"), "Informational");
                    return;
                }
                var candidates = item.MediaCandidates.Take(2).ToList();
                if (candidates.Count == 0 || item.Type is not (1 or 2))
                    throw new FormatException("The public wallpaper has no supported HTTP(S) media URL.");

                Exception lastError = null;
                LibraryModel imported = null;
                for (var i = 0; i < candidates.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    downloadedFile = Path.Combine(Constants.CommonPaths.TempDir, Path.GetRandomFileName());
                    string importedMediaFile = null;
                    var isImporting = false;
                    long lastProgressTick = 0;
                    try
                    {
                        item.ResetDownloadProgress();
                        item.DownloadStatusText = resources.GetString("OnlineWallpaperDownloadingSimple");
                        string responseContentType = null;
                        await downloader.DownloadFile(candidates[i], downloadedFile, new Progress<(double downloaded, double total)>(progress =>
                        {
                            if (token.IsCancellationRequested || isImporting || !item.IsDownloading)
                                return;

                            var now = Environment.TickCount64;
                            if (progress.total > 0 && progress.downloaded < progress.total && now - lastProgressTick < 80)
                                return;
                            lastProgressTick = now;

                            if (progress.total > 0)
                            {
                                var pct = Math.Clamp(progress.downloaded * 100 / progress.total, 0, 100);
                                item.SetDownloadProgress(pct, null);
                                item.DownloadStatusText = string.Format(CultureInfo.CurrentCulture,
                                    resources.GetString("OnlineWallpaperDownloadingProgressKnown"),
                                    pct,
                                    progress.downloaded,
                                    progress.total);
                            }
                            else if (progress.downloaded > 0)
                            {
                                item.SetDownloadProgress(0, null);
                                item.DownloadStatusText = string.Format(CultureInfo.CurrentCulture,
                                    resources.GetString("OnlineWallpaperDownloadingProgressUnknown"),
                                    progress.downloaded);
                            }
                        }), token, value => responseContentType = value);
                        token.ThrowIfCancellationRequested();

                        var extension = GetMediaExtension(candidates[i], responseContentType, item.Type.Value);
                        importedMediaFile = downloadedFile + extension;
                        File.Move(downloadedFile, importedMediaFile);
                        downloadedFile = importedMediaFile;

                        isImporting = true;
                        item.ResetDownloadProgress();
                        item.DownloadStatusText = resources.GetString("OnlineWallpaperImportingSimple");
                        imported = await libraryViewModel.ImportOnlineWallpaperAsync(downloadedFile, record, item.Title, token);
                        break;
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (OnlineWallpaperInUseException)
                    {
                        TryDelete(downloadedFile);
                        TryDelete(importedMediaFile);
                        downloadedFile = null;
                        throw;
                    }
                    catch (Exception ex)
                    {
                        lastError = ex;
                        TryDelete(downloadedFile);
                        TryDelete(importedMediaFile);
                        downloadedFile = null;
                    }
                }

                if (imported == null)
                    throw lastError ?? new InvalidDataException("The downloaded media could not be imported.");

                item.SetDownloadedWallpaper(imported);
                item.IsActiveWallpaper = desktopCore.Wallpapers.Any(x => x.MatchesWallpaper(imported));
                SyncActiveWallpaperStates(Wallpapers, desktopCore);
                item.IsDownloadSuccess = true;
                item.DownloadingProgressText = null;
                item.DownloadStatusText = null;
                ShowActionNotice(resources.GetString("OnlineWallpaperDownloaded"), "Success", item);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                item.DownloadStatusText = null;
                ShowActionNotice(resources.GetString("OnlineWallpaperDownloadCancelled"), "Informational");
            }
            catch (OnlineWallpaperInUseException)
            {
                item.DownloadStatusText = null;
                ShowActionNotice(resources.GetString("OnlineWallpaperReplaceInUse"), "Warning");
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                item.DownloadStatusText = null;
                ShowActionNotice(resources.GetString("OnlineWallpaperDownloadFailed"), "Error");
            }
            finally
            {
                TryDelete(downloadedFile);
                item.IsDownloading = false;
                item.ResetDownloadProgress();
                if (downloadRequests.TryGetValue(item.Id, out var current) && ReferenceEquals(current, cts))
                    downloadRequests.Remove(item.Id);
                cts.Dispose();
            }
        }

        private static string GetMediaExtension(Uri uri, string responseContentType, int catalogType)
        {
            var mediaType = responseContentType?.Trim().ToLowerInvariant();
            var isImage = mediaType?.StartsWith("image/", StringComparison.Ordinal) == true;
            var isVideo = mediaType?.StartsWith("video/", StringComparison.Ordinal) == true;
            if (catalogType == 1 && isVideo || catalogType == 2 && isImage)
                throw new InvalidDataException("The media response type does not match the wallpaper record.");

            if (isImage || isVideo)
            {
                var contentTypeExtension = mediaType switch
                {
                    "image/jpeg" or "image/jpg" => ".jpg",
                    "image/png" => ".png",
                    "image/gif" => ".gif",
                    "image/bmp" => ".bmp",
                    "image/tiff" => ".tif",
                    "image/webp" => ".webp",
                    "video/mp4" => ".mp4",
                    "video/webm" => ".webm",
                    "video/ogg" => ".ogv",
                    "video/quicktime" => ".mov",
                    "video/x-msvideo" => ".avi",
                    "video/x-matroska" => ".mkv",
                    "video/x-ms-wmv" => ".wmv",
                    _ => null
                };
                if (IsSupportedMediaExtension(contentTypeExtension, catalogType))
                    return contentTypeExtension;
                throw new InvalidDataException("The media response format is not supported by the library.");
            }

            var extension = Path.GetExtension(uri.AbsolutePath);
            if (IsSupportedMediaExtension(extension, catalogType))
                return extension;
            throw new InvalidDataException("The media URL has no supported file format.");
        }

        private static bool IsSupportedMediaExtension(string extension, int catalogType)
        {
            if (string.IsNullOrWhiteSpace(extension))
                return false;
            var type = FileTypes.GetFileType("wallpaper" + extension);
            return catalogType == 1 ? type == WallpaperType.picture || type == WallpaperType.gif :
                catalogType == 2 && type == WallpaperType.video;
        }

        private static void TryDelete(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            try
            {
                File.Delete(path);
            }
            catch { /* The wallpaper is already imported or the temporary file will be cleaned on restart. */ }
        }

        private async Task ResetQueryAsync()
        {
            listRequest?.Cancel();
            listRequestId++;
            IsLoading = false;
            currentPage = 0;
            HasMore = true;
            HasLoadError = false;
            uncheckedFavorites.Clear();
            Wallpapers.Clear();
            loadedIds.Clear();
            StatusText = resources.GetString("OnlineWallpaperLoading");
            await LoadPageAsync(true);
        }

        private async Task LoadPageAsync(bool refresh)
        {
            if (!isPageActive)
                return;
            if (IsLoading && !refresh)
                return;
            if (!refresh && !HasMore)
                return;
            if (IsLoading)
            {
                listRequest?.Cancel();
                listRequestId++;
                IsLoading = false;
            }

            listRequest?.Dispose();
            listRequest = new CancellationTokenSource();
            var token = listRequest.Token;
            var requestId = ++listRequestId;
            var favoriteGeneration = accountService.SessionGeneration;
            var page = refresh ? 1 : currentPage + 1;
            IsLoading = true;
            HasLoadError = false;
            retryRefresh = refresh;
            if (Wallpapers.Count == 0)
                StatusText = resources.GetString("OnlineWallpaperLoading");

            try
            {
                var result = await catalogService.GetPageAsync(page, submittedTitle, typeFilter, token, sourceFilter);
                if (token.IsCancellationRequested || requestId != listRequestId)
                    return;

                var rawCount = result.Records.Count;
                var received = new List<OnlineWallpaperItem>(rawCount);
                var previousFavorites = new HashSet<long>(Wallpapers.Where(item => item.IsFavorite).Select(item => item.Id));
                var receivedIds = refresh ? new HashSet<long>() : new HashSet<long>(loadedIds);
                var isSignedIn = accountService.IsSignedIn;
                foreach (var record in result.Records)
                {
                    if (record == null || !record.Id.HasValue || record.Id.Value <= 0)
                    {
                        Logger.Warn("Skipping a public wallpaper record without a valid ID.");
                        continue;
                    }
                    if (receivedIds.Add(record.Id.Value))
                    {
                        var item = new OnlineWallpaperItem(record.Id.Value, record, resources)
                        {
                            IsFavorite = isSignedIn && previousFavorites.Contains(record.Id.Value)
                        };
                        received.Add(item);
                    }
                }

                if (token.IsCancellationRequested || requestId != listRequestId)
                    return;
                if (favoriteGeneration != accountService.SessionGeneration)
                {
                    await LoadPageAsync(true);
                    return;
                }

                suppressCollectionNotifications = true;
                try
                {
                    if (refresh)
                    {
                        uncheckedFavorites.Clear();
                        Wallpapers.Clear();
                        loadedIds.Clear();
                    }
                    foreach (var record in received)
                    {
                        loadedIds.Add(record.Id);
                        if (isSignedIn)
                            uncheckedFavorites.Add(record);
                        Wallpapers.Add(record);
                    }
                }
                finally
                {
                    suppressCollectionNotifications = false;
                    NotifyCollectionDerivedProperties();
                }

                currentPage = page;
                HasMore = rawCount > 0 && (long)page * PageSize < result.Total.Value;
                HasLoadError = false;
                StatusText = Wallpapers.Count == 0
                    ? resources.GetString(HasActiveFilters ? "OnlineWallpaperEmpty" : "OnlineWallpaperEmptyUnfiltered") :
                    HasMore ? string.Empty : resources.GetString("OnlineWallpaperNoMore");

                if (received.Count > 0)
                {
                    _ = PopulateDownloadedWallpapersAsync(received, requestId, token);
                    if (isSignedIn)
                        _ = CheckUnknownFavoriteStatusesAsync();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                if (requestId != listRequestId)
                    return;
                var error = GetErrorMessage(ex);
                retryRefresh = refresh;
                HasLoadError = true;
                StatusText = refresh && Wallpapers.Count > 0 ?
                    string.Format(CultureInfo.CurrentCulture, resources.GetString("OnlineWallpaperRefreshFailed"), error) : error;
            }
            finally
            {
                if (requestId == listRequestId)
                    IsLoading = false;
            }
        }

        private async Task PopulateDownloadedWallpapersAsync(
            IReadOnlyList<OnlineWallpaperItem> items,
            long requestId,
            CancellationToken token)
        {
            try
            {
                var ids = items.Select(item => item.Id).ToArray();
                var downloaded = await libraryViewModel.FindOnlineWallpapersAsync(ids, token);
                if (token.IsCancellationRequested || requestId != listRequestId)
                    return;

                foreach (var item in items)
                {
                    if (downloaded.TryGetValue(item.Id, out var model) && !item.IsDownloading && libraryViewModel.LibraryItems.Contains(model))
                        item.SetDownloadedWallpaper(model);
                }
                SyncActiveWallpaperStates(items, desktopCore);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                Logger.Warn($"Could not resolve downloaded wallpaper statuses: {ex.Message}");
            }
        }

        public void OnNavigatedFrom()
        {
            isPageActive = false;
            favoriteStatusRequest?.Cancel();
            ClearActionNotice();
            foreach (var cts in downloadRequests.Values)
                cts.Cancel();
            listRequest?.Cancel();
            listRequestId++;
            IsLoading = false;
        }

        private void AccountService_StateChanged(object sender, EventArgs e)
        {
            var generation = accountService.SessionGeneration;
            var username = accountService.Username;
            if (generation == observedSessionGeneration && string.Equals(username, observedUsername, StringComparison.Ordinal))
                return;

            observedSessionGeneration = generation;
            observedUsername = username;
            favoriteStatusRequest?.Cancel();
            lastFavoriteCheck = 0;
            lastBrowsingActivity = 0;
            pendingFavoriteRemovals.Clear();
            uncheckedFavorites.Clear();
            if (accountService.IsSignedIn)
                uncheckedFavorites.UnionWith(Wallpapers);
            foreach (var item in Wallpapers)
                item.IsFavorite = false;
            ClearActionNotice();
            if (isPageActive && accountService.IsSignedIn)
                _ = CheckUnknownFavoriteStatusesAsync();
        }

        private void DesktopCore_WallpaperChanged(object sender, EventArgs e)
        {
            dispatcher.TryEnqueue(SyncActiveWallpaperStatesIfChanged);
        }

        private void SyncActiveWallpaperStatesIfChanged()
        {
            var wallpapers = desktopCore.Wallpapers;
            if (syncedDesktopWallpapers != null && wallpapers.SequenceEqual(syncedDesktopWallpapers))
                return;

            var snapshot = wallpapers.ToArray();
            SyncActiveWallpaperStates(Wallpapers, snapshot);
            syncedDesktopWallpapers = snapshot;
        }

        internal static void SyncActiveWallpaperStates(IEnumerable<OnlineWallpaperItem> items, IDesktopCoreClient desktopCore)
        {
            SyncActiveWallpaperStates(items, desktopCore.Wallpapers);
        }

        private static void SyncActiveWallpaperStates(IEnumerable<OnlineWallpaperItem> items, IReadOnlyList<WallpaperData> wallpapers)
        {
            foreach (var item in items)
                item.IsActiveWallpaper = wallpapers.Any(wallpaper => wallpaper.MatchesWallpaper(item.DownloadedWallpaper));
        }

        private void LibraryViewModel_OnlineWallpaperChanged(object sender, (long RemoteId, LibraryModel Model) change)
        {
            dispatcher.TryEnqueue(() => UpdateDownloadedWallpaper(Wallpapers, change, desktopCore));
        }

        internal static void UpdateDownloadedWallpaper(IEnumerable<OnlineWallpaperItem> items,
            (long RemoteId, LibraryModel Model) change, IDesktopCoreClient desktopCore)
        {
            var wallpapers = desktopCore.Wallpapers;
            foreach (var item in items)
            {
                if (item.Id != change.RemoteId || (change.Model != null && item.IsUnavailable))
                    continue;

                item.SetDownloadedWallpaper(change.Model);
                item.IsActiveWallpaper = wallpapers.Any(wallpaper => wallpaper.MatchesWallpaper(change.Model));
            }
        }

        private void AccountViewModel_PendingFavoriteCompleted(long wallpaperId, bool isFavorite)
        {
            var item = Wallpapers.FirstOrDefault(wallpaper => wallpaper.Id == wallpaperId);
            if (item == null)
                return;
            SetLocalFavoriteState(wallpaperId, isFavorite);
            ShowActionNotice(
                isFavorite
                    ? resources.GetString("OnlineWallpaperFavoriteAdded")
                    : resources.GetString("OnlineWallpaperFavoriteUnavailable"),
                isFavorite ? "Success" : "Warning");
        }

        private void AccountService_FavoriteChanged(long generation, long wallpaperId, WallpaperCatalogRecord wallpaper)
        {
            if (generation != observedSessionGeneration)
                return;
            pendingFavoriteRemovals.Remove(wallpaperId);
            SetLocalFavoriteState(wallpaperId, wallpaper != null);
        }

        internal void SetFavoriteRemovalPending(long wallpaperId, bool pending)
        {
            if (pending)
                pendingFavoriteRemovals.Add(wallpaperId);
            else
                pendingFavoriteRemovals.Remove(wallpaperId);
            SetLocalFavoriteState(wallpaperId, !pending);
        }

        private void SetLocalFavoriteState(long wallpaperId, bool isFavorite)
        {
            foreach (var item in Wallpapers.Where(item => item.Id == wallpaperId))
            {
                item.FavoriteStatusRevision++;
                uncheckedFavorites.Remove(item);
                item.IsFavorite = isFavorite && !pendingFavoriteRemovals.Contains(wallpaperId);
            }
        }

        private string GetErrorMessage(Exception exception)
        {
            if (exception is OperationCanceledException)
                return resources.GetString("OnlineWallpaperTimeoutError");
            if (exception is FormatException || exception is JsonException)
                return resources.GetString("OnlineWallpaperFormatError");
            if (exception is InvalidOperationException)
                return string.Format(CultureInfo.CurrentCulture, resources.GetString("OnlineWallpaperBusinessError"), exception.Message);
            return string.Format(CultureInfo.CurrentCulture, resources.GetString("OnlineWallpaperHttpError"), exception.Message);
        }
    }
}

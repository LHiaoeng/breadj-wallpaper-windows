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
        private readonly IUserSettingsClient userSettings;
        private readonly IDisplayManagerClient displayManager;
        private readonly HashSet<long> loadedIds = new();
        private readonly Dictionary<long, CancellationTokenSource> downloadRequests = new();
        private CancellationTokenSource listRequest;
        private string submittedTitle = string.Empty;
        private int? typeFilter;
        private int? sourceFilter;
        private int currentPage;
        private long listRequestId;
        private long favoriteStatusRequestId;
        private long favoriteMutationGeneration;
        private readonly Dictionary<long, KeyValuePair<long, bool>> favoriteMutations = new();
        private long observedSessionGeneration;
        private string observedUsername;
        private bool isPageActive;
        private bool retryRefresh;

        public OnlineWallpaperViewModel(WallpaperCatalogService catalogService, ClientAccountService accountService,
            ClientAccountViewModel accountViewModel, IMainNavigator navigator, IResourceService resources, IDownloadService downloader,
            IDialogService dialogService, LibraryViewModel libraryViewModel, IDesktopCoreClient desktopCore,
            IUserSettingsClient userSettings, IDisplayManagerClient displayManager)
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
            this.userSettings = userSettings;
            this.displayManager = displayManager;
            StatusText = resources.GetString("OnlineWallpaperLoading");
            observedSessionGeneration = accountService.SessionGeneration;
            observedUsername = accountService.Username;
            accountService.StateChanged += AccountService_StateChanged;
            accountViewModel.PendingFavoriteCompleted += AccountViewModel_PendingFavoriteCompleted;
            libraryViewModel.OnlineWallpaperDeleted += LibraryViewModel_OnlineWallpaperDeleted;
            Wallpapers.CollectionChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(HasPageStatus));
                OnPropertyChanged(nameof(PageStatusMessage));
                OnPropertyChanged(nameof(EndOfListMessage));
                OnPropertyChanged(nameof(EmptyStateMessage));
            };
        }

        public ObservableCollection<OnlineWallpaperItem> Wallpapers { get; } = new();

        [ObservableProperty]
        private string searchText;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPageStatus))]
        [NotifyPropertyChangedFor(nameof(CanLoadMore))]
        [NotifyPropertyChangedFor(nameof(CanRetry))]
        [NotifyPropertyChangedFor(nameof(PageStatusMessage))]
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
        [NotifyPropertyChangedFor(nameof(PageStatusMessage))]
        [NotifyPropertyChangedFor(nameof(EndOfListMessage))]
        [NotifyPropertyChangedFor(nameof(EmptyStateMessage))]
        private string statusText;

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
        private string favoriteStatusText;

        public bool CanLoadMore => HasMore && !IsLoading && !HasLoadError;
        public bool CanRetry => HasLoadError && !IsLoading;
        public bool HasPageStatus => IsLoading || HasLoadError ||
            (!IsNoMoreStatus && !IsEmptyStatus && !string.IsNullOrWhiteSpace(StatusText)) ||
            !string.IsNullOrWhiteSpace(FavoriteStatusText);
        public string PageStatusMessage => IsLoading ? resources.GetString("OnlineWallpaperLoading") :
            !string.IsNullOrWhiteSpace(FavoriteStatusText) ? FavoriteStatusText :
            IsNoMoreStatus
                ? (Wallpapers.Count == 0 ? resources.GetString(HasActiveFilters ? "OnlineWallpaperEmpty" : "OnlineWallpaperEmptyUnfiltered") : string.Empty)
                : StatusText;
        public string EndOfListMessage => IsEndOfList ? resources.GetString("OnlineWallpaperNoMore") : null;
        public string EmptyStateMessage => IsLoading || HasLoadError ? null :
            IsNoMoreStatus && Wallpapers.Count == 0 ? resources.GetString(HasActiveFilters ? "OnlineWallpaperEmpty" : "OnlineWallpaperEmptyUnfiltered") :
            IsEmptyStatus ? StatusText : null;
        public bool HasActiveFilters => !string.IsNullOrWhiteSpace(submittedTitle) || typeFilter.HasValue || sourceFilter.HasValue;
        private bool IsNoMoreStatus => StatusText == resources.GetString("OnlineWallpaperNoMore");
        private bool IsEndOfList => !IsLoading && !HasLoadError && !HasMore && Wallpapers.Count > 0 && IsNoMoreStatus;
        private bool IsEmptyStatus => StatusText == resources.GetString("OnlineWallpaperEmpty") ||
            StatusText == resources.GetString("OnlineWallpaperEmptyUnfiltered");

        public void OnNavigatedTo()
        {
            isPageActive = true;
            if (Wallpapers.Count > 0)
                _ = RefreshFavoriteStatusesAsync();
        }

        public async Task LoadInitialAsync()
        {
            if (!isPageActive)
                return;
            if (currentPage == 0 && Wallpapers.Count == 0 && !IsLoading)
            {
                await accountService.ConfirmActiveUseAsync(CancellationToken.None);
                await LoadPageAsync(true);
            }
            else if (!IsLoading && Wallpapers.Count > 0)
            {
                await RefreshFavoriteStatusesAsync();
            }
        }

        public async Task RefreshAsync()
        {
            await accountService.ConfirmActiveUseAsync(CancellationToken.None);
            await LoadPageAsync(true);
        }

        public async Task SubmitSearchAsync(string title)
        {
            await accountService.ConfirmActiveUseAsync(CancellationToken.None);
            var value = (title ?? string.Empty).Trim();
            if (string.Equals(value, submittedTitle, StringComparison.Ordinal))
                return;
            submittedTitle = value;
            SearchText = value;
            OnPropertyChanged(nameof(HasActiveFilters));
            await ResetQueryAsync();
        }

        public async Task SetTypeFilterAsync(int? type)
        {
            await accountService.ConfirmActiveUseAsync(CancellationToken.None);
            if (typeFilter == type)
                return;
            typeFilter = type;
            OnPropertyChanged(nameof(HasActiveFilters));
            await ResetQueryAsync();
        }

        public async Task SetSourceFilterAsync(int? source)
        {
            await accountService.ConfirmActiveUseAsync(CancellationToken.None);
            if (sourceFilter == source)
                return;
            sourceFilter = source;
            OnPropertyChanged(nameof(HasActiveFilters));
            await ResetQueryAsync();
        }

        public async Task ClearFiltersAsync()
        {
            await accountService.ConfirmActiveUseAsync(CancellationToken.None);
            submittedTitle = string.Empty;
            typeFilter = null;
            sourceFilter = null;
            SearchText = string.Empty;
            OnPropertyChanged(nameof(HasActiveFilters));
            await ResetQueryAsync();
        }

        public async Task LoadMoreAsync()
        {
            if (!isPageActive || !CanLoadMore)
                return;
            await accountService.ConfirmActiveUseAsync(CancellationToken.None);
            await LoadPageAsync(false);
        }

        public async Task RetryLoadingAsync()
        {
            if (!CanRetry)
                return;
            await accountService.ConfirmActiveUseAsync(CancellationToken.None);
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

            DisplayMonitor monitor;
            if (userSettings.Settings.RememberSelectedScreen)
                monitor = userSettings.Settings.SelectedDisplay;
            else
                monitor = displayManager.DisplayMonitors.Count == 1 || userSettings.Settings.WallpaperArrangement != WallpaperArrangement.per
                    ? displayManager.DisplayMonitors.FirstOrDefault(x => x.IsPrimary)
                    : await dialogService.ShowDisplayChooseDialogAsync();
            if (monitor == null)
            {
                item.DownloadStatusText = resources.GetString("OnlineWallpaperSetCancelled");
                return;
            }

            try
            {
                await desktopCore.SetWallpaper(item.DownloadedWallpaper, monitor);
                item.DownloadStatusText = resources.GetString("OnlineWallpaperSetSucceeded");
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                item.DownloadStatusText = string.Format(CultureInfo.CurrentCulture,
                    resources.GetString("OnlineWallpaperSetFailedDetails"), GetErrorMessage(ex));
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
            favoriteStatusRequestId++;
            favoriteMutationGeneration++;
            var shouldAdd = !item.IsFavorite;
            try
            {
                if (shouldAdd)
                    await accountService.AddFavoriteAsync(item.Id, CancellationToken.None, generation);
                else
                    await accountService.RemoveFavoriteAsync(item.Id, CancellationToken.None, generation);
                if (generation != accountService.SessionGeneration)
                    return;

                favoriteStatusRequestId++;
                favoriteMutations[item.Id] = new KeyValuePair<long, bool>(++favoriteMutationGeneration, shouldAdd);
                SetFavoriteState(item, shouldAdd);
                FavoriteStatusText = resources.GetString(item.IsFavorite ? "OnlineWallpaperFavoriteAdded" : "OnlineWallpaperFavoriteRemoved");
            }
            catch (Exception ex)
            {
                if (generation == accountService.SessionGeneration)
                    FavoriteStatusText = string.Format(CultureInfo.CurrentCulture,
                        resources.GetString("OnlineWallpaperFavoriteFailed"), GetErrorMessage(ex));
            }
        }

        public async Task RefreshFavoriteStatusesAsync()
        {
            if (Wallpapers.Count == 0 || !accountService.IsSignedIn)
                return;

            var generation = accountService.SessionGeneration;
            var requestId = ++favoriteStatusRequestId;
            try
            {
                var items = Wallpapers.ToArray();
                foreach (var group in items.Select((item, index) => new { item, index }).GroupBy(x => x.index / 100))
                {
                    var batch = group.Select(x => x.item).ToArray();
                    var favoriteIds = await accountService.GetFavoriteStatusesAsync(batch.Select(item => item.Id), CancellationToken.None);
                    if (requestId != favoriteStatusRequestId || generation != accountService.SessionGeneration)
                        return;
                    foreach (var item in batch)
                        item.IsFavorite = favoriteIds.Contains(item.Id);
                }
                FavoriteStatusText = string.Empty;
            }
            catch (Exception ex)
            {
                if (requestId == favoriteStatusRequestId && generation == accountService.SessionGeneration)
                    FavoriteStatusText = string.Format(CultureInfo.CurrentCulture,
                        resources.GetString("OnlineWallpaperFavoriteFailed"), GetErrorMessage(ex));
            }
        }

        [RelayCommand(CanExecute = nameof(CanDownloadItem))]
        private async Task DownloadAsync(OnlineWallpaperItem item)
        {
            await DownloadWallpaperAsync(item);
        }

        [RelayCommand(CanExecute = nameof(CanCancelDownloadItem))]
        private void CancelDownloadItem(OnlineWallpaperItem item)
        {
            if (item == null || !downloadRequests.TryGetValue(item.Id, out var cts))
                return;
            cts.Cancel();
            item.DownloadStatusText = resources.GetString("OnlineWallpaperCancelling");
        }

        private bool CanDownloadItem(OnlineWallpaperItem item)
        {
            return item?.CanDownload == true;
        }

        private bool CanCancelDownloadItem(OnlineWallpaperItem item) => item?.IsDownloading == true;

        private async Task DownloadWallpaperAsync(OnlineWallpaperItem item)
        {
            if (item == null || item.IsDownloading)
                return;

            if (downloadRequests.TryGetValue(item.Id, out var existingCts))
                existingCts.Dispose();
            var cts = new CancellationTokenSource();
            downloadRequests[item.Id] = cts;
            var token = cts.Token;
            string downloadedFile = null;
            item.IsDownloading = true;
            item.IsDownloadSuccess = false;
            item.DownloadStatusText = null;
            item.ResetDownloadProgress();
            try
            {
                await accountService.ConfirmActiveUseAsync(token);
                var record = await catalogService.GetAvailableWallpaperAsync(item.Id, token);
                token.ThrowIfCancellationRequested();
                if (record == null)
                {
                    item.MarkUnavailable();
                    item.DownloadStatusText = resources.GetString("OnlineWallpaperUnavailable");
                    return;
                }
                if (record.Id != item.Id)
                    throw new FormatException("The wallpaper detail ID does not match the requested ID.");

                item.ApplyDetails(record);
                item.SetDownloadedWallpaper(await libraryViewModel.FindOnlineWallpaperAsync(item.Id, token));
                if (item.IsDownloaded)
                {
                    item.DownloadStatusText = resources.GetString("OnlineWallpaperAlreadyDownloaded");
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
                    try
                    {
                        item.DownloadStatusText = string.Format(CultureInfo.CurrentCulture,
                            resources.GetString("OnlineWallpaperDownloading"), i + 1, candidates.Count);
                        string responseContentType = null;
                        await downloader.DownloadFile(candidates[i], downloadedFile, new Progress<(double downloaded, double total)>(progress =>
                        {
                            item.SetDownloadProgress(
                                progress.total > 0 ? Math.Clamp(progress.downloaded * 100 / progress.total, 0, 100) : 0,
                                progress.total < 0 ?
                                    string.Format(CultureInfo.CurrentCulture, resources.GetString("OnlineWallpaperDownloadProgressUnknown"), progress.downloaded) :
                                    string.Format(CultureInfo.CurrentCulture, resources.GetString("OnlineWallpaperDownloadProgressKnown"), progress.downloaded, progress.total));
                        }), token, value => responseContentType = value);
                        token.ThrowIfCancellationRequested();

                        var extension = GetMediaExtension(candidates[i], responseContentType, item.Type.Value);
                        importedMediaFile = downloadedFile + extension;
                        File.Move(downloadedFile, importedMediaFile);
                        downloadedFile = importedMediaFile;

                        item.DownloadStatusText = resources.GetString("OnlineWallpaperImporting");
                        item.ResetDownloadProgress();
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
                item.IsDownloadSuccess = true;
                item.DownloadingProgressText = null;
                item.DownloadStatusText = resources.GetString("OnlineWallpaperDownloaded");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                item.DownloadStatusText = resources.GetString("OnlineWallpaperDownloadCancelled");
            }
            catch (OnlineWallpaperInUseException)
            {
                item.DownloadStatusText = resources.GetString("OnlineWallpaperReplaceInUse");
                await dialogService.ShowDialogAsync(item.DownloadStatusText, resources.GetString("TextError"), resources.GetString("TextOK"));
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                item.DownloadStatusText = resources.GetString("OnlineWallpaperDownloadFailed");
                await dialogService.ShowDialogAsync(item.DownloadStatusText, resources.GetString("TextError"), resources.GetString("TextOK"));
            }
            finally
            {
                TryDelete(downloadedFile);
                item.IsDownloading = false;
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
            var mutationGeneration = favoriteMutationGeneration;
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
                foreach (var record in result.Records)
                {
                    if (record == null || !record.Id.HasValue || record.Id.Value <= 0)
                    {
                        Logger.Warn("Skipping a public wallpaper record without a valid ID.");
                        continue;
                    }
                    if (receivedIds.Add(record.Id.Value))
                    {
                        var item = new OnlineWallpaperItem(record.Id.Value, record, resources);
                        item.IsFavorite = previousFavorites.Contains(item.Id);
                        item.SetDownloadedWallpaper(await libraryViewModel.FindOnlineWallpaperAsync(item.Id, token));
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

                if (received.Count > 0 && accountService.IsSignedIn)
                {
                    try
                    {
                        var favoriteIds = await accountService.GetFavoriteStatusesAsync(received.Select(item => item.Id), token);
                        if (favoriteGeneration == accountService.SessionGeneration)
                            foreach (var item in received)
                                item.IsFavorite = favoriteIds.Contains(item.Id);
                        ApplyFavoriteMutations(received, mutationGeneration);
                        FavoriteStatusText = string.Empty;
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        if (favoriteGeneration == accountService.SessionGeneration)
                        {
                            ApplyFavoriteMutations(received, 0);
                            FavoriteStatusText = string.Format(CultureInfo.CurrentCulture,
                                resources.GetString("OnlineWallpaperFavoriteFailed"), GetErrorMessage(ex));
                        }
                    }
                }
                if (!accountService.IsSignedIn)
                {
                    foreach (var item in received)
                        item.IsFavorite = false;
                }
                if (token.IsCancellationRequested || requestId != listRequestId)
                    return;
                if (favoriteGeneration != accountService.SessionGeneration)
                {
                    await LoadPageAsync(true);
                    return;
                }

                if (refresh)
                {
                    Wallpapers.Clear();
                    loadedIds.Clear();
                    foreach (var record in received)
                    {
                        loadedIds.Add(record.Id);
                        Wallpapers.Add(record);
                    }
                }
                else
                {
                    foreach (var record in received)
                    {
                        loadedIds.Add(record.Id);
                        Wallpapers.Add(record);
                    }
                }
                foreach (var item in received)
                    favoriteMutations.Remove(item.Id);

                currentPage = page;
                HasMore = rawCount > 0 && (long)page * PageSize < result.Total.Value;
                HasLoadError = false;
                StatusText = Wallpapers.Count == 0
                    ? resources.GetString(HasActiveFilters ? "OnlineWallpaperEmpty" : "OnlineWallpaperEmptyUnfiltered") :
                    HasMore ? string.Empty : resources.GetString("OnlineWallpaperNoMore");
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

        public void OnNavigatedFrom()
        {
            isPageActive = false;
            foreach (var cts in downloadRequests.Values)
                cts.Cancel();
            downloadRequests.Clear();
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
            favoriteStatusRequestId++;
            favoriteMutationGeneration = 0;
            favoriteMutations.Clear();
            foreach (var item in Wallpapers)
                item.IsFavorite = false;
            FavoriteStatusText = string.Empty;
            if (isPageActive && accountService.IsSignedIn)
                _ = RefreshFavoriteStatusesAsync();
        }

        private void LibraryViewModel_OnlineWallpaperDeleted(object sender, long remoteId)
        {
            foreach (var item in Wallpapers)
            {
                if (item.Id == remoteId)
                    item.SetDownloadedWallpaper(null);
            }
        }

        private void AccountViewModel_PendingFavoriteCompleted(long wallpaperId, bool isFavorite)
        {
            var item = Wallpapers.FirstOrDefault(wallpaper => wallpaper.Id == wallpaperId);
            if (item == null)
                return;
            favoriteStatusRequestId++;
            favoriteMutations[wallpaperId] = new KeyValuePair<long, bool>(++favoriteMutationGeneration, isFavorite);
            item.IsFavorite = isFavorite;
            FavoriteStatusText = isFavorite
                ? resources.GetString("OnlineWallpaperFavoriteAdded")
                : resources.GetString("OnlineWallpaperFavoriteUnavailable");
        }

        private void SetFavoriteState(OnlineWallpaperItem item, bool isFavorite)
        {
            item.IsFavorite = isFavorite;
            foreach (var wallpaper in Wallpapers.Where(wallpaper => wallpaper.Id == item.Id))
                wallpaper.IsFavorite = isFavorite;
        }

        private void ApplyFavoriteMutations(IEnumerable<OnlineWallpaperItem> items, long afterGeneration)
        {
            foreach (var item in items)
            {
                if (favoriteMutations.TryGetValue(item.Id, out var mutation) && mutation.Key > afterGeneration)
                    item.IsFavorite = mutation.Value;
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

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common;
using Lively.Common.Services;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.OnlineWallpaper;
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
        private readonly IMainNavigator navigator;
        private readonly IResourceService resources;
        private readonly IDownloadService downloader;
        private readonly IDialogService dialogService;
        private readonly LibraryViewModel libraryViewModel;
        private readonly HashSet<long> loadedIds = new();
        private CancellationTokenSource listRequest;
        private CancellationTokenSource detailRequest;
        private CancellationTokenSource downloadRequest;
        private string submittedTitle = string.Empty;
        private int? typeFilter;
        private int currentPage;
        private long listRequestId;
        private long detailRequestId;
        private long favoriteStatusRequestId;
        private long favoriteMutationGeneration;
        private readonly Dictionary<long, KeyValuePair<long, bool>> favoriteMutations = new();
        private long observedSessionGeneration;
        private string observedUsername;

        public OnlineWallpaperViewModel(WallpaperCatalogService catalogService, ClientAccountService accountService,
            IMainNavigator navigator, IResourceService resources, IDownloadService downloader,
            IDialogService dialogService, LibraryViewModel libraryViewModel)
        {
            this.catalogService = catalogService;
            this.accountService = accountService;
            this.navigator = navigator;
            this.resources = resources;
            this.downloader = downloader;
            this.dialogService = dialogService;
            this.libraryViewModel = libraryViewModel;
            StatusText = resources.GetString("OnlineWallpaperLoading");
            observedSessionGeneration = accountService.SessionGeneration;
            observedUsername = accountService.Username;
            accountService.StateChanged += AccountService_StateChanged;
        }

        public ObservableCollection<OnlineWallpaperItem> Wallpapers { get; } = new();

        [ObservableProperty]
        private string searchText;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanLoadMore))]
        private bool isLoading;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanLoadMore))]
        private bool hasMore;

        [ObservableProperty]
        private string statusText;

        [ObservableProperty]
        private bool isDetailVisible;

        [ObservableProperty]
        private bool isDetailLoading;

        [ObservableProperty]
        private string detailStatusText;

        [ObservableProperty]
        private string favoriteStatusText;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanDownload))]
        [NotifyPropertyChangedFor(nameof(CanDownloadAndSet))]
        [NotifyPropertyChangedFor(nameof(CanSetDownloaded))]
        [NotifyPropertyChangedFor(nameof(CanRedownload))]
        [NotifyCanExecuteChangedFor(nameof(DownloadSelectedCommand))]
        [NotifyCanExecuteChangedFor(nameof(DownloadAndSetCommand))]
        [NotifyCanExecuteChangedFor(nameof(SetDownloadedCommand))]
        [NotifyCanExecuteChangedFor(nameof(RedownloadCommand))]
        private OnlineWallpaperItem selectedWallpaper;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanDownload))]
        [NotifyPropertyChangedFor(nameof(CanDownloadAndSet))]
        [NotifyPropertyChangedFor(nameof(CanSetDownloaded))]
        [NotifyPropertyChangedFor(nameof(CanRedownload))]
        [NotifyCanExecuteChangedFor(nameof(DownloadSelectedCommand))]
        [NotifyCanExecuteChangedFor(nameof(DownloadAndSetCommand))]
        [NotifyCanExecuteChangedFor(nameof(SetDownloadedCommand))]
        [NotifyCanExecuteChangedFor(nameof(RedownloadCommand))]
        [NotifyCanExecuteChangedFor(nameof(CancelDownloadCommand))]
        private bool isDownloadBusy;

        [ObservableProperty]
        private double downloadProgress;

        [ObservableProperty]
        private bool isDownloadProgressIndeterminate = true;

        [ObservableProperty]
        private string downloadProgressText;

        [ObservableProperty]
        private string downloadStatusText;

        public bool CanLoadMore => HasMore && !IsLoading;
        public bool CanDownload => CanDownloadAction();
        public bool CanDownloadAndSet => CanDownloadAction();
        public bool CanSetDownloaded => SelectedWallpaper?.IsDownloaded == true && !IsDownloadBusy;
        public bool CanRedownload => SelectedWallpaper?.IsDownloaded == true && CanDownloadDetails();

        partial void OnSelectedWallpaperChanged(OnlineWallpaperItem value)
        {
            UpdateDownloadCommands();
        }

        partial void OnIsDownloadBusyChanged(bool value)
        {
            UpdateDownloadCommands();
        }

        public async Task LoadInitialAsync()
        {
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
            await ResetQueryAsync();
        }

        public async Task SetTypeFilterAsync(int? type)
        {
            await accountService.ConfirmActiveUseAsync(CancellationToken.None);
            if (typeFilter == type)
                return;
            typeFilter = type;
            await ResetQueryAsync();
        }

        public async Task LoadMoreAsync()
        {
            if (!CanLoadMore)
                return;
            await accountService.ConfirmActiveUseAsync(CancellationToken.None);
            await LoadPageAsync(false);
        }

        public async Task ToggleFavoriteAsync(OnlineWallpaperItem item)
        {
            if (item == null || !item.CanChangeFavorite)
                return;
            if (!accountService.IsSignedIn || accountService.PasswordChangeRequired)
            {
                navigator.NavigateTo(ContentPageType.clientAccount, item.Id);
                return;
            }

            var generation = accountService.SessionGeneration;
            favoriteStatusRequestId++;
            favoriteMutationGeneration++;
            var shouldAdd = !item.IsFavorite;
            try
            {
                if (shouldAdd)
                    await accountService.AddFavoriteAsync(item.Id, CancellationToken.None);
                else
                    await accountService.RemoveFavoriteAsync(item.Id, CancellationToken.None);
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
            if (Wallpapers.Count == 0 || !accountService.IsSignedIn || accountService.PasswordChangeRequired)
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

        public void SetPreviewError(string error)
        {
            SelectedWallpaper?.SetPreviewError(error);
        }

        public async Task OpenDetailsAsync(OnlineWallpaperItem item)
        {
            if (item == null)
                return;

            await accountService.ConfirmActiveUseAsync(CancellationToken.None);

            detailRequest?.Cancel();
            detailRequest?.Dispose();
            detailRequest = new CancellationTokenSource();
            var token = detailRequest.Token;
            var requestId = ++detailRequestId;
            SelectedWallpaper = item;
            IsDetailVisible = true;
            IsDetailLoading = true;
            DetailStatusText = resources.GetString("OnlineWallpaperDetailLoading");
            DownloadStatusText = string.Empty;
            item.BeginDetailLoad();

            try
            {
                item.SetDownloadedWallpaper(await libraryViewModel.FindOnlineWallpaperAsync(item.Id, token));
                UpdateDownloadCommands();
                if (token.IsCancellationRequested || requestId != detailRequestId)
                    return;

                var record = await catalogService.GetAvailableWallpaperAsync(item.Id, token);
                if (token.IsCancellationRequested || requestId != detailRequestId)
                    return;
                if (record == null)
                {
                    item.MarkUnavailable();
                    UpdateDownloadCommands();
                    DetailStatusText = resources.GetString("OnlineWallpaperUnavailable");
                    return;
                }
                if (record.Id != item.Id)
                    throw new FormatException("The wallpaper detail ID does not match the requested ID.");

                item.ApplyDetails(record);
                item.SetDownloadedWallpaper(await libraryViewModel.FindOnlineWallpaperAsync(item.Id, token));
                UpdateDownloadCommands();
                DetailStatusText = string.Empty;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                if (requestId == detailRequestId)
                    DetailStatusText = GetErrorMessage(ex);
            }
            finally
            {
                if (requestId == detailRequestId)
                    IsDetailLoading = false;
            }
        }

        public void CloseDetails()
        {
            downloadRequest?.Cancel();
            detailRequest?.Cancel();
            detailRequestId++;
            IsDetailLoading = false;
            IsDetailVisible = false;
            SelectedWallpaper?.StopVideo();
            SelectedWallpaper = null;
        }

        public void OnNavigatedFrom()
        {
            downloadRequest?.Cancel();
            listRequest?.Cancel();
            detailRequest?.Cancel();
            listRequestId++;
            detailRequestId++;
            IsLoading = false;
            IsDetailLoading = false;
            IsDetailVisible = false;
            SelectedWallpaper?.StopVideo();
            SelectedWallpaper = null;
        }

        [RelayCommand(CanExecute = nameof(CanDownloadAction))]
        private Task DownloadSelected()
        {
            return DownloadWallpaperAsync(false, false);
        }

        [RelayCommand(CanExecute = nameof(CanDownloadAction))]
        private Task DownloadAndSet()
        {
            return DownloadWallpaperAsync(false, true);
        }

        [RelayCommand(CanExecute = nameof(CanSetDownloadedAction))]
        private async Task SetDownloaded()
        {
            await SetDownloadedWallpaperAsync(SelectedWallpaper?.DownloadedWallpaper);
        }

        [RelayCommand(CanExecute = nameof(CanRedownloadAction))]
        private async Task Redownload()
        {
            if (!await dialogService.ShowConfirmationDialogAsync(resources.GetString("OnlineWallpaperRedownloadConfirmation")))
                return;
            await DownloadWallpaperAsync(true, false);
        }

        [RelayCommand(CanExecute = nameof(CanCancelDownload))]
        private void CancelDownload()
        {
            downloadRequest?.Cancel();
            DownloadStatusText = resources.GetString("OnlineWallpaperCancelling");
        }

        private bool CanDownloadAction()
        {
            return !IsDownloadBusy && SelectedWallpaper?.IsAvailable == true &&
                SelectedWallpaper.HasMediaCandidates && !SelectedWallpaper.IsDownloaded;
        }

        private bool CanSetDownloadedAction() => CanSetDownloaded;

        private bool CanRedownloadAction()
        {
            return !IsDownloadBusy && SelectedWallpaper?.IsAvailable == true &&
                SelectedWallpaper.HasMediaCandidates && SelectedWallpaper.IsDownloaded;
        }

        private bool CanCancelDownload() => IsDownloadBusy;

        private bool CanDownloadDetails()
        {
            return !IsDownloadBusy && SelectedWallpaper?.IsAvailable == true && SelectedWallpaper.HasMediaCandidates;
        }

        private void UpdateDownloadCommands()
        {
            OnPropertyChanged(nameof(CanDownload));
            OnPropertyChanged(nameof(CanDownloadAndSet));
            OnPropertyChanged(nameof(CanSetDownloaded));
            OnPropertyChanged(nameof(CanRedownload));
            DownloadSelectedCommand.NotifyCanExecuteChanged();
            DownloadAndSetCommand.NotifyCanExecuteChanged();
            SetDownloadedCommand.NotifyCanExecuteChanged();
            RedownloadCommand.NotifyCanExecuteChanged();
            CancelDownloadCommand.NotifyCanExecuteChanged();
        }

        private async Task DownloadWallpaperAsync(bool replace, bool setAfterDownload)
        {
            var item = SelectedWallpaper;
            if (item == null || IsDownloadBusy)
                return;

            IsDownloadBusy = true;
            downloadRequest?.Dispose();
            downloadRequest = new CancellationTokenSource();
            var token = downloadRequest.Token;
            string downloadedFile = null;
            try
            {
                await accountService.ConfirmActiveUseAsync(token);
                var record = await catalogService.GetAvailableWallpaperAsync(item.Id, token);
                token.ThrowIfCancellationRequested();
                if (record == null)
                {
                    item.MarkUnavailable();
                    UpdateDownloadCommands();
                    DownloadStatusText = resources.GetString("OnlineWallpaperUnavailable");
                    return;
                }
                if (record.Id != item.Id)
                    throw new FormatException("The wallpaper detail ID does not match the requested ID.");

                item.ApplyDetails(record);
                item.SetDownloadedWallpaper(await libraryViewModel.FindOnlineWallpaperAsync(item.Id, token));
                UpdateDownloadCommands();
                var existing = item.DownloadedWallpaper;
                if (existing != null && !replace)
                {
                    if (setAfterDownload)
                        await SetDownloadedWallpaperAsync(existing);
                    else
                        DownloadStatusText = resources.GetString("OnlineWallpaperAlreadyDownloaded");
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
                        DownloadStatusText = string.Format(CultureInfo.CurrentCulture,
                            resources.GetString("OnlineWallpaperDownloading"), i + 1, candidates.Count);
                        DownloadProgress = 0;
                        DownloadProgressText = string.Empty;
                        IsDownloadProgressIndeterminate = true;
                        string responseContentType = null;
                        await downloader.DownloadFile(candidates[i], downloadedFile, new Progress<(double downloaded, double total)>(progress =>
                        {
                            IsDownloadProgressIndeterminate = progress.total < 0;
                            DownloadProgress = progress.total > 0 ? Math.Clamp(progress.downloaded * 100 / progress.total, 0, 100) : 0;
                            DownloadProgressText = progress.total < 0 ?
                                string.Format(CultureInfo.CurrentCulture, resources.GetString("OnlineWallpaperDownloadProgressUnknown"), progress.downloaded) :
                                string.Format(CultureInfo.CurrentCulture, resources.GetString("OnlineWallpaperDownloadProgressKnown"), progress.downloaded, progress.total);
                        }), token, value => responseContentType = value);
                        token.ThrowIfCancellationRequested();

                        var extension = GetMediaExtension(candidates[i], responseContentType, item.Type.Value);
                        importedMediaFile = downloadedFile + extension;
                        File.Move(downloadedFile, importedMediaFile);
                        downloadedFile = importedMediaFile;

                        DownloadStatusText = resources.GetString("OnlineWallpaperImporting");
                        IsDownloadProgressIndeterminate = true;
                        imported = await libraryViewModel.ImportOnlineWallpaperAsync(downloadedFile, item.Id,
                            item.Type.Value, item.Title, token);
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
                UpdateDownloadCommands();
                DownloadProgress = 100;
                IsDownloadProgressIndeterminate = false;
                DownloadStatusText = resources.GetString("OnlineWallpaperDownloaded");
                if (setAfterDownload && !token.IsCancellationRequested)
                    await SetDownloadedWallpaperAsync(imported);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                DownloadStatusText = resources.GetString("OnlineWallpaperDownloadCancelled");
            }
            catch (OnlineWallpaperInUseException)
            {
                DownloadStatusText = resources.GetString("OnlineWallpaperReplaceInUse");
                await dialogService.ShowDialogAsync(DownloadStatusText, resources.GetString("TextError"), resources.GetString("TextOK"));
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                DownloadStatusText = resources.GetString("OnlineWallpaperDownloadFailed");
                await dialogService.ShowDialogAsync(DownloadStatusText, resources.GetString("TextError"), resources.GetString("TextOK"));
            }
            finally
            {
                TryDelete(downloadedFile);
                IsDownloadBusy = false;
                IsDownloadProgressIndeterminate = false;
                downloadRequest?.Dispose();
                downloadRequest = null;
            }
        }

        private async Task SetDownloadedWallpaperAsync(LibraryModel model)
        {
            if (model == null)
                return;
            try
            {
                var result = await libraryViewModel.SetOnlineWallpaperAsync(model);
                DownloadStatusText = resources.GetString(result switch
                {
                    OnlineWallpaperSetResult.Succeeded => "OnlineWallpaperSetSucceeded",
                    OnlineWallpaperSetResult.Cancelled => "OnlineWallpaperSetCancelled",
                    _ => "OnlineWallpaperSetFailed"
                });
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                DownloadStatusText = resources.GetString("OnlineWallpaperSetFailed");
                await dialogService.ShowDialogAsync(DownloadStatusText, resources.GetString("TextError"), resources.GetString("TextOK"));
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
            Wallpapers.Clear();
            loadedIds.Clear();
            StatusText = resources.GetString("OnlineWallpaperLoading");
            await LoadPageAsync(true);
        }

        private async Task LoadPageAsync(bool refresh)
        {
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
            if (Wallpapers.Count == 0)
                StatusText = resources.GetString("OnlineWallpaperLoading");

            try
            {
                var result = await catalogService.GetPageAsync(page, submittedTitle, typeFilter, token);
                if (token.IsCancellationRequested || requestId != listRequestId)
                    return;

                var rawCount = result.Records.Count;
                var received = new List<OnlineWallpaperItem>(rawCount);
                var previousFavorites = new HashSet<long>(Wallpapers.Where(item => item.IsFavorite).Select(item => item.Id));
                var receivedIds = refresh ? new HashSet<long>() : loadedIds;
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

                if (received.Count > 0 && accountService.IsSignedIn && !accountService.PasswordChangeRequired)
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
                if (!accountService.IsSignedIn || accountService.PasswordChangeRequired)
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
                        Wallpapers.Add(record);
                }
                foreach (var item in received)
                    favoriteMutations.Remove(item.Id);

                currentPage = page;
                HasMore = rawCount > 0 && (long)page * PageSize < result.Total.Value;
                StatusText = Wallpapers.Count == 0 ? resources.GetString("OnlineWallpaperEmpty") :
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
                StatusText = refresh && Wallpapers.Count > 0 ?
                    string.Format(CultureInfo.CurrentCulture, resources.GetString("OnlineWallpaperRefreshFailed"), error) : error;
            }
            finally
            {
                if (requestId == listRequestId)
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
            favoriteStatusRequestId++;
            favoriteMutationGeneration = 0;
            favoriteMutations.Clear();
            foreach (var item in Wallpapers)
                item.IsFavorite = false;
            FavoriteStatusText = string.Empty;
        }

        private void SetFavoriteState(OnlineWallpaperItem item, bool isFavorite)
        {
            item.IsFavorite = isFavorite;
            foreach (var wallpaper in Wallpapers.Where(wallpaper => wallpaper.Id == item.Id))
                wallpaper.IsFavorite = isFavorite;
            if (SelectedWallpaper?.Id == item.Id)
                SelectedWallpaper.IsFavorite = isFavorite;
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

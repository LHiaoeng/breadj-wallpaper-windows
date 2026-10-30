using CommunityToolkit.Mvvm.ComponentModel;
using Lively.Common.Services;
using Lively.Models.OnlineWallpaper;
using Lively.UI.Shared.Services;
using Newtonsoft.Json;
using NLog;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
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
        private readonly IResourceService resources;
        private readonly HashSet<long> loadedIds = new();
        private CancellationTokenSource listRequest;
        private CancellationTokenSource detailRequest;
        private string submittedTitle = string.Empty;
        private int? typeFilter;
        private int currentPage;
        private long listRequestId;
        private long detailRequestId;

        public OnlineWallpaperViewModel(WallpaperCatalogService catalogService, ClientAccountService accountService,
            IResourceService resources)
        {
            this.catalogService = catalogService;
            this.accountService = accountService;
            this.resources = resources;
            StatusText = resources.GetString("OnlineWallpaperLoading");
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
        private OnlineWallpaperItem selectedWallpaper;

        public bool CanLoadMore => HasMore && !IsLoading;

        public async Task LoadInitialAsync()
        {
            if (currentPage == 0 && Wallpapers.Count == 0 && !IsLoading)
            {
                await accountService.ConfirmActiveUseAsync(CancellationToken.None);
                await LoadPageAsync(true);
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
            item.BeginDetailLoad();

            try
            {
                var record = await catalogService.GetAvailableWallpaperAsync(item.Id, token);
                if (token.IsCancellationRequested || requestId != detailRequestId)
                    return;
                if (record == null)
                {
                    item.MarkUnavailable();
                    DetailStatusText = resources.GetString("OnlineWallpaperUnavailable");
                    return;
                }
                if (record.Id != item.Id)
                    throw new FormatException("The wallpaper detail ID does not match the requested ID.");

                item.ApplyDetails(record);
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
            detailRequest?.Cancel();
            detailRequestId++;
            IsDetailLoading = false;
            IsDetailVisible = false;
            SelectedWallpaper?.StopVideo();
            SelectedWallpaper = null;
        }

        public void OnNavigatedFrom()
        {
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
                var receivedIds = refresh ? new HashSet<long>() : loadedIds;
                foreach (var record in result.Records)
                {
                    if (record == null || !record.Id.HasValue || record.Id.Value <= 0)
                    {
                        Logger.Warn("Skipping a public wallpaper record without a valid ID.");
                        continue;
                    }
                    if (receivedIds.Add(record.Id.Value))
                        received.Add(new OnlineWallpaperItem(record.Id.Value, record, resources));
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

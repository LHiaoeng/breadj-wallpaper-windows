using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI.Collections;
using Lively.Common;
using Lively.Common.Extensions;
using Lively.Common.Factories;
using Lively.Common.Helpers;
using Lively.Common.Helpers.Archive;
using Lively.Common.Helpers.Files;
using Lively.Common.Helpers.Storage;
using Lively.Common.Services;
using Lively.Gallery.Client;
using Lively.Grpc.Client;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.OnlineWallpaper;
using Lively.UI.Shared.Services;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.UI.Shared.ViewModels
{
    public enum OnlineWallpaperSetResult
    {
        Succeeded,
        Cancelled,
        Failed,
    }

    public sealed class OnlineWallpaperInUseException : InvalidOperationException
    {
    }

    public partial class LibraryViewModel : ObservableObject
    {
        public bool IsWorking => downloading.Count != 0;
        public EventHandler<string> WallpaperDeleted;
        public event EventHandler<(long RemoteId, LibraryModel Model)> OnlineWallpaperChanged;
        public event EventHandler<string> WallpaperDownloadFailed;
        public event EventHandler<string> WallpaperDownloadCompleted;
        public event EventHandler<(string, float, float, float)> WallpaperDownloadProgress;

        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly List<(string, CancellationTokenSource)> downloading = new();
        private Dictionary<long, LibraryModel> onlineWallpapersById;
        private readonly ConcurrentDictionary<string, OnlineWallpaperValidationCacheEntry> validatedOnlineWallpapers =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim semaphoreSlimInstallLock = new SemaphoreSlim(1, 1);
        private readonly List<string> wallpaperScanFolders;

        private readonly IDispatcherService dispatcher;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IUserSettingsClient userSettings;
        private readonly IWallpaperLibraryFactory wallpaperLibraryFactory;
        private readonly IDisplayManagerClient displayManager;
        private readonly IMediaFormatConverter mediaFormatConverter;
        private readonly IDialogService dialogService;
        private readonly IFileService fileService;
        private readonly GalleryClient galleryClient;
        private readonly ClientAccountService accountService;

        private readonly IResourceService i18n;
        private TaskCompletionSource<LibraryModel> selectionTaskCompletionSource;

        public LibraryViewModel(IWallpaperLibraryFactory wallpaperLibraryFactory, 
            IDesktopCoreClient desktopCore,
            IDisplayManagerClient displayManager,
            IUserSettingsClient userSettings,
            IDialogService dialogService,
            IDispatcherService dispatcher,
            IResourceService i18n,
            IFileService fileService,
            IMediaFormatConverter mediaFormatConverter,
            GalleryClient galleryClient,
            ClientAccountService accountService)
        {
            this.wallpaperLibraryFactory = wallpaperLibraryFactory;
            this.mediaFormatConverter = mediaFormatConverter;
            this.desktopCore = desktopCore;
            this.displayManager = displayManager;
            this.userSettings = userSettings;
            this.dialogService = dialogService;
            this.dispatcher = dispatcher;
            this.fileService = fileService;
            this.galleryClient = galleryClient;
            this.accountService = accountService;

            this.i18n = i18n;

            wallpaperScanFolders = new List<string>
            {
                Path.Combine(userSettings.Settings.WallpaperDir, Constants.CommonPartialPaths.WallpaperInstallDir),
                Path.Combine(userSettings.Settings.WallpaperDir, Constants.CommonPartialPaths.WallpaperInstallTempDir)
            };

            RecoverOnlineWallpaperBackups(userSettings.Settings.WallpaperDir, wallpaperLibraryFactory);

            LibraryItemsFiltered = new AdvancedCollectionView(LibraryItems, false);
            LibraryItemsFiltered.SortDescriptions.Add(new SortDescription("Title", SortDirection.Ascending));
            using (LibraryItemsFiltered.DeferRefresh())
            {
                LibraryItems.CollectionChanged += LibraryItems_CollectionChanged;
                foreach (var item in ScanWallpaperFolders(wallpaperScanFolders))
                {
                    LibraryItems.Add(item);
                }
            }

            LibrarySelectionMode = userSettings.Settings.RememberSelectedScreen ? "Single" : "None";
            //Select already running item when UI program is started again..
            UpdateSelectedWallpaper();

            desktopCore.WallpaperChanged += DesktopCore_WallpaperChanged;
            i18n.CultureChanged += I18n_CultureChanged;
        }

        [ObservableProperty]
        private AdvancedCollectionView libraryItemsFiltered;

        [ObservableProperty]
        private ObservableCollection<LibraryModel> libraryItems = new();

        private LibraryModel _selectedItem;
        public LibraryModel SelectedItem
        {
            get => _selectedItem;
            set
            {
                if (!userSettings.Settings.RememberSelectedScreen)
                    return;

                if (value != null && value.IsReadyToSet)
                {
                    var versioned = OnlineWallpaperPackage.GetVersionNameFromMedia(value.LivelyInfo.FileName) != null;
                    var wallpapers = desktopCore.Wallpapers.Where(x => x.LivelyInfoFolderPath.Equals(value.LivelyInfoFolderPath, StringComparison.OrdinalIgnoreCase) &&
                        (!versioned || x.MatchesWallpaper(value)));
                    if (wallpapers.Any())
                    {
                        switch (userSettings.Settings.WallpaperArrangement)
                        {
                            case WallpaperArrangement.per:
                                if (!wallpapers.Any(x => userSettings.Settings.SelectedDisplay.Equals(x.Display)))
                                {
                                    desktopCore.SetWallpaper(value, userSettings.Settings.SelectedDisplay);
                                }
                                break;
                            case WallpaperArrangement.span:
                                //Wallpaper already set!
                                break;
                            case WallpaperArrangement.duplicate:
                                //Wallpaper already set!
                                break;
                        }
                    }
                    else
                    {
                        desktopCore.SetWallpaper(value, userSettings.Settings.SelectedDisplay);
                    }
                }
                SetProperty(ref _selectedItem, value);
            }
        }

        [ObservableProperty]
        private string librarySelectionMode = "Single";

        [RelayCommand]
        private async Task LibraryClick(LibraryModel model)
        {
            await accountService.ConfirmActiveUseAsync(CancellationToken.None);
            if (IsSelectionOnlyMode)
            {
                selectionTaskCompletionSource?.TrySetResult(model);
                return;
            }

            if (model is null || userSettings.Settings.RememberSelectedScreen || !model.IsReadyToSet)
                return;

            var monitor = await ChooseWallpaperDisplayAsync();
            if (monitor is not null)
                await desktopCore.SetWallpaper(model, monitor);
        }

        public async Task<OnlineWallpaperSetResult> SetOnlineWallpaperAsync(LibraryModel model)
        {
            await accountService.ConfirmActiveUseAsync(CancellationToken.None);
            if (IsSelectionOnlyMode || model == null || !model.IsReadyToSet)
                return OnlineWallpaperSetResult.Failed;

            var monitor = await ChooseWallpaperDisplayAsync();
            if (monitor == null)
                return OnlineWallpaperSetResult.Cancelled;

            var expectedDisplayIds = userSettings.Settings.WallpaperArrangement == WallpaperArrangement.duplicate
                ? displayManager.DisplayMonitors.Select(x => x.DeviceId).ToList()
                : new List<string> { monitor.DeviceId };
            if (!await desktopCore.SetWallpaperAndVerifyAsync(model, monitor, expectedDisplayIds))
                return OnlineWallpaperSetResult.Failed;

            if (userSettings.Settings.RememberSelectedScreen)
                SetProperty(ref _selectedItem, model, nameof(SelectedItem));
            return OnlineWallpaperSetResult.Succeeded;
        }

        private async Task<DisplayMonitor> ChooseWallpaperDisplayAsync()
        {
            if (userSettings.Settings.RememberSelectedScreen)
                return userSettings.Settings.SelectedDisplay;
            return displayManager.DisplayMonitors.Count == 1 || userSettings.Settings.WallpaperArrangement != WallpaperArrangement.per ?
                displayManager.DisplayMonitors.FirstOrDefault(x => x.IsPrimary) : await dialogService.ShowDisplayChooseDialogAsync();
        }

        private bool _isSelectionOnlyMode;
        public bool IsSelectionOnlyMode
        {
            get => _isSelectionOnlyMode;
            set
            {
                if (!value && userSettings.Settings.RememberSelectedScreen)
                {
                    LibrarySelectionMode = "Single";
                    //Updating library selected item.
                    UpdateSelectedWallpaper();
                }
                else
                {
                    LibrarySelectionMode = "None";
                }
                SetProperty(ref _isSelectionOnlyMode, value);
            }
        }

        public async Task<LibraryModel> SelectItem()
        {
            if (LibraryItems.Count == 0)
                return null;

            selectionTaskCompletionSource = new TaskCompletionSource<LibraryModel>();

            try
            {
                IsSelectionOnlyMode = true;
                return await selectionTaskCompletionSource.Task;
            }
            finally
            {
                IsSelectionOnlyMode = false;
                selectionTaskCompletionSource = null;
            }
        }

        [RelayCommand]
        private void SelectItemCancel()
        {
            selectionTaskCompletionSource?.TrySetResult(null);
        }

        [RelayCommand]
        private void CancelDownload(LibraryModel model)
        {
            CancelDownload(model.LivelyInfo.Id);
        }

        [ObservableProperty]
        private bool isBusy;

        private void DesktopCore_WallpaperChanged(object sender, EventArgs e)
        {
            dispatcher.TryEnqueue(UpdateSelectedWallpaper);
        }

        /// <summary>
        /// Update library selected item based on selected display.
        /// </summary>
        public void UpdateSelectedWallpaper()
        {
            if (!userSettings.Settings.RememberSelectedScreen)
                return;

            var wallpapers = desktopCore.Wallpapers;
            var wallpaper = userSettings.Settings.WallpaperArrangement == WallpaperArrangement.span
                ? wallpapers.FirstOrDefault()
                : wallpapers.FirstOrDefault(x => userSettings.Settings.SelectedDisplay.Equals(x.Display));
            var selected = LibraryItems.FirstOrDefault(x => x.IsReadyToSet &&
                string.Equals(x.LivelyInfoFolderPath, wallpaper?.LivelyInfoFolderPath, StringComparison.OrdinalIgnoreCase) &&
                (OnlineWallpaperPackage.GetVersionNameFromMedia(x.LivelyInfo.FileName) == null || wallpaper?.MatchesWallpaper(x) == true));
            SetProperty(ref _selectedItem, selected, nameof(SelectedItem));
        }

        #region public methods

        /// <summary>
        /// Stop if running and delete wallpaper from library and disk.<br>
        /// (To be called from UI thread.)</br>
        /// </summary>
        /// <param name="obj"></param>
        /// <returns></returns>
        public async Task WallpaperDelete(LibraryModel obj, bool unsubscribe = true)
        {
            await semaphoreSlimInstallLock.WaitAsync();
            try
            {
                if (obj.IsDownloading && unsubscribe)
                {
                    CancelDownload(obj.LivelyInfo.Id);
                    return;
                }

                //close if running.
                await desktopCore.CloseWallpaper(obj);
                var onlineAssociation = ReadOnlineWallpaperAssociation(obj.LivelyInfoFolderPath);
                var isOnline = onlineAssociation?.SourceId == WallpaperCatalogService.SourceId && onlineAssociation.RemoteId > 0;
                if (isOnline)
                    obj = LibraryItems.FirstOrDefault(x => string.Equals(x.LivelyInfoFolderPath, obj.LivelyInfoFolderPath,
                        StringComparison.OrdinalIgnoreCase)) ?? obj;

                var success = isOnline
                    ? await TryRemoveOnlineWallpaperAsync(obj.LivelyInfoFolderPath)
                    : await FileUtil.TryDeleteDirectoryAsync(obj.LivelyInfoFolderPath, 1000, 4000);

                if (success)
                {
                    if (SelectedItem == obj)
                    {
                        SelectedItem = null;
                    }
                    //remove from library.
                    LibraryItems.Remove(obj);
                    if (isOnline)
                        OnlineWallpaperChanged?.Invoke(this, (onlineAssociation.RemoteId, null));
                    WallpaperDeleted?.Invoke(this, obj.LivelyInfo.Id);
                    try
                    {
                        if (!string.IsNullOrEmpty(obj.LivelyPropertyPath))
                        {
                            //Delete LivelyProperties.json backup folder.
                            string[] wpdataDir = Directory.GetDirectories(Path.Combine(userSettings.Settings.WallpaperDir, Constants.CommonPartialPaths.WallpaperSettingsDir));
                            var wpFolderName = new DirectoryInfo(obj.LivelyInfoFolderPath).Name;
                            for (int i = 0; i < wpdataDir.Length; i++)
                            {
                                var item = new DirectoryInfo(wpdataDir[i]).Name;
                                if (wpFolderName.Equals(item, StringComparison.Ordinal))
                                {
                                    _ = FileUtil.TryDeleteDirectoryAsync(wpdataDir[i], 100, 1000);
                                    break;
                                }
                            }
                        }
                    }
                    catch (Exception e)
                    {
                        Logger.Error(e.ToString());
                    }
                }
            }
            finally
            {
                semaphoreSlimInstallLock.Release();
                if (unsubscribe && !string.IsNullOrEmpty(obj.LivelyInfo.Id) && galleryClient.IsLoggedIn)
                {
                    try
                    {
                        await galleryClient.UnsubscribeFromWallpaperAsync(obj.LivelyInfo.Id);
                    }
                    catch (Exception e)
                    {
                        Logger.Error($"Failed to unsubscribe wallpaper: {e}");
                    }
                }
            }
        }

        private async Task<bool> TryRemoveOnlineWallpaperAsync(string folder)
        {
            // A retained version can still have a media handle open. Move the whole item out before deleting any files.
            var stagingRoot = Path.Combine(userSettings.Settings.WallpaperDir,
                Constants.CommonPartialPaths.WallpaperInstallTempDir, OnlineWallpaperPackage.StagingDirectoryName);
            var retiredFolder = Path.Combine(stagingRoot, Guid.NewGuid().ToString("N"));
            foreach (var delay in new[] { 1000, 4000 })
            {
                await Task.Delay(delay);
                if (!Directory.Exists(folder))
                    return true;

                try
                {
                    Directory.CreateDirectory(stagingRoot);
                    Directory.Move(folder, retiredFolder);
                    _ = DeleteRetiredOnlineWallpaperAsync(retiredFolder);
                    return true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Logger.Warn($"Could not remove public wallpaper '{folder}': {ex.Message}");
                }
            }
            Logger.Warn($"Public wallpaper removal retries exhausted for '{folder}'. The library item was retained.");
            return false;
        }

        private static async Task DeleteRetiredOnlineWallpaperAsync(string folder)
        {
            if (!await FileUtil.TryDeleteDirectoryAsync(folder, 0, 4000))
                Logger.Warn($"Could not delete retired public wallpaper '{folder}' after retrying.");
        }

        public async Task WallpaperExport(LibraryModel libraryItem, string saveFile)
        {
            await Task.Run(() =>
            {
                //title ending with '.' can have diff extension (example: parallax.js) or
                //user made a custom filename with diff extension.
                if (Path.GetExtension(saveFile) != ".zip")
                {
                    saveFile += ".zip";
                }

                if (libraryItem.LivelyInfo.Type == WallpaperType.videostream
                    || libraryItem.LivelyInfo.Type == WallpaperType.url)
                {
                    //no wallpaper file on disk, only wallpaper metadata.
                    var tmpDir = Path.Combine(Constants.CommonPaths.TempDir, Path.GetRandomFileName());
                    try
                    {
                        Directory.CreateDirectory(tmpDir);
                        LivelyInfoModel info = new LivelyInfoModel(libraryItem.LivelyInfo)
                        {
                            IsAbsolutePath = false
                        };

                        //..changing absolute filepaths to relative, FileName is not modified since its url.
                        if (libraryItem.ThumbnailPath != null)
                        {
                            File.Copy(libraryItem.ThumbnailPath, Path.Combine(tmpDir, Path.GetFileName(libraryItem.ThumbnailPath)));
                            info.Thumbnail = Path.GetFileName(libraryItem.ThumbnailPath);
                        }
                        if (libraryItem.PreviewClipPath != null)
                        {
                            File.Copy(libraryItem.PreviewClipPath, Path.Combine(tmpDir, Path.GetFileName(libraryItem.PreviewClipPath)));
                            info.Preview = Path.GetFileName(libraryItem.PreviewClipPath);
                        }

                        JsonStorage<LivelyInfoModel>.StoreData(Path.Combine(tmpDir, "LivelyInfo.json"), info);
                        ZipCreate.CreateZip(saveFile, new List<string>() { tmpDir });
                    }
                    finally
                    {
                        _ = FileUtil.TryDeleteDirectoryAsync(tmpDir, 1000, 2000);
                    }
                }
                else if (libraryItem.LivelyInfo.IsAbsolutePath ||
                    OnlineWallpaperPackage.GetVersionNameFromMedia(libraryItem.LivelyInfo.FileName) != null)
                {
                    // Package files from outside the manifest directory into a flat export.
                    var tmpDir = Path.Combine(Constants.CommonPaths.TempDir, Path.GetRandomFileName());
                    try
                    {
                        Directory.CreateDirectory(tmpDir);
                        List<string> files = new List<string>();
                        if (libraryItem.LivelyInfo.Type == WallpaperType.video ||
                        libraryItem.LivelyInfo.Type == WallpaperType.gif ||
                        libraryItem.LivelyInfo.Type == WallpaperType.picture)
                        {
                            files.Add(libraryItem.FilePath);
                        }
                        else
                        {
                            files.AddRange(Directory.GetFiles(Directory.GetParent(libraryItem.FilePath).ToString(), "*.*", SearchOption.AllDirectories));
                        }

                        LivelyInfoModel info = new LivelyInfoModel(libraryItem.LivelyInfo)
                        {
                            IsAbsolutePath = false
                        };
                        info.FileName = Path.GetFileName(info.FileName);

                        //..changing absolute filepaths to relative.
                        if (libraryItem.ThumbnailPath != null)
                        {
                            File.Copy(libraryItem.ThumbnailPath, Path.Combine(tmpDir, Path.GetFileName(libraryItem.ThumbnailPath)));
                            info.Thumbnail = Path.GetFileName(libraryItem.ThumbnailPath);
                        }
                        if (libraryItem.PreviewClipPath != null)
                        {
                            File.Copy(libraryItem.PreviewClipPath, Path.Combine(tmpDir, Path.GetFileName(libraryItem.PreviewClipPath)));
                            info.Preview = Path.GetFileName(libraryItem.PreviewClipPath);
                        }

                        JsonStorage<LivelyInfoModel>.StoreData(Path.Combine(tmpDir, "LivelyInfo.json"), info);
                        if (OnlineWallpaperPackage.GetVersionNameFromMedia(libraryItem.LivelyInfo.FileName) != null)
                        {
                            var source = Path.Combine(Path.GetDirectoryName(libraryItem.FilePath), OnlineWallpaperPackage.AssociationName);
                            if (File.Exists(source))
                                File.Copy(source, Path.Combine(tmpDir, OnlineWallpaperPackage.AssociationName));
                        }
                        List<string> metaData = new List<string>();
                        metaData.AddRange(Directory.GetFiles(tmpDir, "*.*", SearchOption.TopDirectoryOnly));
                        var fileData = new List<ZipCreate.FileData>
                            {
                                new ZipCreate.FileData() { Files = metaData, ParentDirectory = tmpDir },
                                new ZipCreate.FileData() { Files = files, ParentDirectory = Directory.GetParent(libraryItem.FilePath).ToString() }
                            };

                        ZipCreate.CreateZip(saveFile, fileData);
                    }
                    finally
                    {
                        _ = FileUtil.TryDeleteDirectoryAsync(tmpDir, 1000, 2000);
                    }
                }
                else
                {
                    //installed lively wallpaper.
                    ZipCreate.CreateZip(saveFile, new List<string>() { Path.GetDirectoryName(libraryItem.FilePath) });
                }
            });
        }

        public async Task WallpaperShowOnDisk(LibraryModel libraryItem)
        {
            string folderPath =
                libraryItem.LivelyInfo.Type == WallpaperType.url || libraryItem.LivelyInfo.Type == WallpaperType.videostream
                ? libraryItem.LivelyInfoFolderPath : libraryItem.FilePath;
            await fileService.OpenFolderAsync(folderPath);
        }

        public void CancelDownload(string id)
        {
            var item = downloading.Find(x => x.Item1 == id);
            if (item.Item1 != default)
            {
                item.Item2?.Cancel();
                downloading.Remove(item);
            }
        }

        ///<see cref="AddWallpaperGallery(ILibraryModel)"/>
        public void CancelAllDownloads()
        {
            foreach (var item in downloading)
            {
                item.Item2?.Cancel();
            }
        }

        public async Task AddWallpaperGallery(GalleryModel obj)
        {
            var libItem = wallpaperLibraryFactory.CreateFromMetadata(obj.LivelyInfo);
            libItem.ImagePath = obj.Image;
            var downloadFile = Path.Combine(Constants.CommonPaths.TempDir, Path.ChangeExtension(libItem.LivelyInfo.Id, ".zip"));
            var cts = new CancellationTokenSource();
            var downloadItem = (libItem.LivelyInfo.Id, cts);
            downloading.Add(downloadItem);

            try
            {
                await galleryClient.SubscribeToWallpaperAsync(libItem.LivelyInfo.Id);
            }
            catch (Exception e)
            {
                Logger.Error($"Failed to subscribe wallpaper: {e}");
            }

            try
            {
                libItem.IsDownloading = true;
                Logger.Info($"Download Wallpaper -> Title: {libItem.Title} Id: {libItem.LivelyInfo.Id}");
                LibraryItems.Insert(0, libItem);
                await galleryClient.DownloadWallpaperAsync(libItem.LivelyInfo.Id, downloadFile, cts.Token, (progress, downloaded, totalSize) =>
                {
                    downloaded /= 1024 * 1024;
                    totalSize /= 1024 * 1024;

                    libItem.DownloadingProgress = progress;
                    libItem.DownloadingProgressText = $"{downloaded:0.##}/{totalSize:0.##} MB";
                    WallpaperDownloadProgress?.Invoke(this, (libItem.LivelyInfo.Id, progress, downloaded, totalSize));
                });
                var isSelected = SelectedItem == libItem;
                LibraryItems.Remove(libItem);
                var installed = await AddWallpaperFileGallery(downloadFile, libItem.LivelyInfo.Id);
                if (isSelected)
                {
                    //Apply wallpaper
                    SelectedItem = (LibraryModel)installed;
                }

                libItem.IsSubscribed = true;
                WallpaperDownloadCompleted?.Invoke(this, libItem.LivelyInfo.Id);
            }
            catch (OperationCanceledException)
            {
                Logger.Info($"User cancelled gallery wallpaper download: {libItem.Title}");
                WallpaperDownloadFailed?.Invoke(this, libItem.LivelyInfo.Id);
            }
            catch (Exception e)
            {
                Logger.Error($"Failed to add gallery wallpaper: {e}");
                WallpaperDownloadFailed?.Invoke(this, libItem.LivelyInfo.Id);
            }
            finally
            {
                libItem.IsDownloading = false;
                libItem.DownloadingProgress = 0;
                libItem.DownloadingProgressText = "-/- MB";
                downloading.Remove(downloadItem);

                //Remove visual only item from user library
                if (LibraryItems.Contains(libItem))
                    LibraryItems.Remove(libItem);

                //Delete temp file(s)
                if (File.Exists(downloadFile))
                {
                    try
                    {
                        File.Delete(downloadFile);
                    }
                    catch { /* Core will empty temp directory next time app is started */ }
                }
            }
        }

        private async Task<LibraryModel> AddWallpaperFileGallery(string filePath, string id)
        {
            if (FileTypes.IsWallpaperPackage(filePath))
            {
                await semaphoreSlimInstallLock.WaitAsync();
                string installDir = null;
                try
                {
                    installDir = Path.Combine(userSettings.Settings.WallpaperDir, Constants.CommonPartialPaths.WallpaperInstallDir, Path.GetRandomFileName());
                    await Task.Run(() => ZipExtract.ZipExtractFile(filePath, installDir, false));
                    var info = JsonStorage<LivelyInfoModel>.LoadData(Path.Combine(installDir, "LivelyInfo.json"));
                    info.Id = id;
                    JsonStorage<LivelyInfoModel>.StoreData(Path.Combine(installDir, "LivelyInfo.json"), info);
                    return AddWallpaper(installDir);
                }
                catch (Exception)
                {
                    try
                    {
                        Directory.Delete(installDir, true);
                    }
                    catch { }
                    throw;
                }
                finally
                {
                    semaphoreSlimInstallLock.Release();
                }
            }
            else
            {
                throw new InvalidOperationException("Not Lively .zip");
            }
        }

        public async Task<LibraryModel> AddWallpaperFile(string filePath, bool autoSetWallpaper)
        {
            if (FileTypes.IsWallpaperPackageExtension(filePath))
            {
                if (FileTypes.IsWallpaperPackage(filePath))
                {
                    await semaphoreSlimInstallLock.WaitAsync();
                    string installDir = null;
                    try
                    {
                        installDir = Path.Combine(userSettings.Settings.WallpaperDir, Constants.CommonPartialPaths.WallpaperInstallDir, Path.GetRandomFileName());
                        await Task.Run(() => ZipExtract.ZipExtractFile(filePath, installDir, false));
                        // We do not autoSetWallpaper for .zip
                        return AddWallpaper(installDir);
                    }
                    catch (Exception)
                    {
                        try
                        {
                            Directory.Delete(installDir, true);
                        }
                        catch { /* Nothing to do */ }
                    }
                    finally
                    {
                        semaphoreSlimInstallLock.Release();
                    }
                }
                else
                {
                    throw new InvalidOperationException(i18n.GetString("LivelyExceptionNotLivelyZip"));
                }
            }
            else if (FileTypes.GetFileType(filePath) is not (WallpaperType)(-1) and var fileType)
            {
                if (mediaFormatConverter.RequiresConversion(filePath, out var newExt))
                {
                    if (!await dialogService.ShowConfirmationDialogAsync($"{i18n.GetString("DescriptionConfirmFileConvertion/Text")}"))
                        return null;

                    var fileName = Path.GetFileNameWithoutExtension(filePath) + newExt;
                    var outPath = Path.Combine(Constants.CommonPaths.TempDir, fileName);

                    if (!await mediaFormatConverter.TryConvertAsync(filePath, outPath))
                        return null;

                    filePath = outPath;
                    fileType = FileTypes.GetFileType(filePath);
                }

                var arguments = fileType.IsApplicationWallpaper() ? 
                    await dialogService.ShowTextInputDialogAsync(i18n.GetString("TextWallpaperCommandlineArgs"), "Examples: --myarguments1 -myargument2") : 
                    string.Empty;

                // Show and confirm project files.
                if (fileType.IsDirectoryProject() && !await dialogService.ShowWallpaperProjectDirectoryDialogAsync(Path.GetDirectoryName(filePath)))
                    return null;

                var result = await desktopCore.CreateWallpaper(filePath, fileType, arguments);
                var model = result != null ? AddWallpaper(result) : null;

                if (autoSetWallpaper && model != null)
                    await desktopCore.SetWallpaper(model, userSettings.Settings.SelectedDisplay);

                return model;
            }
            throw new InvalidOperationException($"{i18n.GetString("TextUnsupportedFile")} ({Path.GetExtension(filePath)})");
        }

        /// <summary>
        /// Bulk import wallpapers; Only supports local media files and wallpaper package format.
        /// </summary>
        public async Task AddWallpapers(List<string> files, CancellationToken cancellationToken, IProgress<int> progress)
        {
            // Bulk import only supports wallpaper package and media files.
            files.RemoveAll(x => !FileTypes.IsWallpaperPackageExtension(x) && !FileTypes.GetFileType(x).IsMediaWallpaper());
            for (int i = 0; i < files.Count; i++)
            {
                try
                {
                    if (cancellationToken.IsCancellationRequested)
                        break;

                    var file = files[i];
                    if (FileTypes.IsWallpaperPackageExtension(file))
                    {
                        await AddWallpaperFile(file, false);
                    }
                    else
                    {
                        if (mediaFormatConverter.RequiresConversion(file, out var newExt))
                        {
                            var fileName = Path.GetFileNameWithoutExtension(file) + newExt;
                            var outPath = Path.Combine(Constants.CommonPaths.TempDir, fileName);
                            if (!await mediaFormatConverter.TryConvertAsync(file, outPath))
                                continue;

                            file = outPath;
                        }

                        var wallpaperDirectory = Path.Combine(userSettings.Settings.WallpaperDir,
                            Constants.CommonPartialPaths.WallpaperInstallTempDir,
                            Path.GetRandomFileName());


                        var metadata = await wallpaperLibraryFactory.CreateMediaWallpaperPackageAsync(file, wallpaperDirectory, true);
                        if (metadata != null)
                            AddWallpaperFolder(wallpaperDirectory);
                    }
                }
                catch (Exception e)
                {
                    Logger.Error(e);
                }
                progress.Report(100 * (i + 1) / files.Count);
            }
        }

        public async Task<LibraryModel> AddWallpaperLink(Uri uri, bool autoSetWallpaper) => await AddWallpaperLink(uri.OriginalString, autoSetWallpaper);

        public async Task<LibraryModel> AddWallpaperLink(string url, bool autoSetWallpaper)
        {
            var type = (userSettings.Settings.AutoDetectOnlineStreams && WebContentUtil.IsSupportedVideoStream(url)) ? WallpaperType.videostream : WallpaperType.url;
            var result = await desktopCore.CreateWallpaper(url, type);
            var model = result != null ? AddWallpaper(result) : null;

            if (autoSetWallpaper && model != null)
                await desktopCore.SetWallpaper(model, userSettings.Settings.SelectedDisplay);

            return model;
        }

        public LibraryModel AddWallpaperFolder(string folder)
        {
            return AddWallpaper(folder);
        }

        public async Task<Dictionary<long, LibraryModel>> FindOnlineWallpapersAsync(
            IReadOnlyList<long> remoteIds,
            CancellationToken cancellationToken)
        {
            var results = new Dictionary<long, LibraryModel>();
            if (remoteIds == null || remoteIds.Count == 0)
                return results;

            var uniqueIds = remoteIds.Where(id => id > 0).Distinct().ToArray();
            if (uniqueIds.Length == 0)
                return results;

            var librarySnapshot = LibraryItems.ToArray();
            var existingById = onlineWallpapersById;

            var (resolved, builtById) = await Task.Run(() =>
            {
                Dictionary<long, LibraryModel> newlyBuiltById = null;
                var mapById = existingById;
                var matched = new List<(long RemoteId, LibraryModel Model, string Folder, bool NeedsAdd)>();

                foreach (var remoteId in uniqueIds)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var folder = GetOnlineWallpaperFolder(remoteId);
                    var association = ReadOnlineWallpaperAssociation(folder);
                    var model = librarySnapshot.FirstOrDefault(x =>
                        string.Equals(x.LivelyInfoFolderPath, folder, StringComparison.OrdinalIgnoreCase));
                    var needsAdd = false;

                    if (!IsOnlineWallpaperAssociation(association, remoteId))
                    {
                        if (mapById == null)
                        {
                            newlyBuiltById = BuildOnlineWallpaperIndex(librarySnapshot, cancellationToken);
                            mapById = newlyBuiltById;
                        }
                        model = mapById.TryGetValue(remoteId, out var indexed) ? indexed : null;
                        association = model == null ? null : ReadOnlineWallpaperAssociation(model.LivelyInfoFolderPath);
                    }

                    if (!IsOnlineWallpaperAssociation(association, remoteId))
                        continue;

                    if (model == null)
                    {
                        try
                        {
                            model = wallpaperLibraryFactory.CreateFromDirectory(folder);
                            needsAdd = true;
                        }
                        catch
                        {
                            continue;
                        }
                    }

                    if (model == null)
                        continue;

                    try
                    {
                        if (!IsValidOnlineWallpaperCached(model, association))
                            continue;
                        matched.Add((remoteId, model, folder, needsAdd));
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn($"Could not validate downloaded public wallpaper {remoteId}: {ex.Message}");
                    }
                }

                return (matched, newlyBuiltById);
            }, cancellationToken);

            if (builtById != null && onlineWallpapersById == null)
                onlineWallpapersById = builtById;

            foreach (var entry in resolved)
            {
                if (!entry.NeedsAdd || LibraryItems.Contains(entry.Model))
                {
                    results[entry.RemoteId] = entry.Model;
                    continue;
                }

                var existing = LibraryItems.FirstOrDefault(x =>
                    string.Equals(x.LivelyInfoFolderPath, entry.Folder, StringComparison.OrdinalIgnoreCase));
                var added = existing ?? AddWallpaper(entry.Folder);
                if (added != null)
                    results[entry.RemoteId] = added;
            }

            return results;
        }

        public async Task<LibraryModel> FindOnlineWallpaperAsync(long remoteId, CancellationToken cancellationToken)
        {
            var folder = GetOnlineWallpaperFolder(remoteId);
            var association = ReadOnlineWallpaperAssociation(folder);
            var model = LibraryItems.FirstOrDefault(x => string.Equals(x.LivelyInfoFolderPath, folder, StringComparison.OrdinalIgnoreCase));
            if (!IsOnlineWallpaperAssociation(association, remoteId))
            {
                model = FindOnlineWallpaperById(remoteId, cancellationToken);
                association = model == null ? null : ReadOnlineWallpaperAssociation(model.LivelyInfoFolderPath);
            }

            if (!IsOnlineWallpaperAssociation(association, remoteId))
                return null;

            if (model == null)
            {
                try
                {
                    model = wallpaperLibraryFactory.CreateFromDirectory(folder);
                }
                catch
                {
                    return null;
                }
            }
            if (model == null)
                return null;

            try
            {
                if (!await Task.Run(() => IsValidOnlineWallpaperCached(model, association), cancellationToken))
                    return null;
                return LibraryItems.Contains(model) ? model : AddWallpaper(folder);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Warn($"Could not validate downloaded public wallpaper {remoteId}: {ex.Message}");
                return null;
            }
        }

        private static bool IsOnlineWallpaperAssociation(OnlineWallpaperAssociation association, long remoteId)
        {
            return association?.SourceId == WallpaperCatalogService.SourceId && association.RemoteId == remoteId;
        }

        private void LibraryItems_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            onlineWallpapersById = null;
            validatedOnlineWallpapers.Clear();
        }

        private static Dictionary<long, LibraryModel> BuildOnlineWallpaperIndex(
            IEnumerable<LibraryModel> items,
            CancellationToken cancellationToken)
        {
            var wallpapersById = new Dictionary<long, LibraryModel>();
            foreach (var item in items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var association = ReadOnlineWallpaperAssociation(item.LivelyInfoFolderPath);
                if (association?.SourceId == WallpaperCatalogService.SourceId && association.RemoteId > 0)
                    wallpapersById.TryAdd(association.RemoteId, item);
            }
            return wallpapersById;
        }

        private LibraryModel FindOnlineWallpaperById(long remoteId, CancellationToken cancellationToken)
        {
            onlineWallpapersById ??= BuildOnlineWallpaperIndex(LibraryItems, cancellationToken);
            return onlineWallpapersById.TryGetValue(remoteId, out var model) ? model : null;
        }

        public async Task<LibraryModel> ImportOnlineWallpaperAsync(string mediaPath, WallpaperCatalogRecord catalogRecord,
            string title, CancellationToken cancellationToken)
        {
            if (catalogRecord == null || catalogRecord.Id == null || catalogRecord.Id.Value <= 0)
                throw new ArgumentOutOfRangeException(nameof(catalogRecord));
            if (catalogRecord.Type is not (1 or 2))
                throw new InvalidDataException("The public wallpaper has no supported catalog type.");

            var remoteId = catalogRecord.Id.Value;
            var catalogType = catalogRecord.Type.Value;

            await semaphoreSlimInstallLock.WaitAsync(cancellationToken);
            string stagingDirectory = null;
            string targetDirectory = null;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                targetDirectory = GetOnlineWallpaperFolder(remoteId);
                var existingAssociation = ReadOnlineWallpaperAssociation(targetDirectory);
                if (Directory.Exists(targetDirectory) &&
                    (existingAssociation == null || existingAssociation.SourceId != WallpaperCatalogService.SourceId || existingAssociation.RemoteId != remoteId))
                    throw new InvalidOperationException("The local wallpaper destination belongs to another item.");

                var existingModel = LibraryItems.FirstOrDefault(x => string.Equals(x.LivelyInfoFolderPath, targetDirectory, StringComparison.OrdinalIgnoreCase));

                var temporaryRoot = Path.Combine(userSettings.Settings.WallpaperDir,
                    Constants.CommonPartialPaths.WallpaperInstallTempDir, OnlineWallpaperPackage.StagingDirectoryName);
                Directory.CreateDirectory(temporaryRoot);
                stagingDirectory = Path.Combine(temporaryRoot, Guid.NewGuid().ToString("N"));
                using var stagingLease = OnlineWallpaperPackage.AcquireStagingLease(stagingDirectory);
                var version = OnlineWallpaperPackage.GetVersionName(stagingDirectory);
                var payloadDirectory = Path.Combine(stagingDirectory, version);

                var metadata = await wallpaperLibraryFactory.CreateMediaWallpaperPackageAsync(mediaPath, payloadDirectory, true);
                if (metadata == null || !OnlineWallpaperPackage.IsCatalogType(catalogType, metadata.Type))
                    throw new InvalidDataException("The downloaded media type does not match the public wallpaper record.");
                if (metadata.IsAbsolutePath || Path.IsPathRooted(metadata.FileName) ||
                    !string.Equals(Path.GetFileName(metadata.FileName), metadata.FileName, StringComparison.Ordinal))
                    throw new InvalidDataException("The imported media path is invalid.");

                metadata.Title = title;
                metadata.Desc = catalogRecord.Description;
                var importedMediaPath = Path.Combine(payloadDirectory, metadata.FileName);
                var isValidImportedMedia = await Task.Run(() => OnlineWallpaperPackage.IsValidMediaFile(importedMediaPath, catalogType), cancellationToken);
                if (!isValidImportedMedia ||
                    string.IsNullOrWhiteSpace(metadata.Thumbnail) ||
                    !File.Exists(Path.Combine(payloadDirectory, metadata.Thumbnail)))
                    throw new InvalidDataException("The imported wallpaper media could not be validated.");

                var association = new OnlineWallpaperAssociation
                {
                    SourceId = WallpaperCatalogService.SourceId,
                    RemoteId = remoteId,
                    CatalogType = catalogType,
                    ContentHash = await Task.Run(() => GetContentHash(importedMediaPath), cancellationToken),
                    CatalogSource = catalogRecord.Source,
                    SourceUrl = OnlineWallpaperItem.GetHttpUri(catalogRecord.TitleLink)?.AbsoluteUri,
                    Copyright = catalogRecord.Copyright,
                    CopyrightLink = OnlineWallpaperItem.GetHttpUri(catalogRecord.CopyrightLink)?.AbsoluteUri,
                    LaunchTime = catalogRecord.LaunchTime
                };
                File.WriteAllText(Path.Combine(payloadDirectory, OnlineWallpaperPackage.AssociationName),
                    Newtonsoft.Json.JsonConvert.SerializeObject(association), Encoding.UTF8);
                File.Delete(Path.Combine(payloadDirectory, OnlineWallpaperPackage.ManifestName));
                metadata.FileName = Path.Combine(version, metadata.FileName);
                metadata.Thumbnail = Path.Combine(version, metadata.Thumbnail);
                if (!string.IsNullOrEmpty(metadata.Preview))
                    metadata.Preview = Path.Combine(version, metadata.Preview);
                JsonStorage<LivelyInfoModel>.StoreData(Path.Combine(stagingDirectory, OnlineWallpaperPackage.ManifestName), metadata);
                var importedModel = wallpaperLibraryFactory.CreateFromDirectory(stagingDirectory);
                if (!await Task.Run(() => IsValidOnlineWallpaper(importedModel, association), cancellationToken))
                    throw new InvalidDataException("The imported wallpaper package could not be validated.");

                cancellationToken.ThrowIfCancellationRequested();
                var backupDirectory = Path.Combine(userSettings.Settings.WallpaperDir,
                    Constants.CommonPartialPaths.WallpaperInstallTempDir, OnlineWallpaperPackage.BackupDirectoryName, Path.GetRandomFileName());
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var replaced = await desktopCore.ReplaceOnlineWallpaperDirectoriesAsync(stagingDirectory, targetDirectory, backupDirectory, CancellationToken.None);
                    if (!replaced)
                        throw new OnlineWallpaperInUseException();
                }
                catch (OnlineWallpaperInUseException)
                {
                    throw;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    var committedModel = TryCreateValidOnlineWallpaper(targetDirectory, association);
                    if (committedModel == null || !string.Equals(
                        OnlineWallpaperPackage.GetVersionNameFromMedia(committedModel.LivelyInfo.FileName), version, StringComparison.OrdinalIgnoreCase))
                        throw;
                    importedModel = committedModel;
                }

                RelocateModelPaths(importedModel, targetDirectory);
                LocalizeModel(importedModel, userSettings.Settings.Language);
                importedModel.ImagePath = userSettings.Settings.UIMode != LivelyGUIState.lite ? importedModel.ImagePath : importedModel.ThumbnailPath;
                LibraryItems.Add(importedModel);

                if (existingModel != null)
                    LibraryItems.Remove(existingModel);

                UpdateSelectedWallpaper();
                OnlineWallpaperChanged?.Invoke(this, (remoteId, importedModel));
                return importedModel;
            }
            finally
            {
                if (stagingDirectory != null && Directory.Exists(stagingDirectory))
                {
                    try
                    {
                        Directory.Delete(stagingDirectory, true);
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn($"Could not remove public wallpaper staging directory: {ex.Message}");
                    }
                }
                semaphoreSlimInstallLock.Release();
            }
        }


        private string GetOnlineWallpaperFolder(long remoteId)
        {
            return GetOnlineWallpaperFolder(userSettings.Settings.WallpaperDir, remoteId);
        }

        private static string GetOnlineWallpaperFolder(string wallpaperDir, long remoteId)
        {
            if (remoteId <= 0)
                throw new ArgumentOutOfRangeException(nameof(remoteId));
            return Path.Combine(wallpaperDir, Constants.CommonPartialPaths.WallpaperInstallDir,
                $"online-wallpaper-{remoteId.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        private void RecoverOnlineWallpaperBackups(string wallpaperDir, IWallpaperLibraryFactory factory)
        {
            var backupRoot = Path.Combine(wallpaperDir, Constants.CommonPartialPaths.WallpaperInstallTempDir,
                OnlineWallpaperPackage.BackupDirectoryName);
            if (!Directory.Exists(backupRoot))
                return;

            foreach (var backupDirectory in Directory.GetDirectories(backupRoot)
                         .Where(x => !Path.GetFileName(x).StartsWith("invalid-target-", StringComparison.OrdinalIgnoreCase))
                         .OrderByDescending(Directory.GetLastWriteTimeUtc))
            {
                try
                {
                    var association = ReadOnlineWallpaperAssociation(backupDirectory);
                    if (association?.SourceId != WallpaperCatalogService.SourceId || association.RemoteId <= 0)
                        continue;

                    var backupModel = factory.CreateFromDirectory(backupDirectory);
                    if (!IsValidOnlineWallpaper(backupModel, association))
                    {
                        Logger.Warn($"Could not recover invalid public wallpaper backup for {association.RemoteId}.");
                        continue;
                    }

                    var targetDirectory = GetOnlineWallpaperFolder(wallpaperDir, association.RemoteId);
                    var targetAssociation = Directory.Exists(targetDirectory) ? ReadOnlineWallpaperAssociation(targetDirectory) : null;
                    if (targetAssociation?.SourceId == association.SourceId && targetAssociation.RemoteId == association.RemoteId)
                    {
                        if (TryCreateValidOnlineWallpaper(targetDirectory, targetAssociation) != null)
                        {
                            TryDeleteDirectory(backupDirectory, "committed public wallpaper backup");
                            continue;
                        }
                    }

                    if (!Directory.Exists(targetDirectory) ||
                        targetAssociation?.SourceId == association.SourceId && targetAssociation.RemoteId == association.RemoteId)
                    {
                        var quarantineDirectory = Path.Combine(backupRoot, "invalid-target-" + Path.GetRandomFileName());
                        var restored = desktopCore.ReplaceOnlineWallpaperDirectoriesAsync(
                            backupDirectory, targetDirectory, quarantineDirectory, CancellationToken.None).GetAwaiter().GetResult();
                        if (restored)
                        {
                            Logger.Info($"Restored interrupted public wallpaper replacement for {association.RemoteId}.");
                            continue;
                        }
                    }

                    Logger.Warn($"Keeping public wallpaper backup for {association.RemoteId} because its destination already exists and is not valid.");
                }
                catch (Exception ex)
                {
                    Logger.Warn($"Could not recover public wallpaper backup '{backupDirectory}': {ex.Message}");
                }
            }
        }

        private static void TryDeleteDirectory(string path, string description)
        {
            try
            {
                Directory.Delete(path, true);
            }
            catch (Exception ex)
            {
                Logger.Warn($"Could not remove {description}: {ex.Message}");
            }
        }

        private LibraryModel TryCreateValidOnlineWallpaper(string folderPath, OnlineWallpaperAssociation association)
        {
            try
            {
                var model = wallpaperLibraryFactory.CreateFromDirectory(folderPath);
                return IsValidOnlineWallpaper(model, association) ? model : null;
            }
            catch (Exception ex)
            {
                Logger.Warn($"Could not validate public wallpaper destination '{folderPath}': {ex.Message}");
                return null;
            }
        }

        private static void RelocateModelPaths(LibraryModel model, string folderPath)
        {
            var previousFolderPath = model.LivelyInfoFolderPath;
            model.LivelyInfoFolderPath = folderPath;
            model.LivelyInfoLocalizationPath = Path.Combine(folderPath, "LivelyInfo.loc.json");
            model.FilePath = Path.Combine(folderPath, model.LivelyInfo.FileName);
            model.ThumbnailPath = Path.Combine(folderPath, model.LivelyInfo.Thumbnail);
            model.PreviewClipPath = string.IsNullOrWhiteSpace(model.LivelyInfo.Preview) ? null : Path.Combine(folderPath, model.LivelyInfo.Preview);
            model.ImagePath = model.PreviewClipPath ?? model.ThumbnailPath;
            if (model.LivelyPropertyPath != null && IsUnderDirectory(model.LivelyPropertyPath, previousFolderPath))
                model.LivelyPropertyPath = Path.Combine(folderPath, Path.GetFileName(model.LivelyPropertyPath));
            if (model.LivelyPropertyLocalizationPath != null && IsUnderDirectory(model.LivelyPropertyLocalizationPath, previousFolderPath))
                model.LivelyPropertyLocalizationPath = Path.Combine(folderPath, Path.GetFileName(model.LivelyPropertyLocalizationPath));
        }

        private static bool IsUnderDirectory(string path, string directory)
        {
            var prefix = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return Path.GetFullPath(path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        internal static OnlineWallpaperAssociation ReadOnlineWallpaperAssociation(string folder)
        {
            try
            {
                var manifestPath = Path.Combine(folder, OnlineWallpaperPackage.ManifestName);
                string version = null;
                if (File.Exists(manifestPath))
                {
                    try
                    {
                        version = OnlineWallpaperPackage.GetVersionNameFromMedia(
                            OnlineWallpaperPackage.ReadManifest(folder)?.FileName);
                    }
                    catch (Exception ex) when ((ex is Newtonsoft.Json.JsonException or ArgumentNullException) &&
                        File.Exists(Path.Combine(folder, OnlineWallpaperPackage.AssociationName)))
                    {
                        // Legacy source metadata survives a damaged wallpaper manifest.
                    }
                }
                var path = Path.Combine(version == null ? folder : Path.Combine(folder, version), OnlineWallpaperPackage.AssociationName);
                return File.Exists(path) ? Newtonsoft.Json.JsonConvert.DeserializeObject<OnlineWallpaperAssociation>(File.ReadAllText(path)) : null;
            }
            catch
            {
                return null;
            }
        }

        private bool IsValidOnlineWallpaperCached(LibraryModel model, OnlineWallpaperAssociation association)
        {
            var mediaPath = model?.FilePath;
            if (association == null || string.IsNullOrWhiteSpace(association.ContentHash) ||
                model?.LivelyInfo == null || !OnlineWallpaperPackage.IsCatalogType(association.CatalogType, model.LivelyInfo.Type) ||
                string.IsNullOrWhiteSpace(mediaPath) || !File.Exists(mediaPath) ||
                string.IsNullOrWhiteSpace(model.ThumbnailPath) || !File.Exists(model.ThumbnailPath))
            {
                if (!string.IsNullOrWhiteSpace(mediaPath))
                    validatedOnlineWallpapers.TryRemove(mediaPath, out _);
                return false;
            }

            var mediaInfo = new FileInfo(mediaPath);
            var thumbInfo = new FileInfo(model.ThumbnailPath);
            if (validatedOnlineWallpapers.TryGetValue(mediaPath, out var cached) &&
                string.Equals(cached.ContentHash, association.ContentHash, StringComparison.OrdinalIgnoreCase) &&
                cached.CatalogType == association.CatalogType &&
                cached.MediaLength == mediaInfo.Length &&
                cached.MediaLastWriteTimeUtc == mediaInfo.LastWriteTimeUtc &&
                string.Equals(cached.ThumbnailPath, model.ThumbnailPath, StringComparison.OrdinalIgnoreCase) &&
                cached.ThumbnailLastWriteTimeUtc == thumbInfo.LastWriteTimeUtc)
            {
                return true;
            }

            if (IsValidOnlineWallpaper(model, association))
            {
                validatedOnlineWallpapers[mediaPath] = new OnlineWallpaperValidationCacheEntry(
                    association.ContentHash,
                    association.CatalogType,
                    mediaInfo.Length,
                    mediaInfo.LastWriteTimeUtc,
                    model.ThumbnailPath,
                    thumbInfo.LastWriteTimeUtc);
                return true;
            }

            validatedOnlineWallpapers.TryRemove(mediaPath, out _);
            return false;
        }

        private sealed record OnlineWallpaperValidationCacheEntry(
            string ContentHash,
            int CatalogType,
            long MediaLength,
            DateTime MediaLastWriteTimeUtc,
            string ThumbnailPath,
            DateTime ThumbnailLastWriteTimeUtc);

        private static bool IsValidOnlineWallpaper(LibraryModel model, OnlineWallpaperAssociation association)
        {
            var mediaPath = model?.FilePath;
            return association != null && !string.IsNullOrWhiteSpace(association.ContentHash) &&
                model?.LivelyInfo != null && OnlineWallpaperPackage.IsCatalogType(association.CatalogType, model.LivelyInfo.Type) &&
                !string.IsNullOrWhiteSpace(model.ThumbnailPath) && File.Exists(model.ThumbnailPath) &&
                OnlineWallpaperPackage.IsValidMediaFile(mediaPath, association.CatalogType) &&
                string.Equals(association.ContentHash, GetContentHash(mediaPath), StringComparison.OrdinalIgnoreCase);
        }

        private static string GetContentHash(string path)
        {
            using var stream = File.OpenRead(path);
            using var sha256 = SHA256.Create();
            return BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", string.Empty);
        }

        internal sealed class OnlineWallpaperAssociation
        {
            public string SourceId { get; set; }
            public long RemoteId { get; set; }
            public int CatalogType { get; set; }
            public string ContentHash { get; set; }
            public int? CatalogSource { get; set; }
            public string SourceUrl { get; set; }
            public string Copyright { get; set; }
            public string CopyrightLink { get; set; }
            public string LaunchTime { get; set; }
        }

        /// <summary>
        /// Rescans wallpaper directory and update library.
        /// </summary>
        public void UpdateWallpaperDirectory(string newDir)
        {
            LibraryItems.Clear();
            wallpaperScanFolders.Clear();
            wallpaperScanFolders.Add(Path.Combine(newDir, Constants.CommonPartialPaths.WallpaperInstallDir));
            wallpaperScanFolders.Add(Path.Combine(newDir, Constants.CommonPartialPaths.WallpaperInstallTempDir));
            RecoverOnlineWallpaperBackups(newDir, wallpaperLibraryFactory);
            using (LibraryItemsFiltered.DeferRefresh())
            {
                foreach (var item in ScanWallpaperFolders(wallpaperScanFolders))
                {
                    LibraryItems.Add(item);
                }
            }
        }

        public void UpdateAnimationSettings(LivelyGUIState state)
        {
            foreach (var item in LibraryItems)
                item.ImagePath = state == LivelyGUIState.lite ? item.ThumbnailPath : item.PreviewClipPath ?? item.ThumbnailPath;
        }

        #endregion //public methods

        #region helpers

        private LibraryModel AddWallpaper(string folderPath)
        {
            try
            {
                var item = wallpaperLibraryFactory.CreateFromDirectory(folderPath);
                LocalizeModel(item, userSettings.Settings.Language);
                item.ImagePath = userSettings.Settings.UIMode != LivelyGUIState.lite ? item.ImagePath : item.ThumbnailPath;
                LibraryItems.Add(item);
                return item;
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }
            return null;
        }

        public void RemoveWallpaper(LibraryModel model)
        {
            LibraryItems.Remove(model);
        }

        /// <summary>
        /// Load wallpapers from the given parent folder(), only top directory is scanned.
        /// </summary>
        /// <param name="folderPaths">Parent folders to search for subdirectories.</param>
        /// <returns>Sorted(based on Title) wallpaper data.</returns>
        private IEnumerable<LibraryModel> ScanWallpaperFolders(List<string> folderPaths)
        {
            var dir = new List<string[]>();
            for (int i = 0; i < folderPaths.Count; i++)
            {
                try
                {
                    dir.Add(Directory.GetDirectories(folderPaths[i], "*", SearchOption.TopDirectoryOnly));
                }
                catch (Exception e)
                {
                    Logger.Error(e);
                }
            }

            for (int i = 0; i < dir.Count; i++)
            {
                for (int j = 0; j < dir[i].Length; j++)
                {
                    var currDir = dir[i][j];
                    LibraryModel item = null;
                    try
                    {
                        item = wallpaperLibraryFactory.CreateFromDirectory(currDir);
                        LocalizeModel(item, userSettings.Settings.Language);
                        item.ImagePath = userSettings.Settings.UIMode != LivelyGUIState.lite ? item.ImagePath : item.ThumbnailPath;
                        Logger.Info($"Loaded wallpaper: {item.FilePath}");
                    }
                    catch (Exception e)
                    {
                        Logger.Error(e);
                    }

                    if (item != null)
                    {
                        yield return item;
                    }
                }
            }
        }

        private void I18n_CultureChanged(object sender, string e)
        {
            using (LibraryItemsFiltered.DeferRefresh())
            {
                foreach (var item in LibraryItems)
                    LocalizeModel(item, userSettings.Settings.Language);
            }
        }

        private static void LocalizeModel(LibraryModel model, string langCode)
        {
            var localized = LivelyInfoUtil.GetLocalized(model.LivelyInfoLocalizationPath, langCode);
            // We are only changing the display data, keep the original LivelyInfo for restore.
            model.Title = localized?.Title ?? model.LivelyInfo.Title;
            model.Desc = localized?.Desc ?? model.LivelyInfo.Desc;
            model.Author = localized?.Author ?? model.LivelyInfo.Author;
        }

        #endregion //helpers
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common.Factories;
using Lively.Common.Helpers.Files;
using Lively.Common.Helpers.Storage;
using Lively.Common.Services;
using Lively.Core;
using Lively.Helpers;
using Lively.Models;
using Lively.Models.Enums;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace Lively.ViewModels
{
    public partial class LibraryPreviewViewModel : ObservableObject
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        public event EventHandler<bool> OnWindowCloseRequested;
        private readonly IUserSettingsService userSettings;
        private readonly IWallpaperLibraryFactory wallpaperLibraryFactory;

        // Animated preview parameters, ref: 1. 30c,120s 2. 15c, 90s
        private readonly int previewAnimationDelay = 1000 * 1 / 30; //in milliseconds (1/fps)
        private readonly int previewSaveAnimationDelay = 1000 * 1 / 120;
        private readonly int previewTotalFrames = 60;

        public LibraryPreviewViewModel(IUserSettingsService userSettings, IWallpaperLibraryFactory wallpaperLibraryFactory)
        {
            this.userSettings = userSettings;
            this.wallpaperLibraryFactory = wallpaperLibraryFactory;
        }

        [ObservableProperty]
        private string title;

        [ObservableProperty]
        private string description;

        [ObservableProperty]
        private string author;

        [ObservableProperty]
        private string url;

        [ObservableProperty]
        private bool isUserEditable = true;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
        private bool isProcessing = false;

        [ObservableProperty]
        private double currentProgress;

        public IWallpaper Wallpaper { get; set; }

        public Size CaptureArea { get; set; }

        public Rect CapturePosition { get; set; }

        [RelayCommand]
        private async Task Start()
        {
            var model = Wallpaper.Model;
            var destPath = model.LivelyInfoFolderPath;
            var thumbnailPath = Path.Combine(destPath, Path.GetRandomFileName() + ".jpg");
            var previewPath = userSettings.Settings.GifCapture && Wallpaper.Category != WallpaperType.picture
                ? Path.Combine(destPath, Path.GetRandomFileName() + ".gif") : null;
            var committed = false;
            var succeeded = false;
            try
            {
                IsProcessing = true;
                await CreateThumbnailAndPreview(CaptureArea,
                    CapturePosition,
                    thumbnailPath,
                    previewPath,
                    previewAnimationDelay,
                    previewSaveAnimationDelay,
                    previewTotalFrames,
                    new Progress<int>(percent => CurrentProgress = percent - 1));

                committed = OnlineWallpaperReplacement.TryEdit(model, () => UpdateWallpaperFiles(model,
                    Title, Author, Description, Url, thumbnailPath, previewPath));
                if (committed)
                {
                    await wallpaperLibraryFactory.ConvertAbsoluteToRelativePathAsync(model.LivelyInfo, destPath);
                    succeeded = true;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Could not save wallpaper preview for '{destPath}'.");
            }
            finally
            {
                if (!committed)
                {
                    TryDeleteCaptureFile(thumbnailPath);
                    TryDeleteCaptureFile(previewPath);
                }
                IsProcessing = false;
            }
            OnWindowCloseRequested?.Invoke(this, succeeded);
        }

        [RelayCommand(CanExecute = nameof(CanCancel))]
        private void Cancel()
        {
            OnWindowCloseRequested?.Invoke(this, false);
        }

        private bool CanCancel() => !IsProcessing;

        public void LoadModel(LivelyInfoModel model)
        {
            Title = model.Title;
            Author = model.Author;
            Description = model.Desc;
            Url = model.Contact;
        }

        private static async Task CreateThumbnailAndPreview(Size area,
            Rect pos,
            string thumbnailFilePath,
            string previewFilePath,
            int previewAnimationDelay,
            int previewSaveAnimationDelay,
            int previewTotalFrames,
            IProgress<int>? progress)
        {
            // Thumbnail art
            CaptureScreen.CopyScreen(
               thumbnailFilePath,
               (int)pos.Left,
               (int)pos.Top,
               (int)area.Width,
               (int)area.Height);

            // Animated preview art
            if (previewFilePath != null)
            {
                // Window is locked in position during capture, capture position does not need to be updated.
                await CaptureScreen.CaptureGif(
                       previewFilePath,
                       (int)pos.Left,
                       (int)pos.Top,
                       (int)pos.Width,
                       (int)pos.Height,
                       previewAnimationDelay,
                       previewSaveAnimationDelay,
                       previewTotalFrames,
                       progress);
            }
        }

        private static void UpdateWallpaperFiles(
            LibraryModel model,
            string title,
            string author,
            string description,
            string url,
            string thumbnailPath,
            string previewPath)
        {
            var metadata = new LivelyInfoModel(model.LivelyInfo)
            {
                AppVersion = model.LivelyInfo.AppVersion,
                Title = title,
                Author = author,
                Desc = description,
                Contact = url,
                Thumbnail = model.LivelyInfo.IsAbsolutePath ? thumbnailPath : Path.GetFileName(thumbnailPath),
                Preview = model.LivelyInfo.IsAbsolutePath ? previewPath : Path.GetFileName(previewPath)
            };
            var pendingManifest = Path.Combine(model.LivelyInfoFolderPath, Path.GetRandomFileName());
            try
            {
                JsonStorage<LivelyInfoModel>.StoreData(pendingManifest, metadata);
                OnlineWallpaperReplacement.MoveManifest(pendingManifest, Path.Combine(model.LivelyInfoFolderPath, OnlineWallpaperPackage.ManifestName));
            }
            finally
            {
                TryDeleteCaptureFile(pendingManifest);
            }

            model.LivelyInfo = metadata;
            TryDeleteCaptureFile(model.ThumbnailPath);
            TryDeleteCaptureFile(model.PreviewClipPath);
        }

        private static void TryDeleteCaptureFile(string path)
        {
            try
            {
                if (path != null)
                    File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Logger.Warn($"Could not delete wallpaper preview file '{path}': {ex.Message}");
            }
        }
    }
}

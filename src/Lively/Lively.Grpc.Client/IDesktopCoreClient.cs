using Lively.Models;
using Lively.Models.Enums;
using Lively.Common.Helpers.Files;
using Lively.Models.Message;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    public interface IDesktopCoreClient : IDisposable
    {
        ReadOnlyCollection<WallpaperData> Wallpapers { get; }
        string BaseDirectory { get; }
        Version AssemblyVersion { get; }
        bool IsCoreInitialized { get; }

        Task CloseAllWallpapers();
        Task CloseWallpaper(DisplayMonitor monitor);
        Task CloseWallpaper(LibraryModel item);
        Task CloseWallpaper(WallpaperType type);
        Task SetWallpaper(LibraryModel item, DisplayMonitor display);
        Task<bool> SetWallpaperAndVerifyAsync(LibraryModel item, DisplayMonitor display, IReadOnlyCollection<string> expectedDisplayIds);
        Task<bool> ReplaceOnlineWallpaperDirectoriesAsync(string sourceDirectory, string targetDirectory, string backupDirectory, CancellationToken cancellationToken);
        Task SetWallpaper(string livelyInfoPath, string monitorId);
        Task<bool> EditWallpaper(string livelyInfoPath);
        Task<string> CreateWallpaper(string filePath, WallpaperType type, string arguments = null);
        void SendMessageWallpaper(LibraryModel obj, IpcMessage msg);
        void SendMessageWallpaper(DisplayMonitor display, LibraryModel obj, IpcMessage msg);
        Task PreviewWallpaper(string livelyInfoPath);
        Task TakeScreenshot(string monitorId, string savePath);

        event EventHandler WallpaperChanged;
        event EventHandler<Exception> WallpaperError;
    }

    public class WallpaperData
    {
        public string LivelyInfoFolderPath { get; set; }
        public string FilePath { get; set; }
        public string LivelyPropertyCopyPath { get; set; }
        public string ThumbnailPath { get; set; }
        public string PreviewPath { get; set; }
        public DisplayMonitor Display { get; set; }
        public WallpaperType Category { get; set; }

        public bool MatchesWallpaper(LibraryModel model)
        {
            if (model == null || string.IsNullOrWhiteSpace(model.FilePath) || string.IsNullOrWhiteSpace(LivelyInfoFolderPath) ||
                !string.Equals(LivelyInfoFolderPath, model.LivelyInfoFolderPath, StringComparison.OrdinalIgnoreCase))
                return false;

            return string.IsNullOrEmpty(FilePath)
                ? OnlineWallpaperPackage.GetVersionNameFromMedia(model.LivelyInfo?.FileName) == null
                : string.Equals(FilePath, model.FilePath, StringComparison.OrdinalIgnoreCase);
        }
    }

    public class WallpaperUpdatedData
    {
        public LivelyInfoModel Info { get; set; }
        public UpdateWallpaperType Category { get; set; }
        public string InfoPath { get; set; }
    }
}

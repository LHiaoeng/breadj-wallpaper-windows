using Lively.Common.Helpers.Shell;
using Lively.Models;
using Lively.Models.Enums;
using Newtonsoft.Json;
using System;
using System.IO;

namespace Lively.Common.Helpers.Files
{
    public static class OnlineWallpaperPackage
    {
        public const string ManifestName = "LivelyInfo.json";
        public const string AssociationName = "OnlineWallpaperSource.json";
        public const string StagingDirectoryName = "online-wallpaper-staging";
        public const string BackupDirectoryName = "online-wallpaper-backup";
        private const string VersionPrefix = "online-version-";

        public static LivelyInfoModel ReadManifest(string directory)
        {
            using var stream = File.Open(Path.Combine(directory, ManifestName), FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new JsonTextReader(new StreamReader(stream));
            return new JsonSerializer { CheckAdditionalContent = true }.Deserialize<LivelyInfoModel>(reader);
        }

        public static FileStream AcquireStagingLease(string directory)
        {
            // Keep the lease beside the package so publishing can still move the directory.
            return new FileStream(directory + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                1, FileOptions.DeleteOnClose);
        }

        public static string GetVersionName(string stagingDirectory)
        {
            return VersionPrefix + Path.GetFileName(stagingDirectory);
        }

        public static bool IsVersionName(string directoryName)
        {
            return directoryName != null && directoryName.StartsWith(VersionPrefix, StringComparison.OrdinalIgnoreCase) &&
                Guid.TryParseExact(directoryName.Substring(VersionPrefix.Length), "N", out _);
        }

        public static string GetVersionNameFromMedia(string relativeMediaPath)
        {
            if (string.IsNullOrEmpty(relativeMediaPath) || Path.IsPathRooted(relativeMediaPath))
                return null;

            var directoryName = Path.GetDirectoryName(relativeMediaPath);
            return IsVersionName(directoryName) ? directoryName : null;
        }

        public static bool IsValidMediaFile(string path, int catalogType)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || new FileInfo(path).Length == 0 ||
                !IsCatalogType(catalogType, FileTypes.GetFileType(path)))
                return false;

            try
            {
                using var thumbnail = ThumbnailUtil.GetThumbnail(path, 64, 64, ThumbnailUtil.ThumbnailOptions.ThumbnailOnly);
                if (thumbnail.Width > 0 && thumbnail.Height > 0)
                    return true;
            }
            catch
            {
                // Fall through to mpv video decoding fallback when Windows Media Foundation cannot decode the stream.
            }

            return IsCatalogType(catalogType, WallpaperType.video) && VideoThumbnailFallback.CanDecodeVideo(path);
        }

        public static bool IsCatalogType(int catalogType, WallpaperType type)
        {
            return catalogType == 1 ? type == WallpaperType.picture || type == WallpaperType.gif :
                catalogType == 2 && type == WallpaperType.video;
        }
    }
}

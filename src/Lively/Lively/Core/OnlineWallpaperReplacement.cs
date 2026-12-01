using Lively.Common.Helpers.Files;
using System.IO;
using System.Threading;

namespace Lively.Core
{
    internal static class OnlineWallpaperReplacement
    {
        internal static void Publish(string stagingDirectory, string targetDirectory, CancellationToken cancellationToken)
        {
            var version = OnlineWallpaperPackage.GetVersionName(stagingDirectory);
            var stagedPayload = Path.Combine(stagingDirectory, version);
            var stagedManifest = Path.Combine(stagingDirectory, OnlineWallpaperPackage.ManifestName);
            if (!OnlineWallpaperPackage.IsVersionName(version) || !Directory.Exists(stagedPayload) || !File.Exists(stagedManifest))
                throw new InvalidDataException("The staged online wallpaper package is incomplete.");

            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(targetDirectory))
            {
                Directory.Move(stagingDirectory, targetDirectory);
                return;
            }

            // The current media can stay open. The manifest publishes the new media and its source together.
            var installedPayload = Path.Combine(targetDirectory, version);
            Directory.Move(stagedPayload, installedPayload);
            try
            {
                File.Move(stagedManifest, Path.Combine(targetDirectory, OnlineWallpaperPackage.ManifestName), overwrite: true);
            }
            catch
            {
                Directory.Move(installedPayload, stagedPayload);
                throw;
            }
        }
    }
}

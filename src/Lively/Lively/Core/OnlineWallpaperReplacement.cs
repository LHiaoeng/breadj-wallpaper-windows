using Lively.Common.Helpers.Files;
using Lively.Common.Helpers.Pinvoke;
using Lively.Models;
using Microsoft.Win32.SafeHandles;
using Newtonsoft.Json;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Lively.Core
{
    internal static class OnlineWallpaperReplacement
    {
        private static readonly object ManifestLock = new();

        internal static void Publish(string stagingDirectory, string targetDirectory, CancellationToken cancellationToken)
        {
            lock (ManifestLock)
                PublishPackage(stagingDirectory, targetDirectory, cancellationToken);
        }

        internal static bool TryEdit(LibraryModel model, Action save)
        {
            var folder = model.LivelyInfoFolderPath;
            var versioned = OnlineWallpaperPackage.GetVersionNameFromMedia(model.LivelyInfo.FileName) != null;
            if (!versioned && !File.Exists(Path.Combine(folder, OnlineWallpaperPackage.AssociationName)))
            {
                save();
                return true;
            }

            lock (ManifestLock)
            {
                LivelyInfoModel metadata;
                try
                {
                    metadata = OnlineWallpaperPackage.ReadManifest(folder);
                }
                catch (Exception ex) when (ex is JsonException or ArgumentNullException or IOException or UnauthorizedAccessException)
                {
                    return false;
                }

                if (metadata == null || !string.Equals(metadata.FileName, model.LivelyInfo.FileName, StringComparison.OrdinalIgnoreCase))
                    return false;

                save();
                return true;
            }
        }

        internal static (LibraryModel Model, FileStream Lease) LoadPreview(Func<LibraryModel> load)
        {
            lock (ManifestLock)
            {
                var model = load();
                // Windowed players are outside the desktop playback list.
                var lease = OnlineWallpaperPackage.GetVersionNameFromMedia(model.LivelyInfo.FileName) == null
                    ? null : File.Open(model.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                return (model, lease);
            }
        }

        private static void PublishPackage(string stagingDirectory, string targetDirectory, CancellationToken cancellationToken)
        {
            var version = OnlineWallpaperPackage.GetVersionName(stagingDirectory);
            var stagedPayload = Path.Combine(stagingDirectory, version);
            var stagedManifest = Path.Combine(stagingDirectory, OnlineWallpaperPackage.ManifestName);
            if (!OnlineWallpaperPackage.IsVersionName(version) ||
                !File.Exists(Path.Combine(stagedPayload, OnlineWallpaperPackage.AssociationName)) ||
                !File.Exists(stagedManifest))
                throw new InvalidDataException("The staged online wallpaper package is incomplete.");

            LivelyInfoModel metadata;
            try
            {
                metadata = OnlineWallpaperPackage.ReadManifest(stagingDirectory);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentNullException)
            {
                throw new InvalidDataException("The staged online wallpaper manifest is invalid.", ex);
            }

            if (metadata == null || metadata.IsAbsolutePath ||
                !string.Equals(OnlineWallpaperPackage.GetVersionNameFromMedia(metadata.FileName), version, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Path.Combine(stagingDirectory, metadata.FileName)))
                throw new InvalidDataException("The staged manifest does not point to the online wallpaper media.");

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
                MoveManifest(stagedManifest, Path.Combine(targetDirectory, OnlineWallpaperPackage.ManifestName), cancellationToken);
            }
            catch (Exception publishError)
            {
                try
                {
                    Directory.Move(installedPayload, stagedPayload);
                }
                catch (Exception restoreError)
                {
                    throw new AggregateException("Publishing the wallpaper failed and its new files could not return to staging.",
                        publishError, restoreError);
                }
                throw;
            }
        }

        internal static void MoveManifest(string source, string target, CancellationToken cancellationToken = default)
        {
            for (int attempt = 1; ; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    File.Move(source, target, overwrite: true);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (TryReplaceOpenManifest(source, target))
                        return;

                    if (attempt == 3)
                        throw;

                    cancellationToken.WaitHandle.WaitOne(25);
                }
            }
        }

        private static bool TryReplaceOpenManifest(string source, string target)
        {
            // File.Move cannot replace an open destination on Windows even when readers share delete access.
            const int fileRenameInfoEx = 22;
            const uint replaceWithPosixSemantics = 0x1 | 0x2;
            const uint deleteAccess = 0x10000;
            const uint openExisting = 3;
            using var handle = NativeMethods.CreateFile(source, deleteAccess, (uint)(FileShare.ReadWrite | FileShare.Delete),
                IntPtr.Zero, openExisting, 0, IntPtr.Zero);
            if (handle.IsInvalid)
                return false;

            var name = Encoding.Unicode.GetBytes(Path.GetFullPath(target) + '\0');
            int lengthOffset = Marshal.OffsetOf<FileRenameInfo>(nameof(FileRenameInfo.FileNameLength)).ToInt32();
            int nameOffset = Marshal.OffsetOf<FileRenameInfo>(nameof(FileRenameInfo.FileName)).ToInt32();
            var buffer = new byte[nameOffset + name.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, replaceWithPosixSemantics);
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(lengthOffset), name.Length - sizeof(char));
            name.CopyTo(buffer, nameOffset);
            return SetFileInformationByHandle(handle, fileRenameInfoEx, buffer, (uint)buffer.Length);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FileRenameInfo
        {
            public uint Flags;
            public IntPtr RootDirectory;
            public uint FileNameLength;
            public char FileName;
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle file, int informationClass, byte[] buffer, uint bufferSize);

        internal static void CleanStaging(string stagingRoot, DateTime startupTimeUtc, Action<string> warn)
        {
            CleanDirectories(stagingRoot, folder =>
            {
                if (!Guid.TryParseExact(Path.GetFileName(folder), "N", out _) ||
                    Directory.GetCreationTimeUtc(folder) >= startupTimeUtc)
                    return;

                using var lease = OnlineWallpaperPackage.AcquireStagingLease(folder);
                Directory.Delete(folder, recursive: true);
            }, warn);
        }

        internal static void CleanVersions(string targetDirectory, string stagingRoot, IEnumerable<string> activePaths, Action<string> warn)
        {
            lock (ManifestLock)
            {
                string[] referencedPaths = null;
                CleanDirectories(targetDirectory, folder =>
                {
                    if (!OnlineWallpaperPackage.IsVersionName(Path.GetFileName(folder)))
                        return;

                    if (referencedPaths == null)
                    {
                        var metadata = OnlineWallpaperPackage.ReadManifest(targetDirectory);
                        if (string.IsNullOrWhiteSpace(metadata?.FileName) ||
                            !File.Exists(Path.Combine(targetDirectory, metadata.FileName)))
                            throw new InvalidDataException("The current manifest does not identify existing media.");

                        referencedPaths = activePaths.Concat(new[] { metadata.FileName, metadata.Thumbnail, metadata.Preview })
                            .Where(path => !string.IsNullOrWhiteSpace(path))
                            .Select(path => Path.GetFullPath(path, targetDirectory))
                            .ToArray();
                    }

                    var prefix = folder + Path.DirectorySeparatorChar;
                    if (referencedPaths.Any(path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                        return;

                    // Moving first leaves the installed files intact when a player is still closing.
                    Directory.CreateDirectory(stagingRoot);
                    if ((File.GetAttributes(stagingRoot) & FileAttributes.ReparsePoint) != 0)
                        return;
                    var retiredFolder = Path.Combine(stagingRoot, Guid.NewGuid().ToString("N"));
                    using var lease = OnlineWallpaperPackage.AcquireStagingLease(retiredFolder);
                    Directory.Move(folder, retiredFolder);
                    try
                    {
                        Directory.Delete(retiredFolder, recursive: true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        warn($"Could not clean retired online wallpaper directory '{retiredFolder}': {ex.Message}");
                    }
                }, warn);
            }
        }

        private static void CleanDirectories(string root, Action<string> clean, Action<string> warn)
        {
            try
            {
                if (!Directory.Exists(root) || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                    return;

                foreach (var folder in Directory.EnumerateDirectories(root))
                {
                    try
                    {
                        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0)
                            clean(folder);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException)
                    {
                        warn($"Could not clean online wallpaper directory '{folder}': {ex.Message}");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                warn($"Could not scan online wallpaper directory '{root}': {ex.Message}");
            }
        }
    }
}

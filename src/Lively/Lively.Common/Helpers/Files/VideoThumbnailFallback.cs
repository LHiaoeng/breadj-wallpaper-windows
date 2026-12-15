using Lively.Models.Enums;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Lively.Common.Helpers.Files
{
    public static class VideoThumbnailFallback
    {
        public static Func<string> MpvPathResolver { get; set; }

        public static string ResolveMpvPath()
        {
            if (MpvPathResolver != null)
            {
                try
                {
                    var resolved = MpvPathResolver();
                    if (!string.IsNullOrWhiteSpace(resolved) && File.Exists(resolved))
                        return Path.GetFullPath(resolved);
                }
                catch
                {
                    // Fall back to standard relative plugin paths.
                }
            }

            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            if (string.IsNullOrWhiteSpace(baseDir))
                return null;

            var candidates = new[]
            {
                Path.Combine(baseDir, Constants.PlayerPartialPaths.MpvPath),
                Path.Combine(baseDir, "..", "mpv", "mpv.exe"),
                Path.Combine(baseDir, "..", "..", Constants.PlayerPartialPaths.MpvPath)
            };

            foreach (var candidate in candidates)
            {
                try
                {
                    var fullPath = Path.GetFullPath(candidate);
                    if (File.Exists(fullPath))
                        return fullPath;
                }
                catch
                {
                    // Ignore invalid path candidates.
                }
            }

            return null;
        }

        public static bool TryExtractFrame(string videoPath, string outputJpegPath, int maxWidth = 512, int timeoutMs = 10000)
        {
            if (string.IsNullOrWhiteSpace(outputJpegPath))
                return false;

            return TryExtractFrameCore(videoPath, outputJpegPath, maxWidth, timeoutMs);
        }

        public static bool CanDecodeVideo(string videoPath, int timeoutMs = 10000)
        {
            return TryExtractFrameCore(videoPath, null, 64, timeoutMs);
        }

        private static bool TryExtractFrameCore(string videoPath, string outputJpegPath, int maxWidth, int timeoutMs)
        {
            if (string.IsNullOrWhiteSpace(videoPath) || maxWidth <= 0 || timeoutMs <= 0)
                return false;

            string fullVideoPath;
            try
            {
                fullVideoPath = Path.GetFullPath(videoPath);
                if (!File.Exists(fullVideoPath) || new FileInfo(fullVideoPath).Length == 0 ||
                    FileTypes.GetFileType(fullVideoPath) != WallpaperType.video)
                    return false;
            }
            catch
            {
                return false;
            }

            var mpvPath = ResolveMpvPath();
            if (string.IsNullOrWhiteSpace(mpvPath))
                return false;

            var tempDir = Path.Combine(Path.GetTempPath(), "lively-mpv-thumb-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempDir);
                var widthArg = maxWidth.ToString(CultureInfo.InvariantCulture);
                var arguments = string.Format(
                    CultureInfo.InvariantCulture,
                    "--no-config --no-audio --no-sub --no-osc --no-osd-bar --no-terminal --idle=no --keep-open=no --frames=1 --vf=lavfi=[scale=min({0}\\,iw):-2] --vo=image --vo-image-format=jpg --vo-image-outdir={1} -- {2}",
                    widthArg,
                    QuoteArgument(TrimTrailingBackslashes(tempDir)),
                    QuoteArgument(fullVideoPath));

                var startInfo = new ProcessStartInfo
                {
                    FileName = mpvPath,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(mpvPath)
                };

                using var process = Process.Start(startInfo);
                if (process == null)
                    return false;

                if (!process.WaitForExit(timeoutMs))
                {
                    try
                    {
                        process.Kill();
                        process.WaitForExit(2000);
                    }
                    catch
                    {
                        // Process may have exited concurrently.
                    }
                    return false;
                }

                if (process.ExitCode != 0)
                    return false;

                var extractedFile = Directory.GetFiles(tempDir, "*.jpg").FirstOrDefault();
                if (string.IsNullOrEmpty(extractedFile) || !File.Exists(extractedFile) || new FileInfo(extractedFile).Length == 0)
                    return false;

                using (var bitmap = new Bitmap(extractedFile))
                {
                    if (bitmap.Width <= 0 || bitmap.Height <= 0)
                        return false;
                }

                if (outputJpegPath != null)
                {
                    var destinationDir = Path.GetDirectoryName(outputJpegPath);
                    if (!string.IsNullOrEmpty(destinationDir))
                        Directory.CreateDirectory(destinationDir);
                    File.Copy(extractedFile, outputJpegPath, true);
                }

                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                        Directory.Delete(tempDir, true);
                }
                catch
                {
                    // Best-effort cleanup of temporary frame directory.
                }
            }
        }

        private static string TrimTrailingBackslashes(string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;

            var root = Path.GetPathRoot(path);
            if (!string.IsNullOrEmpty(root) && string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
                return path;

            return path.TrimEnd('\\');
        }

        private static string QuoteArgument(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "\"\"";

            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }
}

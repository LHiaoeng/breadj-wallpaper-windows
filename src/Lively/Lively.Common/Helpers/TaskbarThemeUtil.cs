using Microsoft.Win32;
using System;
using System.IO;
using System.Security;

namespace Lively.Common.Helpers
{
    public static class TaskbarThemeUtil
    {
        private static readonly Version FirstUnsupported = new Version(10, 0, 22621, 1343);
        public static bool IsSupportedOnCurrentSystem { get; } = IsSupported(GetWindowsVersion());

        public static bool IsSupported(Version version) => version < FirstUnsupported;

        private static Version GetWindowsVersion()
        {
            var version = Environment.OSVersion.Version;
            // Environment.OSVersion can omit the cumulative update revision.
            if (version.Build == FirstUnsupported.Build && version.Revision <= 0)
            {
                try
                {
                    using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                    if (key?.GetValue("UBR") is int revision && revision >= 0)
                        return new Version(version.Major, version.Minor, version.Build, revision);
                }
                catch (Exception ex) when (ex is SecurityException || ex is UnauthorizedAccessException || ex is IOException)
                {
                    // Preserve the previous OSVersion fallback on restricted systems.
                }
            }
            return version;
        }
    }
}

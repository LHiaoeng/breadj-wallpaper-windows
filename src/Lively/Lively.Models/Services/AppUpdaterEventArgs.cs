using System;
using System.ComponentModel;

namespace Lively.Models.Services
{
    public class AppUpdaterEventArgs : EventArgs
    {
        public AppUpdaterEventArgs(
            AppUpdateStatus updateStatus,
            Version updateVersion,
            DateTime updateDate,
            Uri updateUri,
            string fileName,
            string sha256 = null,
            long fileSizeBytes = 0,
            Uri fallbackUri = null,
            string changelog = null)
        {
            UpdateStatus = updateStatus;
            UpdateVersion = updateVersion;
            UpdateUri = updateUri;
            UpdateDate = updateDate;
            FileName = fileName;
            Sha256 = sha256;
            FileSizeBytes = fileSizeBytes;
            FallbackUri = fallbackUri;
            Changelog = changelog;
        }

        public AppUpdateStatus UpdateStatus { get; }
        public Version UpdateVersion { get; }
        public Uri UpdateUri { get; }
        public DateTime UpdateDate { get; }
        public string FileName { get; }
        public string Sha256 { get; }
        public long FileSizeBytes { get; }
        public Uri FallbackUri { get; }
        public string Changelog { get; }
    }

    public enum AppUpdateStatus
    {
        [Description("Software is up-to-date.")]
        uptodate,
        [Description("Update available.")]
        available,
        [Description("Installed software version higher than whats available online.")]
        invalid,
        [Description("Update not checked yet.")]
        notchecked,
        [Description("Update check failed.")]
        error,
    }
}

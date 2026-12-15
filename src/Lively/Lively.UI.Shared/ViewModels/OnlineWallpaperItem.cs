using CommunityToolkit.Mvvm.ComponentModel;
using Lively.Common.Services;
using Lively.Models;
using Lively.Models.OnlineWallpaper;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.Collections.Generic;

namespace Lively.UI.Shared.ViewModels
{
    public sealed partial class OnlineWallpaperItem : ObservableObject
    {
        private readonly List<Uri> mediaCandidates = new();
        private readonly List<Uri> posterCandidates = new();
        private readonly IResourceService resources;

        public OnlineWallpaperItem(long id, WallpaperCatalogRecord record, IResourceService resources)
        {
            Id = id;
            this.resources = resources;
            UpdateRecord(record);
            IsUnavailable = false;
        }

        internal long FavoriteStatusRevision { get; set; }
        public long Id { get; }
        internal WallpaperCatalogRecord CatalogRecord { get; private set; }
        public string Title { get; private set; }
        public int? Type { get; private set; }
        public string TypeName { get; private set; }
        public string Description { get; private set; }
        public int? Source { get; private set; }
        public string SourceName { get; private set; }
        public string Copyright { get; private set; }
        public string LaunchTime { get; private set; }
        public Uri TitleLink { get; private set; }
        public Uri CopyrightLink { get; private set; }
        public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
        public bool HasType => Type.HasValue;
        public bool HasSource { get; private set; }
        public bool HasCopyright => !string.IsNullOrWhiteSpace(Copyright);
        public bool HasLaunchTime => !string.IsNullOrWhiteSpace(LaunchTime);
        public bool HasAboutInformation => HasDescription || HasType || HasSource || HasCopyright || HasLaunchTime || TitleLink != null || CopyrightLink != null;
        public bool HasMediaCandidates => mediaCandidates.Count > 0;
        public bool IsDownloaded => DownloadedWallpaper != null;
        public bool CanChangeFavorite => IsFavorite || !IsUnavailable;
        public string FavoriteButtonText => resources.GetString(IsFavorite ? "OnlineWallpaperRemoveFavorite" : "OnlineWallpaperAddFavorite");
        public IReadOnlyList<Uri> MediaCandidates => mediaCandidates;
        public IReadOnlyList<Uri> PosterCandidates => posterCandidates;
        public bool HasPosterCandidates => posterCandidates.Count > 0;
        public bool IsCoverMissing => !IsUnavailable && (!HasPosterCandidates || IsCoverLoadFailed);
        public bool HasCoverVisual => !IsUnavailable && HasPosterCandidates && !IsCoverLoadFailed;
        public bool IsImage => Type == 1;
        public bool IsVideo => Type == 2;
        public bool ShowVideoBadge => IsVideo && !IsUnavailable;
        public bool CanPreview => !IsUnavailable && (IsDownloaded || (IsImage || IsVideo) && HasMediaCandidates);
        private bool CanDownloadMedia => !IsUnavailable && !IsDownloading && (IsImage || IsVideo) && HasMediaCandidates;
        public bool CanDownload => CanDownloadMedia && !IsDownloaded;
        public bool CanRedownload => CanDownloadMedia && IsDownloaded;
        public string RedownloadButtonText => resources.GetString("OnlineWallpaperRedownload/Content");
        public bool CanSetWallpaper => !IsUnavailable && IsDownloaded;
        public bool CanShowOnDisk => !IsUnavailable && IsDownloaded;
        public bool ShowActiveBadge => IsActiveWallpaper && !IsDownloading && !IsUnavailable;
        public bool ShowDownloadedBadge => IsDownloaded && !IsActiveWallpaper && !IsDownloading && !IsUnavailable;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(FavoriteButtonText))]
        [NotifyPropertyChangedFor(nameof(CanChangeFavorite))]
        private bool isFavorite;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowActiveBadge))]
        [NotifyPropertyChangedFor(nameof(ShowDownloadedBadge))]
        private bool isActiveWallpaper;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanChangeFavorite))]
        [NotifyPropertyChangedFor(nameof(IsCoverMissing))]
        [NotifyPropertyChangedFor(nameof(HasCoverVisual))]
        [NotifyPropertyChangedFor(nameof(ShowVideoBadge))]
        [NotifyPropertyChangedFor(nameof(ShowActiveBadge))]
        [NotifyPropertyChangedFor(nameof(ShowDownloadedBadge))]
        [NotifyPropertyChangedFor(nameof(CanPreview))]
        [NotifyPropertyChangedFor(nameof(CanDownload))]
        [NotifyPropertyChangedFor(nameof(CanRedownload))]
        [NotifyPropertyChangedFor(nameof(CanSetWallpaper))]
        [NotifyPropertyChangedFor(nameof(CanShowOnDisk))]
        private bool isUnavailable;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsCoverMissing))]
        [NotifyPropertyChangedFor(nameof(HasCoverVisual))]
        private BitmapImage posterImage;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsCoverMissing))]
        [NotifyPropertyChangedFor(nameof(HasCoverVisual))]
        private bool isCoverLoadFailed;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsDownloaded))]
        [NotifyPropertyChangedFor(nameof(ShowActiveBadge))]
        [NotifyPropertyChangedFor(nameof(ShowDownloadedBadge))]
        [NotifyPropertyChangedFor(nameof(CanPreview))]
        [NotifyPropertyChangedFor(nameof(CanDownload))]
        [NotifyPropertyChangedFor(nameof(CanRedownload))]
        [NotifyPropertyChangedFor(nameof(CanSetWallpaper))]
        [NotifyPropertyChangedFor(nameof(CanShowOnDisk))]
        private LibraryModel downloadedWallpaper;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasDownloadProgress))]
        [NotifyPropertyChangedFor(nameof(IsDownloadProgressIndeterminate))]
        [NotifyPropertyChangedFor(nameof(ShowDownloadCancelButton))]
        [NotifyPropertyChangedFor(nameof(ShowActiveBadge))]
        [NotifyPropertyChangedFor(nameof(ShowDownloadedBadge))]
        [NotifyPropertyChangedFor(nameof(ShowDescriptionLine))]
        [NotifyPropertyChangedFor(nameof(DownloadOverlayOpacity))]
        [NotifyPropertyChangedFor(nameof(CanDownload))]
        [NotifyPropertyChangedFor(nameof(CanRedownload))]
        private bool isDownloading;

        [ObservableProperty]
        private bool isDownloadSuccess;

        [ObservableProperty]
        private bool showDownloadSetResult;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasDownloadProgress))]
        [NotifyPropertyChangedFor(nameof(IsDownloadProgressIndeterminate))]
        private double downloadingProgress;

        [ObservableProperty]
        private string downloadingProgressText;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasStatusText))]
        private string downloadStatusText;

        public bool ShowDescriptionLine => HasDescription && !IsDownloading;
        public bool HasDownloadProgress => IsDownloading && DownloadingProgress > 0;
        public bool IsDownloadProgressIndeterminate => IsDownloading && DownloadingProgress <= 0;
        public double DownloadOverlayOpacity => IsDownloading ? 1.0 : 0.0;
        public bool HasStatusText => !string.IsNullOrEmpty(DownloadStatusText);
        public bool ShowDownloadCancelButton => IsDownloading;
        public string DownloadActionButtonText => resources.GetString(IsDownloaded ? "OnlineWallpaperDownloadedBadge/Text" : "OnlineWallpaperDownload/Content");
        public string SetWallpaperButtonText => resources.GetString("OnlineWallpaperSetDownloaded/Content");
        public string CancelDownloadButtonText => resources.GetString("OnlineWallpaperCancelDownload/Content");

        public void SetDownloadedWallpaper(LibraryModel wallpaper)
        {
            DownloadedWallpaper = wallpaper;
            OnPropertyChanged(nameof(DownloadActionButtonText));
            if (wallpaper != null)
            {
                IsDownloading = false;
                IsDownloadSuccess = false;
                DownloadingProgress = 0;
                DownloadingProgressText = null;
            }
            else
            {
                IsActiveWallpaper = false;
                DownloadStatusText = null;
                ResetDownloadProgress();
            }
        }

        public void SetDownloadProgress(double progress, string progressText)
        {
            DownloadingProgress = progress;
            DownloadingProgressText = progressText;
        }

        public void ResetDownloadProgress()
        {
            DownloadingProgress = 0;
            DownloadingProgressText = null;
        }

        public void SetLoadedPoster(BitmapImage bitmap)
        {
            IsCoverLoadFailed = false;
            PosterImage = bitmap;
        }

        public void MarkCoverLoadFailed()
        {
            PosterImage = null;
            IsCoverLoadFailed = true;
        }

        public void ApplyDetails(WallpaperCatalogRecord record)
        {
            UpdateRecord(record);
            IsUnavailable = false;
        }

        public void MarkUnavailable()
        {
            IsUnavailable = true;
            mediaCandidates.Clear();
            posterCandidates.Clear();
            PosterImage = null;
            IsCoverLoadFailed = false;
            OnPropertyChanged(nameof(HasPosterCandidates));
            OnPropertyChanged(nameof(IsCoverMissing));
            OnPropertyChanged(nameof(HasCoverVisual));
        }

        public void StopVideo()
        {
        }

        private void UpdateRecord(WallpaperCatalogRecord record)
        {
            CatalogRecord = record;
            Title = string.IsNullOrWhiteSpace(record.Title) ? resources.GetString("OnlineWallpaperUntitled") : record.Title;
            Type = record.Type;
            TypeName = GetTypeName(Type, resources);
            Description = record.Description;
            Source = record.Source;
            HasSource = record.Source.HasValue;
            SourceName = GetSourceName(record.Source, resources);
            Copyright = record.Copyright;
            LaunchTime = record.LaunchTime;
            TitleLink = GetHttpUri(record.TitleLink);
            CopyrightLink = GetHttpUri(record.CopyrightLink);

            mediaCandidates.Clear();
            mediaCandidates.AddRange(GetResourceUris(record.UrlBackup, record.Url));
            var nextPosters = IsImage
                ? GetResourceUris(record.PosterBackup, record.Poster, record.UrlBackup, record.Url)
                : GetResourceUris(record.PosterBackup, record.Poster);
            var postersChanged = !AreSameUris(posterCandidates, nextPosters);
            posterCandidates.Clear();
            posterCandidates.AddRange(nextPosters);
            if (postersChanged || PosterImage == null)
            {
                PosterImage = null;
                IsCoverLoadFailed = false;
            }

            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(Type));
            OnPropertyChanged(nameof(TypeName));
            OnPropertyChanged(nameof(Description));
            OnPropertyChanged(nameof(Source));
            OnPropertyChanged(nameof(SourceName));
            OnPropertyChanged(nameof(Copyright));
            OnPropertyChanged(nameof(LaunchTime));
            OnPropertyChanged(nameof(TitleLink));
            OnPropertyChanged(nameof(CopyrightLink));
            OnPropertyChanged(nameof(HasDescription));
            OnPropertyChanged(nameof(ShowDescriptionLine));
            OnPropertyChanged(nameof(HasType));
            OnPropertyChanged(nameof(HasSource));
            OnPropertyChanged(nameof(HasCopyright));
            OnPropertyChanged(nameof(HasLaunchTime));
            OnPropertyChanged(nameof(HasAboutInformation));
            OnPropertyChanged(nameof(HasMediaCandidates));
            OnPropertyChanged(nameof(CanPreview));
            OnPropertyChanged(nameof(CanDownload));
            OnPropertyChanged(nameof(CanRedownload));
            OnPropertyChanged(nameof(CanSetWallpaper));
            OnPropertyChanged(nameof(CanShowOnDisk));
            OnPropertyChanged(nameof(IsDownloaded));
            OnPropertyChanged(nameof(IsImage));
            OnPropertyChanged(nameof(IsVideo));
            OnPropertyChanged(nameof(ShowVideoBadge));
            OnPropertyChanged(nameof(ShowActiveBadge));
            OnPropertyChanged(nameof(ShowDownloadedBadge));
            OnPropertyChanged(nameof(HasPosterCandidates));
            OnPropertyChanged(nameof(IsCoverMissing));
            OnPropertyChanged(nameof(HasCoverVisual));
            OnPropertyChanged(nameof(CanChangeFavorite));
            OnPropertyChanged(nameof(FavoriteButtonText));
            OnPropertyChanged(nameof(ShowDownloadCancelButton));
            OnPropertyChanged(nameof(HasDownloadProgress));
        }

        internal static string GetTypeName(int? type, IResourceService resources) => type switch
        {
            1 => resources.GetString("OnlineWallpaperTypeImage"),
            2 => resources.GetString("OnlineWallpaperTypeVideo"),
            null => null,
            _ => resources.GetString("OnlineWallpaperUnsupportedType")
        };

        internal static string GetSourceName(int? source, IResourceService resources) => source switch
        {
            0 => resources.GetString("OnlineWallpaperSourceValueUnknown"),
            1 => resources.GetString("OnlineWallpaperSourceLeague"),
            2 => resources.GetString("OnlineWallpaperSourceBing"),
            4 => resources.GetString("OnlineWallpaperSourceTFT"),
            5 => resources.GetString("OnlineWallpaperSourceDoraemon"),
            6 => resources.GetString("OnlineWallpaperSourceLeagueMobile"),
            7 => resources.GetString("OnlineWallpaperSourceNaraka"),
            8 => resources.GetString("OnlineWallpaperSourceTianya"),
            9 => resources.GetString("OnlineWallpaperSourceGenshin"),
            10 => resources.GetString("OnlineWallpaperSourceOnmyoji"),
            11 => resources.GetString("OnlineWallpaperSourceDNF"),
            12 => resources.GetString("OnlineWallpaperSourceDNFMobile"),
            13 => resources.GetString("OnlineWallpaperSourceFantasyWestward"),
            14 => resources.GetString("OnlineWallpaperSourceHonorOfKings"),
            15 => resources.GetString("OnlineWallpaperSourceSpotlight"),
            16 => resources.GetString("OnlineWallpaperSourceTFTMobile"),
            null => null,
            _ => resources.GetString("OnlineWallpaperSourceUnknown")
        };

        private static bool AreSameUris(IReadOnlyList<Uri> left, IReadOnlyList<Uri> right)
        {
            if (left.Count != right.Count)
                return false;
            for (var i = 0; i < left.Count; i++)
            {
                if (!string.Equals(left[i].AbsoluteUri, right[i].AbsoluteUri, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        private static List<Uri> GetResourceUris(params string[] values)
        {
            var result = new List<Uri>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var value in values)
            {
                var uri = OnlineWallpaperUrlResolver.ResolveResourceUri(value);
                if (uri != null && seen.Add(uri.AbsoluteUri))
                    result.Add(uri);
            }
            return result;
        }

        internal static Uri GetHttpUri(string value)
        {
            return OnlineWallpaperUrlResolver.ResolveExternalHttpUri(value);
        }
    }
}

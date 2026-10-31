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
        private int posterIndex;
        private int imageIndex;
        private int videoIndex;

        public OnlineWallpaperItem(long id, WallpaperCatalogRecord record, IResourceService resources)
        {
            Id = id;
            this.resources = resources;
            UpdateRecord(record);
            IsAvailable = false;
        }

        public long Id { get; }
        public string Title { get; private set; }
        public int? Type { get; private set; }
        public string TypeName { get; private set; }
        public string Description { get; private set; }
        public string SourceName { get; private set; }
        public string Copyright { get; private set; }
        public string LaunchTime { get; private set; }
        public Uri TitleLink { get; private set; }
        public Uri CopyrightLink { get; private set; }
        public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
        public bool HasCopyright => !string.IsNullOrWhiteSpace(Copyright);
        public bool HasLaunchTime => !string.IsNullOrWhiteSpace(LaunchTime);
        public bool HasMediaCandidates => mediaCandidates.Count > 0;
        public bool IsDownloaded => DownloadedWallpaper != null;
        public bool CanChangeFavorite => IsFavorite || !IsUnavailable;
        public string FavoriteButtonText => resources.GetString(IsFavorite ? "OnlineWallpaperRemoveFavorite" : "OnlineWallpaperAddFavorite");
        public IReadOnlyList<Uri> MediaCandidates => mediaCandidates;
        public bool IsCoverMissing => PosterImage == null;
        public bool IsImage => Type == 1;
        public bool IsVideo => Type == 2;
        public bool IsImagePreviewVisible => IsAvailable && IsImage && mediaCandidates.Count > 0;
        public bool IsVideoPlayerVisible => IsAvailable && IsVideo && IsPlaying;
        public bool IsVideoPosterVisible => IsAvailable && IsVideo && !IsPlaying && PosterImage != null;
        public bool IsPreviewUnavailableVisible => IsAvailable && !IsImagePreviewVisible && !IsVideoPlayerVisible && !IsVideoPosterVisible;
        public bool CanStartVideo => IsAvailable && IsVideo && mediaCandidates.Count > 0 && !IsPlaying;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsVideoPlayerVisible))]
        [NotifyPropertyChangedFor(nameof(IsVideoPosterVisible))]
        [NotifyPropertyChangedFor(nameof(CanStartVideo))]
        [NotifyPropertyChangedFor(nameof(IsPreviewUnavailableVisible))]
        private bool isPlaying;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsImagePreviewVisible))]
        [NotifyPropertyChangedFor(nameof(IsVideoPlayerVisible))]
        [NotifyPropertyChangedFor(nameof(IsVideoPosterVisible))]
        [NotifyPropertyChangedFor(nameof(IsPreviewUnavailableVisible))]
        [NotifyPropertyChangedFor(nameof(CanStartVideo))]
        private bool isAvailable;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(FavoriteButtonText))]
        [NotifyPropertyChangedFor(nameof(CanChangeFavorite))]
        private bool isFavorite;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanChangeFavorite))]
        private bool isUnavailable;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsCoverMissing))]
        [NotifyPropertyChangedFor(nameof(IsVideoPosterVisible))]
        [NotifyPropertyChangedFor(nameof(IsPreviewUnavailableVisible))]
        private BitmapImage posterImage;

        [ObservableProperty]
        private BitmapImage detailImage;

        [ObservableProperty]
        private string previewError;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsDownloaded))]
        private LibraryModel downloadedWallpaper;

        public void SetDownloadedWallpaper(LibraryModel wallpaper)
        {
            DownloadedWallpaper = wallpaper;
        }

        public bool TryNextPoster()
        {
            posterIndex++;
            PosterImage = posterIndex < posterCandidates.Count ? new BitmapImage(posterCandidates[posterIndex]) : null;
            return PosterImage != null;
        }

        public void SetPreviewError(string error)
        {
            PreviewError = error;
        }

        public void BeginDetailLoad()
        {
            IsAvailable = false;
            IsUnavailable = false;
            IsPlaying = false;
            PreviewError = null;
            DetailImage = null;
            mediaCandidates.Clear();
        }

        public void ApplyDetails(WallpaperCatalogRecord record)
        {
            UpdateRecord(record);
            IsAvailable = true;
            IsUnavailable = false;
            PreviewError = null;
            imageIndex = 0;
            videoIndex = 0;
            DetailImage = IsImage && mediaCandidates.Count > 0 ? new BitmapImage(mediaCandidates[0]) : null;
        }

        public void MarkUnavailable()
        {
            IsAvailable = false;
            IsUnavailable = true;
            IsPlaying = false;
            mediaCandidates.Clear();
            DetailImage = null;
        }

        public bool TryNextImage()
        {
            imageIndex++;
            if (imageIndex >= mediaCandidates.Count)
            {
                DetailImage = null;
                return false;
            }

            DetailImage = new BitmapImage(mediaCandidates[imageIndex]);
            return true;
        }

        public Uri StartVideo()
        {
            if (!CanStartVideo)
                return null;

            videoIndex = 0;
            IsPlaying = true;
            return mediaCandidates[videoIndex];
        }

        public Uri TryNextVideo()
        {
            videoIndex++;
            if (videoIndex >= mediaCandidates.Count)
            {
                IsPlaying = false;
                return null;
            }

            return mediaCandidates[videoIndex];
        }

        public void StopVideo()
        {
            IsPlaying = false;
        }

        private void UpdateRecord(WallpaperCatalogRecord record)
        {
            Title = string.IsNullOrWhiteSpace(record.Title) ? resources.GetString("OnlineWallpaperUntitled") : record.Title;
            Type = record.Type;
            TypeName = Type == 1 ? resources.GetString("OnlineWallpaperTypeImage") :
                Type == 2 ? resources.GetString("OnlineWallpaperTypeVideo") : resources.GetString("OnlineWallpaperUnsupportedType");
            Description = record.Description;
            SourceName = record.Source == 1 ? resources.GetString("OnlineWallpaperSourceLeague") :
                record.Source == 2 ? resources.GetString("OnlineWallpaperSourceBing") : resources.GetString("OnlineWallpaperSourceUnknown");
            Copyright = record.Copyright;
            LaunchTime = record.LaunchTime;
            TitleLink = GetHttpUri(record.TitleLink);
            CopyrightLink = GetHttpUri(record.CopyrightLink);

            mediaCandidates.Clear();
            mediaCandidates.AddRange(GetHttpUris(record.UrlBackup, record.Url));
            posterCandidates.Clear();
            posterCandidates.AddRange(GetHttpUris(record.PosterBackup, record.Poster));
            if (posterCandidates.Count == 0 && IsImage)
                posterCandidates.AddRange(mediaCandidates);
            posterIndex = 0;
            imageIndex = 0;
            videoIndex = 0;
            PosterImage = posterCandidates.Count > 0 ? new BitmapImage(posterCandidates[0]) : null;

            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(Type));
            OnPropertyChanged(nameof(TypeName));
            OnPropertyChanged(nameof(Description));
            OnPropertyChanged(nameof(SourceName));
            OnPropertyChanged(nameof(Copyright));
            OnPropertyChanged(nameof(LaunchTime));
            OnPropertyChanged(nameof(TitleLink));
            OnPropertyChanged(nameof(CopyrightLink));
            OnPropertyChanged(nameof(HasDescription));
            OnPropertyChanged(nameof(HasCopyright));
            OnPropertyChanged(nameof(HasLaunchTime));
            OnPropertyChanged(nameof(HasMediaCandidates));
            OnPropertyChanged(nameof(IsDownloaded));
            OnPropertyChanged(nameof(IsImage));
            OnPropertyChanged(nameof(IsVideo));
            OnPropertyChanged(nameof(IsImagePreviewVisible));
            OnPropertyChanged(nameof(IsPreviewUnavailableVisible));
            OnPropertyChanged(nameof(CanStartVideo));
        }

        private static List<Uri> GetHttpUris(params string[] values)
        {
            var result = new List<Uri>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var value in values)
            {
                var uri = GetHttpUri(value);
                if (uri != null && seen.Add(uri.AbsoluteUri))
                    result.Add(uri);
            }
            return result;
        }

        private static Uri GetHttpUri(string value)
        {
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && string.IsNullOrEmpty(uri.UserInfo) ? uri : null;
        }
    }
}

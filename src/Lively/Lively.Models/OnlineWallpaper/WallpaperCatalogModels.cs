using System.Collections.Generic;

namespace Lively.Models.OnlineWallpaper
{
    public sealed class WallpaperCatalogPage
    {
        public List<WallpaperCatalogRecord> Records { get; set; }
        public long? Total { get; set; }
    }

    public sealed class WallpaperCatalogRecord
    {
        public long? Id { get; set; }
        public int? Type { get; set; }
        public string Title { get; set; }
        public string TitleLink { get; set; }
        public string Url { get; set; }
        public string UrlBackup { get; set; }
        public string UrlBase { get; set; }
        public string Poster { get; set; }
        public string PosterBackup { get; set; }
        public string Description { get; set; }
        public int? Source { get; set; }
        public string Copyright { get; set; }
        public string CopyrightLink { get; set; }
        public string LaunchTime { get; set; }
        public string BingCountry { get; set; }
    }

    public sealed class WallpaperFavoritePage
    {
        public List<WallpaperFavoriteRecord> Records { get; set; }
        public long? Total { get; set; }
    }

    public sealed class WallpaperFavoriteRecord
    {
        public long? FavoriteId { get; set; }
        public long? Id { get; set; }
        public string Title { get; set; }
        public string FavoriteTime { get; set; }
        public bool Available { get; set; }
        public WallpaperCatalogRecord Wallpaper { get; set; }
    }

    public sealed class WallpaperFavoriteStatus
    {
        public List<long> FavoriteWallpaperIds { get; set; }
    }
}

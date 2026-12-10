using Lively.Models.Enums;

namespace Lively.Common.Services
{
    public static class AnalyticsNavigationPolicy
    {
        public static string GetPageId(ContentPageType pageType, bool isReload, bool navigationSucceeded)
        {
            if (isReload || !navigationSucceeded)
                return null;

            return pageType == ContentPageType.onlineWallpapers ? "online_wallpapers" : null;
        }
    }
}

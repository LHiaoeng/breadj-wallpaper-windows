using Lively.Common.Services;
using Lively.Models.Enums;

Expect(
    AnalyticsNavigationPolicy.GetPageId(ContentPageType.onlineWallpapers, isReload: false, navigationSucceeded: true)
        == "online_wallpapers",
    "A successful entry to Online Wallpapers should produce its registered page id.");
Expect(
    AnalyticsNavigationPolicy.GetPageId(ContentPageType.onlineWallpapers, isReload: true, navigationSucceeded: true)
        is null,
    "Reloading Online Wallpapers should not produce a page-view event.");
Expect(
    AnalyticsNavigationPolicy.GetPageId(ContentPageType.onlineWallpapers, isReload: false, navigationSucceeded: false)
        is null,
    "A failed navigation should not produce a page-view event.");
Expect(
    AnalyticsNavigationPolicy.GetPageId(ContentPageType.library, isReload: false, navigationSucceeded: true) is null,
    "Pages outside the collection allowlist should not produce a page-view event.");

Console.WriteLine("PASS: analytics page ids follow successful page entry only.");

static void Expect(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

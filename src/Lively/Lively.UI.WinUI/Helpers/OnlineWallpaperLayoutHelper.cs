using Lively.Common.Services;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;

namespace Lively.UI.WinUI.Helpers
{
    public sealed record OnlineWallpaperSourceOption(string Label, int? SourceValue);

    public static class OnlineWallpaperLayoutHelper
    {
        public static IReadOnlyList<OnlineWallpaperSourceOption> CreateSourceFilterOptions(IResourceService resources)
        {
            return new OnlineWallpaperSourceOption[]
            {
                new(resources.GetString("OnlineWallpaperSourceFilterAll/Content"), null),
                new(resources.GetString("OnlineWallpaperSourceFilterUnknown/Content"), 0),
                new(resources.GetString("OnlineWallpaperSourceFilterLeague/Content"), 1),
                new(resources.GetString("OnlineWallpaperSourceFilterBing/Content"), 2),
                new(resources.GetString("OnlineWallpaperSourceFilterTFT/Content"), 4),
                new(resources.GetString("OnlineWallpaperSourceFilterDoraemon/Content"), 5),
                new(resources.GetString("OnlineWallpaperSourceFilterLeagueMobile/Content"), 6),
                new(resources.GetString("OnlineWallpaperSourceFilterNaraka/Content"), 7),
                new(resources.GetString("OnlineWallpaperSourceFilterTianya/Content"), 8),
                new(resources.GetString("OnlineWallpaperSourceFilterGenshin/Content"), 9),
                new(resources.GetString("OnlineWallpaperSourceFilterOnmyoji/Content"), 10),
                new(resources.GetString("OnlineWallpaperSourceFilterDNF/Content"), 11),
                new(resources.GetString("OnlineWallpaperSourceFilterDNFMobile/Content"), 12),
                new(resources.GetString("OnlineWallpaperSourceFilterFantasyWestward/Content"), 13),
                new(resources.GetString("OnlineWallpaperSourceFilterHonorOfKings/Content"), 14),
                new(resources.GetString("OnlineWallpaperSourceFilterSpotlight/Content"), 15),
                new(resources.GetString("OnlineWallpaperSourceFilterTFTMobile/Content"), 16)
            };
        }

        public static void UpdateAdaptiveGridItemSize(
            GridView gridView,
            double minCardWidth = 240,
            double targetCardWidth = 280,
            double maxCardWidth = 340,
            double itemMargin = 6)
        {
            if (gridView?.ItemsPanelRoot is not ItemsWrapGrid panel || gridView.ActualWidth <= 0)
                return;

            var availableWidth = GetAvailableWidth(gridView);
            if (availableWidth <= 0)
                return;

            var slotSpacing = itemMargin * 2;
            var columns = Math.Max(1, (int)Math.Floor(availableWidth / (targetCardWidth + slotSpacing)));
            var slotWidth = availableWidth / columns;

            if (slotWidth - slotSpacing > maxCardWidth)
            {
                columns = Math.Max(1, (int)Math.Ceiling(availableWidth / (maxCardWidth + slotSpacing)));
                slotWidth = availableWidth / columns;
            }
            else if (columns > 1 && slotWidth - slotSpacing < minCardWidth)
            {
                columns = Math.Max(1, (int)Math.Floor(availableWidth / (minCardWidth + slotSpacing)));
                slotWidth = availableWidth / columns;
            }

            var finalSlotWidth = Math.Floor(Math.Min(availableWidth, slotWidth));
            var cardWidth = Math.Max(120, finalSlotWidth - slotSpacing);
            var cardHeight = Math.Round(cardWidth * 9.0 / 16.0);
            var finalSlotHeight = cardHeight + slotSpacing;

            if (double.IsNaN(panel.ItemWidth) ||
                Math.Abs(panel.ItemWidth - finalSlotWidth) >= 1.0 ||
                double.IsNaN(panel.ItemHeight) ||
                Math.Abs(panel.ItemHeight - finalSlotHeight) >= 1.0)
            {
                panel.ItemWidth = finalSlotWidth;
                panel.ItemHeight = finalSlotHeight;
            }
        }

        public static int GetViewportItemCapacity(GridView gridView, double viewportHeight)
        {
            if (gridView.ItemsPanelRoot is not ItemsWrapGrid panel ||
                !(panel.ItemWidth > 0 && panel.ItemHeight > 0) || viewportHeight <= gridView.Padding.Top)
                return 0;

            var columns = Math.Max(1, (int)Math.Floor(GetAvailableWidth(gridView) / panel.ItemWidth));
            var rows = (int)Math.Ceiling((viewportHeight - gridView.Padding.Top) / panel.ItemHeight);
            return columns * rows;
        }

        private static double GetAvailableWidth(GridView gridView) =>
            gridView.ActualWidth - gridView.Padding.Left - gridView.Padding.Right - 2;
    }
}

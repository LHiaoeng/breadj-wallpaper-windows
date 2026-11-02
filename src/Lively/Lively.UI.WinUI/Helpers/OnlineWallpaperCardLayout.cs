using Microsoft.UI.Xaml.Controls;
using System;

namespace Lively.UI.WinUI.Helpers
{
    internal static class OnlineWallpaperCardLayout
    {
        public static void Update(GridView grid, ItemsWrapGrid itemsPanel)
        {
            var availableWidth = grid.ActualWidth;
            if (availableWidth <= 0)
                return;

            const double spacing = 10;
            const double minimumCardWidth = 240;
            var columns = Math.Max(1, (int)Math.Floor((availableWidth + spacing) / (minimumCardWidth + spacing)));
            var cardWidth = (availableWidth - spacing * (columns - 1)) / columns;
            itemsPanel.ItemWidth = cardWidth;
            itemsPanel.ItemHeight = cardWidth * 9 / 16;
        }
    }
}

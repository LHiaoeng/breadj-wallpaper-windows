using Lively.UI.WinUI.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.ComponentModel;

namespace Lively.UI.WinUI.UserControls
{
    public sealed partial class WallpaperSkeletonGrid : UserControl
    {
        private const int PlaceholderCount = 12;

        public static readonly DependencyProperty IsActiveProperty =
            DependencyProperty.Register(
                nameof(IsActive),
                typeof(bool),
                typeof(WallpaperSkeletonGrid),
                new PropertyMetadata(false, OnIsActiveChanged));

        private readonly SkeletonCardItem[] items;

        public WallpaperSkeletonGrid()
        {
            InitializeComponent();
            items = new SkeletonCardItem[PlaceholderCount];
            for (var i = 0; i < PlaceholderCount; i++)
                items[i] = new SkeletonCardItem();
            SkeletonGrid.ItemsSource = items;
        }

        public bool IsActive
        {
            get => (bool)GetValue(IsActiveProperty);
            set => SetValue(IsActiveProperty, value);
        }

        private static void OnIsActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is WallpaperSkeletonGrid grid && e.NewValue is bool active)
            {
                for (var i = 0; i < grid.items.Length; i++)
                    grid.items[i].IsActive = active;
            }
        }

        private void SkeletonGrid_Loaded(object sender, RoutedEventArgs e)
        {
            OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize(SkeletonGrid);
        }

        private void SkeletonGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize(SkeletonGrid);
        }

        private sealed class SkeletonCardItem : INotifyPropertyChanged
        {
            private bool isActive;

            public event PropertyChangedEventHandler PropertyChanged;

            public bool IsActive
            {
                get => isActive;
                set
                {
                    if (isActive == value)
                        return;
                    isActive = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActive)));
                }
            }
        }
    }
}

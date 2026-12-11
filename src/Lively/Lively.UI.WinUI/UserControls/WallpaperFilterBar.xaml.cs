using CommunityToolkit.WinUI.Controls;
using Lively.Common.Services;
using Lively.UI.WinUI.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;

namespace Lively.UI.WinUI.UserControls
{
    public sealed partial class WallpaperFilterBar : UserControl
    {
        private const double WideLayoutMinWidth = 880;
        private const double WideSearchMinWidth = 240;

        public static readonly DependencyProperty SearchTextProperty =
            DependencyProperty.Register(nameof(SearchText), typeof(string), typeof(WallpaperFilterBar),
                new PropertyMetadata(string.Empty));

        public static readonly DependencyProperty HasActiveFiltersProperty =
            DependencyProperty.Register(nameof(HasActiveFilters), typeof(bool), typeof(WallpaperFilterBar),
                new PropertyMetadata(false));

        private bool isUpdatingTypeFilter;
        private bool isUpdatingSourceFilter;
        private bool hasSearchDraft;

        public WallpaperFilterBar()
        {
            InitializeComponent();
        }

        public event EventHandler<string> SearchSubmitted;
        public event EventHandler<int?> TypeFilterChanged;
        public event EventHandler<int?> SourceFilterChanged;
        public event EventHandler ClearFiltersRequested;
        public event EventHandler RefreshRequested;

        public string SearchText
        {
            get => (string)GetValue(SearchTextProperty);
            set => SetValue(SearchTextProperty, value);
        }

        public bool HasActiveFilters
        {
            get => (bool)GetValue(HasActiveFiltersProperty);
            set => SetValue(HasActiveFiltersProperty, value);
        }

        public void InitializeFilters(IResourceService resources, string initialSearchText = null)
        {
            isUpdatingTypeFilter = true;
            isUpdatingSourceFilter = true;
            SourceFilter.ItemsSource = OnlineWallpaperLayoutHelper.CreateSourceFilterOptions(resources);
            SourceFilter.SelectedIndex = 0;
            TypeFilter.SelectedIndex = 0;
            isUpdatingTypeFilter = false;
            isUpdatingSourceFilter = false;
            hasSearchDraft = !string.IsNullOrEmpty(initialSearchText);
        }

        public void ResetSelectionVisuals()
        {
            hasSearchDraft = false;
            isUpdatingTypeFilter = true;
            isUpdatingSourceFilter = true;
            TypeFilter.SelectedIndex = 0;
            SourceFilter.SelectedIndex = 0;
            isUpdatingTypeFilter = false;
            isUpdatingSourceFilter = false;
        }

        private void WallpaperFilterBar_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var isCompact = ActualWidth < WideLayoutMinWidth;
            var actionsRow = isCompact ? 1 : 0;
            if (Grid.GetRow(ToolbarActions) == actionsRow)
                return;

            var columnSpan = isCompact ? 2 : 1;
            Toolbar.RowSpacing = isCompact ? 8 : 0;
            SearchField.MinWidth = isCompact ? 0 : WideSearchMinWidth;
            Grid.SetColumnSpan(SearchField, columnSpan);
            Grid.SetRow(ToolbarActions, actionsRow);
            Grid.SetColumn(ToolbarActions, isCompact ? 0 : 1);
            Grid.SetColumnSpan(ToolbarActions, columnSpan);
            ToolbarActions.HorizontalAlignment = isCompact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        }

        private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
                return;
            var hasText = !string.IsNullOrEmpty(sender.Text);
            if (!hasText && hasSearchDraft)
                SearchSubmitted?.Invoke(this, string.Empty);
            hasSearchDraft = hasText;
        }

        private void SearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            hasSearchDraft = !string.IsNullOrEmpty(args.QueryText);
            SearchSubmitted?.Invoke(this, args.QueryText);
        }

        private void TypeFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isUpdatingTypeFilter || TypeFilter.SelectedItem is not SegmentedItem item)
                return;
            var value = item.Tag?.ToString();
            var type = value == "1" ? 1 : value == "2" ? 2 : (int?)null;
            TypeFilterChanged?.Invoke(this, type);
        }

        private void SourceFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isUpdatingSourceFilter || SourceFilter.SelectedItem is not OnlineWallpaperSourceOption option)
                return;
            SourceFilterChanged?.Invoke(this, option.SourceValue);
        }

        private void ClearFiltersButton_Click(object sender, RoutedEventArgs e)
        {
            ClearFiltersRequested?.Invoke(this, EventArgs.Empty);
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}

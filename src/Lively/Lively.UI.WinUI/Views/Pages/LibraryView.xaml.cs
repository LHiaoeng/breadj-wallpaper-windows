using Lively.Common.Extensions;
using Lively.Common.Services;
using Lively.Grpc.Client;
using Lively.Models;
using Lively.Models.Enums;
using Lively.UI.Shared.ViewModels;
using Lively.UI.WinUI.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Foundation.Collections;

namespace Lively.UI.WinUI.Views.Pages
{
    public sealed partial class LibraryView : Page
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private LibraryModel selectedTile;

        private readonly IResourceService i18n;
        private readonly IUserSettingsClient userSettings;
        private readonly IDesktopCoreClient desktopCore;
        private readonly LibraryViewModel libraryVm;
        private readonly IDialogService dialogService;
        private readonly IDisplayManagerClient displayManager;

        public LibraryView()
        {
            this.desktopCore = App.Services.GetRequiredService<IDesktopCoreClient>();
            this.libraryVm = App.Services.GetRequiredService<LibraryViewModel>();
            this.userSettings = App.Services.GetRequiredService<IUserSettingsClient>();
            this.dialogService = App.Services.GetRequiredService<IDialogService>();
            this.displayManager = App.Services.GetRequiredService<IDisplayManagerClient>();
            this.i18n = App.Services.GetRequiredService<IResourceService>();

            this.InitializeComponent();
            this.DataContext = libraryVm;
            EmptyLibraryPlaceholder.Title = i18n.GetString("LibraryEmptyTitle");
            EmptyLibraryPlaceholder.Description = i18n.GetString("LibraryEmptyDescription");
            NoSearchResultsPlaceholder.Title = i18n.GetString("LibrarySearchEmptyTitle");
            NoSearchResultsPlaceholder.Description = i18n.GetString("LibrarySearchEmptyDescription");
            Loaded += LibraryView_Loaded;
            Unloaded += LibraryView_Unloaded;
        }

        private void LibraryView_Loaded(object sender, RoutedEventArgs e)
        {
            libraryVm.LibraryItems.CollectionChanged -= LibraryItems_CollectionChanged;
            libraryVm.LibraryItems.CollectionChanged += LibraryItems_CollectionChanged;
            libraryVm.LibraryItemsFiltered.VectorChanged -= LibraryItemsFiltered_VectorChanged;
            libraryVm.LibraryItemsFiltered.VectorChanged += LibraryItemsFiltered_VectorChanged;
            UpdateEmptyStates();
        }

        private void LibraryView_Unloaded(object sender, RoutedEventArgs e)
        {
            libraryVm.LibraryItems.CollectionChanged -= LibraryItems_CollectionChanged;
            libraryVm.LibraryItemsFiltered.VectorChanged -= LibraryItemsFiltered_VectorChanged;
        }

        private void LibraryItems_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e) => UpdateEmptyStates();

        private void LibraryItemsFiltered_VectorChanged(IObservableVector<object> sender, IVectorChangedEventArgs @event) => UpdateEmptyStates();

        private void UpdateEmptyStates()
        {
            var hasLibraryItems = libraryVm.LibraryItems.Count > 0;
            var hasFilteredItems = libraryVm.LibraryItemsFiltered.Count > 0;
            EmptyLibraryPlaceholder.Visibility = !hasLibraryItems ? Visibility.Visible : Visibility.Collapsed;
            NoSearchResultsPlaceholder.Visibility = hasLibraryItems && !hasFilteredItems ? Visibility.Visible : Visibility.Collapsed;
        }

        private void AddWallpaperButton_Click(object sender, RoutedEventArgs e)
        {
            App.Services.GetRequiredService<MainViewModel>().OpenAddWallpaperCommand.Execute(null);
        }

        #region library

        private async void contextMenu_Click(object sender, RoutedEventArgs e)
        {
            if (selectedTile == null)
                return;

            var s = sender as MenuFlyoutItem;
            var obj = selectedTile;
            switch (s.Name)
            {
                case "previewWallpaper":
                    await desktopCore.PreviewWallpaper(obj.LivelyInfoFolderPath);
                    break;
                case "showOnDisk":
                    await libraryVm.WallpaperShowOnDisk(obj);
                    break;
                case "setWallpaper":
                    DisplayMonitor monitor;
                    if (userSettings.Settings.RememberSelectedScreen)
                        monitor = userSettings.Settings.SelectedDisplay;
                    else
                        monitor = displayManager.DisplayMonitors.Count == 1 || userSettings.Settings.WallpaperArrangement != WallpaperArrangement.per ?
                           displayManager.DisplayMonitors.FirstOrDefault(x => x.IsPrimary) : await dialogService.ShowDisplayChooseDialogAsync();
                    if (monitor is null)
                        return;

                    await desktopCore.SetWallpaper(obj, monitor);
                    break;
                case "exportWallpaper":
                    await dialogService.ShowShareWallpaperDialogAsync(obj);
                    break;
                case "deleteWallpaper":
                    if (await dialogService.ShowDeleteWallpaperDialogAsync(obj))
                        await libraryVm.WallpaperDelete(obj);
                    break;
                case "customiseWallpaper":
                    await dialogService.ShowCustomiseWallpaperDialogAsync(obj);
                    break;
                case "editWallpaper":
                    // Show and confirm project structure for wallpapers that can be outside wallpaper directory and contain multiple files.
                    if (obj.LivelyInfo.IsAbsolutePath
                        && obj.LivelyInfo.Type.IsDirectoryProject()
                        && !await dialogService.ShowWallpaperProjectDirectoryDialogAsync(Path.GetDirectoryName(obj.FilePath)))
                        return;

                    var success = await desktopCore.EditWallpaper(obj.LivelyInfoFolderPath);
                    if (success)
                    {
                        libraryVm.RemoveWallpaper(obj);
                        libraryVm.AddWallpaperFolder(obj.LivelyInfoFolderPath);
                    }
                    break;
                case "moreInformation":
                    await dialogService.ShowAboutWallpaperDialogAsync(obj);
                    break;
                case "reportWallpaper":
                    await dialogService.ShowReportWallpaperDialogAsync(obj);
                    break;
            }
        }

        private void GridView_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            try
            {
                var a = ((FrameworkElement)e.OriginalSource).DataContext;
                selectedTile = (LibraryModel)a;
                if (selectedTile.IsReadyToSet)
                {
                    var item = sender as GridView;
                    contextMenu.ShowAt(item, e.GetPosition(item));
                    customiseWallpaper.IsEnabled = selectedTile.LivelyPropertyPath != null;
                }
            }
            catch
            {
                selectedTile = null;
                customiseWallpaper.IsEnabled = false;
            }
        }

        private void LibraryGrid_Loaded(object sender, RoutedEventArgs e)
        {
            OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize(LibraryGrid);
        }

        private void LibraryGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize(LibraryGrid);
        }

        private void LibraryCard_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            SetCardHoverState(sender as FrameworkElement, true);
        }

        private void LibraryCard_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            SetCardHoverState(sender as FrameworkElement, false);
        }

        private static void SetCardHoverState(FrameworkElement cardRoot, bool isHovered)
        {
            if (cardRoot == null)
                return;

            var opacity = isHovered ? 1.0 : 0.0;
            if (cardRoot.FindName("HoverOverlay") is UIElement hoverOverlay)
                hoverOverlay.Opacity = opacity;
            if (cardRoot.FindName("HoverBorder") is UIElement hoverBorder)
                hoverBorder.Opacity = opacity;
        }

        private void MoreButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var anchor = sender as FrameworkElement ?? e.OriginalSource as FrameworkElement;
                selectedTile = (LibraryModel)anchor?.DataContext;
                if (selectedTile != null && selectedTile.IsReadyToSet)
                {
                    customiseWallpaper.IsEnabled = selectedTile.LivelyPropertyPath != null;
                    contextMenu.ShowAt(anchor, new Point(0, 0));
                }
            }
            catch
            {
                selectedTile = null;
                customiseWallpaper.IsEnabled = false;
            }
        }

        #endregion //library

        #region file drop

        private async void Page_Drop(object sender, DragEventArgs e)
        {
            this.AddFilePanel.Visibility = Visibility.Collapsed;

            if (e.DataView.Contains(StandardDataFormats.WebLink))
            {
                var uri = await e.DataView.GetWebLinkAsync();
                Logger.Info($"Dropped string {uri}");
                try
                {
                    await libraryVm.AddWallpaperLink(uri, true);
                }
                catch (Exception ie)
                {
                    await dialogService.ShowDialogAsync(ie.Message,
                        i18n.GetString("TextError"),
                        i18n.GetString("TextOk"));
                }
            }
            else if (e.DataView.Contains(StandardDataFormats.StorageItems))
            {
                var items = await e.DataView.GetStorageItemsAsync();
                if (items.Count == 1)
                {
                    var item = items[0].Path;
                    Logger.Info($"Dropped file {item}");
                    try
                    {
                        if (string.IsNullOrWhiteSpace(Path.GetExtension(item)))
                            return;
                    }
                    catch (ArgumentException)
                    {
                        Logger.Info($"Invalid character, skipping dropped file {item}");
                        return;
                    }

                    try
                    {
                        var creationType = await dialogService.ShowWallpaperCreateDialogAsync(item);
                        if (creationType is null)
                            return;

                        switch (creationType)
                        {
                            case WallpaperCreateType.none:
                                {
                                    await libraryVm.AddWallpaperFile(item, true);
                                }
                                break;
                            case WallpaperCreateType.depthmap:
                                {
                                    var result = await dialogService.ShowDepthWallpaperDialogAsync(item);
                                    if (result is not null)
                                        await desktopCore.SetWallpaper(result, userSettings.Settings.SelectedDisplay);
                                }
                                break;
                        }
                    }
                    catch (Exception ie)
                    {
                        await dialogService.ShowDialogAsync(ie.Message,
                            i18n.GetString("TextError"),
                            i18n.GetString("TextOk"));
                    }
                }
                else if (items.Count > 1)
                {
                    await App.Services.GetRequiredService<MainViewModel>().AddWallpapers(items.Select(x => x.Path).ToList());
                }
            }
        }

        private void Page_DragOver(object sender, DragEventArgs e)
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            if (e.DragUIOverride != null)
            {
                e.DragUIOverride.IsCaptionVisible = false;
                e.DragUIOverride.IsContentVisible = true;
            }
            this.AddFilePanel.Visibility = Visibility.Visible;
        }

        private void Page_DragLeave(object sender, DragEventArgs e)
        {
            this.AddFilePanel.Visibility = Visibility.Collapsed;
        }

        #endregion //file drop
    }
}

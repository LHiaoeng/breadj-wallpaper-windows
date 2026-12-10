using Lively.Common;
using Lively.Common.Services;
using Lively.Grpc.Client;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.OnlineWallpaper;
using Lively.UI.Shared.Services;
using Lively.UI.Shared.ViewModels;
using Newtonsoft.Json;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.Reflection;

namespace OnlineFavoritesState;

internal static class Program
{
    private const string Catalog = "/rest/wallpaper";
    private const string Favorites = "/client/v1/me/favorites";
    private const string Activity = "/client/v1/me/authorization/activity";

    private static void Main()
    {
        Environment.SetEnvironmentVariable(ClientApiEnvironment.EnvironmentVariableName, null);
        using var dispatcher = new TestContext();
        SynchronizationContext.SetSynchronizationContext(dispatcher);
        var checks = RunAsync();
        while (!checks.IsCompleted)
            dispatcher.RunNext();
        checks.GetAwaiter().GetResult();
    }

    private static async Task RunAsync()
    {
        await Check("online paging advances, retries the same page, preserves cards on refresh failure, and distinguishes empty/end/error", OnlinePagingAsync);
        await Check("rapid online search and filter changes ignore late pages and deduplicate remote IDs", OnlineQueryAsync);
        await Check("leaving Online Wallpapers cancels the page and discards its late response", OnlineLeaveAsync);
        await Check("favorites paging retries the same page, preserves cards on refresh failure, and drops a page after navigation", FavoritesPagingAsync);
        await Check("undo restores the original favorites order without a server write", UndoAsync);
        await Check("undo expiry submits DELETE and a failed DELETE restores the item with an error", DeleteAsync);
        await Check("guest sign-in resumes only the latest favorite and checks availability once", LatestIntentAsync);
        await Check("a guest favorite that becomes unavailable is never written", UnavailableIntentAsync);
        await Check("cancel and timeout discard the guest favorite before a later sign-in", CancelledIntentAsync);
        await Check("switch and logout discard late favorites, clear undo, and keep writes bound to their original account", SwitchAccountAsync);
        await Check("an account switch during activity confirmation prevents the old favorite write", SwitchDuringWriteAsync);
        await Check("automatic online paging does not confirm activity and active browsing is throttled", ViewportContinuationAsync);
        await Check("favorite, download and set actions confirm activity while automatic favorites refresh and status sync do not", ActiveUseAsync);
        await Check("redownload requires confirmation and shares one in-flight request across both pages", RedownloadAdmissionAsync);
    }

    private static async Task Check(string behavior, Func<Fixture, Task> scenario)
    {
        Console.WriteLine($"Checking: {behavior}");
        using var fixture = new Fixture();
        await scenario(fixture);
        fixture.Http.Verify();
        Console.WriteLine($"PASS: {behavior}");
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static bool HasIds(IEnumerable<OnlineWallpaperItem> items, params long[] ids) =>
        items.Select(item => item.Id).SequenceEqual(ids);

    private static async Task OnlinePagingAsync(Fixture f)
    {
        f.Online.OnNavigatedTo();
        var first = f.Http.HoldCatalog(1);
        var initial = f.Online.LoadInitialAsync();
        await first.Started;
        Expect(f.Online.ShowInitialLoading, "Expected initial loading.");
        first.Ok(CatalogPage(41, 1));
        await initial;

        await f.Http.Complete(f.Http.HoldCatalog(2), f.Online.LoadMoreAsync, CatalogPage(41, 2));
        Expect(f.Online.CanLoadMore && HasIds(f.Online.Wallpapers, 1, 2), "Page two should append.");
        await f.Http.Complete(f.Http.HoldCatalog(3), f.Online.LoadMoreAsync, status: HttpStatusCode.ServiceUnavailable);
        Expect(f.Online.CanRetry && f.Online.HasPageErrorBanner && !f.Online.ShowEmptyState &&
            f.Online.EndOfListMessage == null && HasIds(f.Online.Wallpapers, 1, 2), "Page failure should preserve cards and show the retry state.");
        await f.Http.Complete(f.Http.HoldCatalog(3), f.Online.RetryLoadingAsync, CatalogPage(41));
        Expect(!f.Online.CanLoadMore && !f.Online.ShowEmptyState && f.Online.EndOfListMessage != null &&
            HasIds(f.Online.Wallpapers, 1, 2), "An empty continuation should end the existing list.");

        await f.Http.Complete(f.Http.HoldCatalog(1), f.Online.RefreshAsync, status: HttpStatusCode.ServiceUnavailable);
        Expect(f.Online.HasPageErrorBanner && HasIds(f.Online.Wallpapers, 1, 2), "Failed refresh should preserve the existing list.");
        await f.Http.Complete(f.Http.HoldCatalog(1), f.Online.RetryLoadingAsync, CatalogPage(0));
        Expect(f.Online.ShowEmptyState && !f.Online.HasPageErrorBanner &&
            f.Online.EndOfListMessage == null && HasIds(f.Online.Wallpapers), "An empty first page should show the empty state.");
    }

    private static async Task OnlineQueryAsync(Fixture f)
    {
        f.Online.OnNavigatedTo();
        await f.Http.Complete(f.Http.HoldCatalog(1), f.Online.LoadInitialAsync, CatalogPage(21, 1));

        var oldPage = f.Http.HoldCatalog(2);
        var paging = f.Online.LoadMoreAsync();
        await oldPage.Started;
        var search = f.Http.HoldCatalog(1, "&title=blue%20sky");
        var searching = f.Online.SubmitSearchAsync(" blue sky ");
        await search.Started;
        await f.Http.Complete(f.Http.HoldCatalog(1, "&title=blue%20sky&type=2"),
            () => f.Online.SetTypeFilterAsync(2), CatalogPage(21, 3, 3));
        search.Ok(CatalogPage(0));
        oldPage.Ok(CatalogPage(21, 99));
        await Task.WhenAll(searching, paging);
        Expect(f.Online.CanLoadMore && HasIds(f.Online.Wallpapers, 3), "Late requests must not overwrite the current query.");

        await f.Http.Complete(f.Http.HoldCatalog(2, "&title=blue%20sky&type=2"),
            f.Online.LoadMoreAsync, CatalogPage(21, 3, 4));
        Expect(HasIds(f.Online.Wallpapers, 3, 4), "Remote IDs must be unique across pages.");
    }

    private static async Task OnlineLeaveAsync(Fixture f)
    {
        f.Online.OnNavigatedTo();
        var late = f.Http.HoldCatalog(1);
        var loading = f.Online.LoadInitialAsync();
        await late.Started;
        f.Online.OnNavigatedFrom();
        Expect(late.Cancellation.IsCancellationRequested, "Leaving should cancel the online request.");
        late.Ok(CatalogPage(1, 1));
        await loading;
        Expect(!f.Online.IsLoading && HasIds(f.Online.Wallpapers), "Late response should not change the departed page.");
        f.Online.OnNavigatedTo();
        await f.Http.Complete(f.Http.HoldCatalog(1), f.Online.LoadInitialAsync, CatalogPage(1, 2));
        Expect(HasIds(f.Online.Wallpapers, 2), "Returning should allow an initial load.");
    }

    private static async Task FavoritesPagingAsync(Fixture f)
    {
        await f.SignInAsync("first");
        f.Saved.OnNavigatedTo();
        await f.Http.Complete(f.Http.HoldFavorites(1), f.Saved.LoadInitialAsync, FavoritePage(41, 1));
        await f.Http.Complete(f.Http.HoldFavorites(2), () => f.Saved.LoadMoreCommand.ExecuteAsync(null), FavoritePage(41, 2));
        await f.Http.Complete(f.Http.HoldFavorites(3), () => f.Saved.LoadMoreCommand.ExecuteAsync(null),
            status: HttpStatusCode.ServiceUnavailable);
        Expect(f.Saved.CanRetry && HasIds(f.Saved.FilteredFavorites, 1, 2), "Failed favorites continuation should preserve cards.");
        await f.Http.Complete(f.Http.HoldFavorites(3), () => f.Saved.RetryLoadingCommand.ExecuteAsync(null), FavoritePage(41));
        Expect(f.Saved.EndOfListMessage != null && HasIds(f.Saved.FilteredFavorites, 1, 2), "Favorites retry should end the existing list.");
        await f.Http.Complete(f.Http.HoldFavorites(1), f.Saved.RefreshAsync, status: HttpStatusCode.ServiceUnavailable);
        Expect(f.Saved.HasPageErrorBanner && HasIds(f.Saved.FilteredFavorites, 1, 2), "Failed favorites refresh should preserve cards.");

        var late = f.Http.HoldFavorites(1);
        var refreshing = f.Saved.RefreshFromBackgroundAsync();
        await late.Started;
        f.Saved.OnNavigatedFrom();
        Expect(late.Cancellation.IsCancellationRequested, "Leaving should cancel the favorites page.");
        late.Ok(FavoritePage(1, 99));
        await refreshing;
        Expect(!f.Saved.IsLoading && HasIds(f.Saved.FilteredFavorites, 1, 2), "Departed page should discard the late refresh.");
    }

    private static async Task UndoAsync(Fixture f)
    {
        await f.OpenFavoritesAsync();
        var original = f.Saved.Favorites[1];
        var activity = f.Http.Count(HttpMethod.Post, Activity);
        await f.Saved.RemoveFavoriteAsync(original);
        Expect(f.Saved.CanUndoRemoval && HasIds(f.Saved.FilteredFavorites, 3, 1), "Removal should be optimistic.");
        f.Clock.Advance(TimeSpan.FromSeconds(4));
        Expect(f.Http.Count(HttpMethod.Delete, Favorites + "/2") == 0, "DELETE was sent during the undo window.");
        f.Saved.UndoRemovalCommand.Execute(null);
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Expect(!f.Saved.CanUndoRemoval && HasIds(f.Saved.FilteredFavorites, 3, 2, 1) &&
            f.Http.Count(HttpMethod.Delete, Favorites + "/2") == 0 &&
            f.Http.Count(HttpMethod.Put, Favorites + "/2") == 0 &&
            f.Http.Count(HttpMethod.Post, Activity) == activity, "Undo should keep the original position and server timestamp without writing.");
    }

    private static async Task DeleteAsync(Fixture f)
    {
        await f.OpenFavoritesAsync();
        await f.Saved.RemoveFavoriteAsync(f.Saved.Favorites[1]);
        f.Clock.Advance(TimeSpan.FromSeconds(4));
        Expect(f.Saved.CanUndoRemoval, "Undo should still be available before expiry.");
        var delete = f.Http.Hold(HttpMethod.Delete, Favorites + "/2");
        var error = WhenChanged(f.Saved, () => f.Saved.ActionNoticeSeverity == "Error" && f.Saved.HasActionNotice);
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        await delete.Started;
        Expect(delete.Bearer == "first" && !f.Saved.CanUndoRemoval, "Expiry should submit DELETE using the original account.");
        delete.Reply(HttpStatusCode.ServiceUnavailable);
        await error;
        Expect(HasIds(f.Saved.FilteredFavorites, 3, 2, 1), "Failed DELETE must restore the original position.");

        await f.Saved.RemoveFavoriteAsync(f.Saved.Favorites[1]);
        delete = f.Http.Hold(HttpMethod.Delete, Favorites + "/2");
        var published = new TaskCompletionSource();
        f.Account.FavoriteChanged += (_, id, record) =>
        {
            if (id == 2 && record == null)
                published.TrySetResult();
        };
        f.Clock.Advance(TimeSpan.FromSeconds(5));
        await delete.Started;
        delete.Ok();
        await published.Task;
        Expect(!f.Saved.CanUndoRemoval && HasIds(f.Saved.FilteredFavorites, 3, 1), "Successful DELETE must keep the item removed.");
    }

    private static async Task LatestIntentAsync(Fixture f)
    {
        var first = f.Item(1);
        var latest = f.Item(2);
        await f.Online.ToggleFavoriteAsync(first);
        var pending = f.LoginView.SignInCommand.ExecuteAsync(null);
        await f.Browser.Started;
        await f.Online.ToggleFavoriteAsync(latest);
        var detail = f.Http.Hold(HttpMethod.Get, Catalog + "/2");
        var write = f.Http.Hold(HttpMethod.Put, Favorites + "/2");
        f.CompleteBrowser("first");
        await detail.Started;
        Expect(!f.LoginView.HasPendingFavorite && f.Http.Count(HttpMethod.Put, Favorites + "/2") == 0,
            "Resume should wait for its availability check.");
        detail.Ok(Record(2));
        await write.Started;
        Expect(write.Bearer == "first", "Resumed write should use the new authorization.");
        write.Ok();
        await pending;
        Expect(f.LoginView.StatusSeverity == "Success" && f.Http.Count(HttpMethod.Get, Catalog + "/2") == 1 &&
            f.Http.Count(HttpMethod.Get, Catalog + "/1") == 0 && f.Http.Count(HttpMethod.Put, Favorites + "/1") == 0,
            "Only the latest intent should be checked and written.");
    }

    private static async Task UnavailableIntentAsync(Fixture f)
    {
        await f.Online.ToggleFavoriteAsync(f.Item(1));
        var detail = f.Http.Hold(HttpMethod.Get, Catalog + "/1");
        var signIn = f.SignInAsync("first");
        await detail.Started;
        detail.Reply(HttpStatusCode.NotFound);
        await signIn;
        Expect(f.LoginView.StatusSeverity == "Warning" && !f.LoginView.HasPendingFavorite &&
            f.Http.Count(HttpMethod.Put, Favorites + "/1") == 0, "An unavailable favorite should not be saved.");
    }

    private static async Task CancelledIntentAsync(Fixture f)
    {
        await f.Online.ToggleFavoriteAsync(f.Item(1));
        var signIn = f.LoginView.SignInCommand.ExecuteAsync(null);
        await f.Browser.Started;
        f.LoginView.CancelSignInCommand.Execute(null);
        await signIn;
        Expect(!f.LoginView.HasPendingFavorite && f.LoginView.IsSignInRetryAvailable, "Cancel must clear the intent.");

        await f.Online.ToggleFavoriteAsync(f.Item(2));
        f.Browser = new BrowserCallback();
        signIn = f.LoginView.RetryCommand.ExecuteAsync(null);
        await f.Browser.Started;
        f.Browser.Timeout();
        await signIn;
        Expect(!f.LoginView.HasPendingFavorite && f.LoginView.IsSignInRetryAvailable, "Timeout must clear the intent.");

        await f.SignInAsync("first");
        Expect(f.LoginView.IsSignedIn && f.Http.Count(HttpMethod.Get, Catalog + "/1") == 0 &&
            f.Http.Count(HttpMethod.Get, Catalog + "/2") == 0, "A later login must not recheck either abandoned intent.");
    }

    private static async Task SwitchAccountAsync(Fixture f)
    {
        await f.OpenFavoritesAsync();
        await f.Saved.RemoveFavoriteAsync(f.Saved.Favorites[1]);
        var late = f.Http.HoldFavorites(1);
        var refreshing = f.Saved.RefreshFromBackgroundAsync();
        await late.Started;
        var activity = f.Http.Count(HttpMethod.Post, Activity);
        f.Http.DefaultFavorites = new { total = 1, records = new[] { FavoriteRecord(9, available: false) } };
        await f.SignInAsync("second");
        Expect(f.Account.Username == "second" && !f.Saved.CanUndoRemoval && HasIds(f.Saved.FilteredFavorites, 9) &&
            !f.Saved.HasActionNotice, "Account change should load the new favorites and clear the old undo action.");
        Expect(f.Http.Count(HttpMethod.Post, Activity) == activity, "Automatic refresh after an account change must not confirm activity.");
        f.Clock.Advance(TimeSpan.FromSeconds(5));
        late.Ok(FavoritePage(1, 99));
        await refreshing;
        Expect(HasIds(f.Saved.FilteredFavorites, 9) && f.Http.Count(HttpMethod.Delete, Favorites + "/2") == 0,
            "The old account's page and pending DELETE must be discarded.");

        var unavailable = f.Saved.Favorites.Single();
        Expect(unavailable.IsUnavailable, "The new account should receive an unavailable favorite.");
        await f.Saved.RemoveFavoriteAsync(unavailable);
        Expect(HasIds(f.Saved.FilteredFavorites, 9) && f.Http.Count(HttpMethod.Delete, Favorites + "/9") == 0,
            "Declining confirmation should leave the unavailable favorite in place.");
        f.ConfirmRemoval = true;
        var remove = f.Http.Hold(HttpMethod.Delete, Favorites + "/9");
        var removing = f.Saved.RemoveFavoriteAsync(unavailable);
        await remove.Started;
        var oldPage = f.Http.HoldFavorites(1);
        var logoutRefresh = f.Saved.RefreshFromBackgroundAsync();
        await oldPage.Started;
        await f.LoginView.SignOutCommand.ExecuteAsync(null);
        oldPage.Ok(FavoritePage(1, 9));
        remove.Reply(HttpStatusCode.ServiceUnavailable);
        await Task.WhenAll(logoutRefresh, removing);
        Expect(remove.Bearer == "second" && f.Saved.ShowAccountAction && HasIds(f.Saved.FilteredFavorites) &&
            !f.Saved.HasActionNotice && !f.Saved.HasLoadError, "Logged-out view must discard late private data and delete errors.");
    }

    private static async Task SwitchDuringWriteAsync(Fixture f)
    {
        await f.SignInAsync("first");
        var activity = f.Http.Hold(HttpMethod.Post, Activity);
        var item = f.Item(1);
        var toggling = f.Online.ToggleFavoriteAsync(item);
        await activity.Started;
        await f.SignInAsync("second");
        activity.Ok();
        await toggling;
        Expect(activity.Bearer == "first" && !item.IsFavorite && f.Http.Count(HttpMethod.Put, Favorites + "/1") == 0 &&
            string.IsNullOrEmpty(f.Online.ActionNoticeText), "An old-account action must not write under either account after the switch.");
    }

    private static async Task ActiveUseAsync(Fixture f)
    {
        f.Online.OnNavigatedTo();
        await f.Http.Complete(f.Http.HoldCatalog(1), f.Online.LoadInitialAsync, CatalogPage(2, 1, 5));
        f.Online.OnNavigatedFrom();
        await f.OpenFavoritesAsync();
        f.Online.OnNavigatedTo();
        var activity = f.Http.Count(HttpMethod.Post, Activity);
        await f.Http.Complete(f.Http.HoldFavorites(1), f.Saved.RefreshFromBackgroundAsync, FavoritePage(1, 1));
        await f.Http.Complete(f.Http.Hold(HttpMethod.Post, Favorites + "/status"),
            f.Online.RefreshFavoriteStatusesAsync, new { favoriteWallpaperIds = new[] { 5 } });
        Expect(f.Http.Count(HttpMethod.Post, Activity) == activity && f.Online.Wallpapers[1].IsFavorite,
            "Automatic favorites synchronization should apply statuses without confirming activity.");

        var favorite = f.Http.Hold(HttpMethod.Put, Favorites + "/1");
        var adding = f.Online.ToggleFavoriteAsync(f.Online.Wallpapers[0]);
        await favorite.Started;
        Expect(f.Http.Count(HttpMethod.Post, Activity) == ++activity && favorite.Bearer == "first",
            "The user favorite should confirm activity.");
        favorite.Ok();
        await adding;
        var detail = f.Http.Hold(HttpMethod.Get, Catalog + "/2");
        var download = f.Online.DownloadCommand.ExecuteAsync(f.Item(2));
        await detail.Started;
        Expect(f.Http.Count(HttpMethod.Post, Activity) == ++activity, "The download command should confirm activity before checking availability.");
        detail.Reply(HttpStatusCode.NotFound);
        await download;
        var downloaded = f.Item(3);
        downloaded.SetDownloadedWallpaper(new LibraryModel { Title = "Downloaded" });
        await f.Online.SetDownloadedWallpaperAsync(downloaded);
        Expect(f.Http.Count(HttpMethod.Post, Activity) == ++activity && f.Desktop.SetCount == 1 &&
            f.Online.ActionNoticeSeverity == "Success", "The set command should confirm activity and reach the desktop client.");
    }

    private static async Task ViewportContinuationAsync(Fixture f)
    {
        await f.SignInAsync("first");
        f.Online.OnNavigatedTo();
        await f.Http.Complete(f.Http.HoldCatalog(1), f.Online.LoadInitialAsync, CatalogPage(21, 1));
        var activity = f.Http.Count(HttpMethod.Post, Activity);
        var second = f.Http.HoldCatalog(2);
        var loading = f.Online.LoadMoreAsync();
        await second.Started;
        await f.Online.LoadMoreAsync();
        Expect(f.Http.Count(HttpMethod.Post, Activity) == activity, "Automatic first-screen fill must not confirm activity.");
        Expect(f.Http.Count(HttpMethod.Get, Catalog + "/page?page=2&size=20") == 1,
            "Overlapping viewport checks should share one request.");
        second.Ok(CatalogPage(21, 2));
        await loading;
        Expect(HasIds(f.Online.Wallpapers, 1, 2) && !f.Online.CanLoadMore, "Viewport continuation should append and stop at the end.");

        await f.Online.ConfirmBrowsingActivityAsync();
        await f.Online.ConfirmBrowsingActivityAsync();
        Expect(f.Http.Count(HttpMethod.Post, Activity) == activity + 1,
            "Repeated input while browsing should confirm activity once, even at the end of the list.");
        f.Online.OnNavigatedFrom();
        await f.SignInAsync("second");
        await f.Online.ConfirmBrowsingActivityAsync();
        Expect(f.Http.Count(HttpMethod.Post, Activity) == activity + 1, "An inactive page must not confirm browsing activity.");
    }

    private static async Task RedownloadAdmissionAsync(Fixture f)
    {
        var record = Record(8);
        record.Type = 2;
        record.Url = "https://example.test/clip.mp4";
        var online = f.Item(8);
        var favorite = f.Item(8);
        var installed = new LibraryModel { Title = "Downloaded" };
        foreach (var item in new[] { online, favorite })
        {
            item.ApplyDetails(record);
            item.SetDownloadedWallpaper(installed);
        }

        var path = Catalog + "/8";
        await f.Online.RedownloadAsync(online);
        Expect(f.Http.Count(HttpMethod.Get, path) == 0, "Declining redownload must leave the installed wallpaper alone.");

        f.ConfirmRemoval = true;
        f.Online.OnNavigatedTo();
        var detail = f.Http.Hold(HttpMethod.Get, path);
        var downloading = f.Online.RedownloadAsync(online);
        await detail.Started;
        f.Online.OnNavigatedFrom();
        await f.Saved.RedownloadItemAsync(favorite);
        Expect(f.Http.Count(HttpMethod.Get, path) == 1, "The favorites card must wait for the same ID to finish cancellation.");
        detail.Reply(HttpStatusCode.NotFound);
        await downloading;
        Expect(online.DownloadedWallpaper == installed && favorite.DownloadedWallpaper == installed,
            "Cancelling a redownload must preserve the installed version.");
    }

    private static Task WhenChanged(INotifyPropertyChanged source, Func<bool> condition)
    {
        var completion = new TaskCompletionSource();
        source.PropertyChanged += OnChanged;
        OnChanged(source, null);
        return completion.Task;

        void OnChanged(object sender, PropertyChangedEventArgs args)
        {
            if (condition())
            {
                source.PropertyChanged -= OnChanged;
                completion.TrySetResult();
            }
        }
    }

    private static WallpaperCatalogRecord Record(long id) => new() { Id = id, Title = $"Wallpaper {id}", Type = 1 };

    private static object CatalogPage(int total, params long[] ids) => new { total, records = ids.Select(Record) };

    private static object FavoritePage(int total, params long[] ids) => new
    {
        total,
        records = ids.Select(id => FavoriteRecord(id))
    };

    private static WallpaperFavoriteRecord FavoriteRecord(long id, bool available = true) => new()
    {
        Id = id,
        FavoriteId = id + 100,
        FavoriteTime = $"2026-01-01T00:00:{id % 60:00}Z",
        Available = available,
        Wallpaper = available ? Record(id) : null,
        Title = $"Wallpaper {id}"
    };

    private sealed class Fixture : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("online-favorites-state-");

        public Fixture()
        {
            var environment = ClientApiEnvironment.Create();
            Account = new ClientAccountService(Http, environment, directory.FullName,
                (_, _, _, token) => Browser.WaitAsync(token));
            var resources = new Resources();
            var dispatcher = new InlineDispatcher();
            var catalog = new WallpaperCatalogService(Http, environment);
            LoginView = new ClientAccountViewModel(Account, catalog, resources);
            var settings = new SettingsModel
            {
                WallpaperDir = directory.FullName,
                RememberSelectedScreen = true,
                SelectedDisplay = new DisplayMonitor { DeviceId = "test-display" }
            };
            Directory.CreateDirectory(Path.Combine(directory.FullName, Constants.CommonPartialPaths.WallpaperInstallDir));
            Directory.CreateDirectory(Path.Combine(directory.FullName, Constants.CommonPartialPaths.WallpaperInstallTempDir));
            var userSettings = InterfaceStub.Create<IUserSettingsClient>((method, _) => method.Name switch
            {
                "get_Settings" => settings,
                _ => throw new NotSupportedException(method.Name)
            });
            var library = new LibraryViewModel(null, Desktop.Client, null, userSettings, null, dispatcher, resources, null, null, null, Account);
            var navigator = new Navigator();
            var downloader = InterfaceStub.Create<IDownloadService>((method, _) => throw new NotSupportedException(method.Name));
            var dialogs = InterfaceStub.Create<IDialogService>((method, _) => method.Name switch
            {
                nameof(IDialogService.ShowConfirmationDialogAsync) => Task.FromResult(ConfirmRemoval),
                _ => throw new NotSupportedException(method.Name)
            });
            Online = new OnlineWallpaperViewModel(catalog, Account, LoginView, navigator, resources, downloader, dialogs, library, Desktop.Client, dispatcher);
            Saved = new FavoritesViewModel(Account, navigator, resources, dialogs, library, Online, Desktop.Client, dispatcher, Clock);
        }

        public ScriptedHttp Http { get; } = new();
        public BrowserCallback Browser { get; set; } = new();
        public ManualClock Clock { get; } = new();
        public TestDesktop Desktop { get; } = new();
        public ClientAccountService Account { get; }
        public ClientAccountViewModel LoginView { get; }
        public OnlineWallpaperViewModel Online { get; }
        public FavoritesViewModel Saved { get; }
        public bool ConfirmRemoval { get; set; }

        public OnlineWallpaperItem Item(long id) => new(id, Record(id), new Resources());

        public async Task SignInAsync(string account)
        {
            Browser = new BrowserCallback();
            var signIn = LoginView.SignInCommand.ExecuteAsync(null);
            await Browser.Started;
            CompleteBrowser(account);
            await signIn;
            Expect(LoginView.Username == account, $"Expected a signed-in session for {account}.");
        }

        public void CompleteBrowser(string account)
        {
            Http.NextAccount = account;
            Browser.Complete();
        }

        public async Task OpenFavoritesAsync()
        {
            await SignInAsync("first");
            Saved.OnNavigatedTo();
            await Http.Complete(Http.HoldFavorites(1), Saved.LoadInitialAsync, FavoritePage(3, 3, 2, 1));
            Expect(HasIds(Saved.FilteredFavorites, 3, 2, 1), "Expected the initial favorites in server order.");
        }

        public void Dispose()
        {
            Online.OnNavigatedFrom();
            Saved.OnNavigatedFrom();
            Http.Dispose();
            directory.Delete(recursive: true);
        }
    }

    private sealed class ScriptedHttp : HttpMessageHandler, IHttpClientFactory
    {
        private readonly List<PendingResponse> pending = new();
        private readonly List<(HttpMethod Method, string Path)> requests = new();
        private readonly List<string> unexpected = new();

        public object DefaultFavorites { get; set; }
        public string NextAccount { get; set; }
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        public PendingResponse HoldCatalog(int page, string filters = "") =>
            Hold(HttpMethod.Get, $"{Catalog}/page?page={page}&size=20{filters}");

        public PendingResponse HoldFavorites(int page) => Hold(HttpMethod.Get, $"{Favorites}?page={page}&size=20");

        public PendingResponse Hold(HttpMethod method, string path)
        {
            var response = new PendingResponse(method, path);
            pending.Add(response);
            return response;
        }

        public async Task Complete(PendingResponse response, Func<Task> start, object data = null, HttpStatusCode status = HttpStatusCode.OK)
        {
            var operation = start();
            await Task.WhenAny(operation, response.Started);
            Expect(response.Started.IsCompleted, $"Operation finished without {response.Method} {response.Path}.");
            response.Reply(status, data);
            await operation;
        }

        public int Count(HttpMethod method, string path) => requests.Count(request => request == (method, path));

        public void Verify()
        {
            Expect(pending.Count == 0, "Unrequested responses: " + string.Join(", ", pending.Select(response => response.Path)));
            Expect(unexpected.Count == 0, "Unexpected requests: " + string.Join(", ", unexpected));
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri.PathAndQuery;
            var method = request.Method;
            var bearer = request.Headers.Authorization?.Parameter;
            requests.Add((method, path));
            var held = pending.Find(response => response.Method == method && response.Path == path);
            if (held != null)
            {
                pending.Remove(held);
                return held.Start(bearer, cancellationToken);
            }

            var response = (method.Method, path) switch
            {
                ("POST", "/oauth2/token") when NextAccount != null => Json(HttpStatusCode.OK,
                    new { access_token = NextAccount, refresh_token = NextAccount + "-refresh" }),
                ("POST", "/oauth2/revoke") => new HttpResponseMessage(HttpStatusCode.OK),
                ("GET", "/client/v1/me/account") when bearer != null => Success(new { username = bearer, passwordChangeRequired = false }),
                ("POST", Activity) when bearer != null => Success(null),
                ("POST", Favorites + "/status") when bearer != null => Success(new { favoriteWallpaperIds = Array.Empty<long>() }),
                ("GET", Favorites + "?page=1&size=20") when DefaultFavorites != null && bearer == NextAccount => Success(DefaultFavorites),
                _ => null
            };
            if (response == null)
            {
                unexpected.Add($"{method} {path}");
                throw new InvalidOperationException($"Unexpected HTTP request {method} {path}.");
            }

            return Task.FromResult(response);
        }

        private static HttpResponseMessage Success(object data) => Json(HttpStatusCode.OK, new { code = 200, data });

        private static HttpResponseMessage Json(HttpStatusCode status, object body) => new(status)
        {
            Content = new StringContent(JsonConvert.SerializeObject(body), System.Text.Encoding.UTF8, "application/json")
        };

        public sealed class PendingResponse(HttpMethod method, string path)
        {
            private readonly TaskCompletionSource started = new();
            private readonly TaskCompletionSource<HttpResponseMessage> response = new();

            public HttpMethod Method => method;
            public string Path => path;
            public Task Started => started.Task;
            public string Bearer { get; private set; }
            public CancellationToken Cancellation { get; private set; }

            public Task<HttpResponseMessage> Start(string bearer, CancellationToken cancellation)
            {
                Bearer = bearer;
                Cancellation = cancellation;
                started.SetResult();
                // Keep it pending after cancellation so an old server response can arrive last.
                return response.Task;
            }

            public void Ok(object data = null) => Reply(HttpStatusCode.OK, data);

            public void Reply(HttpStatusCode status, object data = null) =>
                response.SetResult(status == HttpStatusCode.OK ? Success(data) : new HttpResponseMessage(status));
        }
    }

    private sealed class BrowserCallback
    {
        private readonly TaskCompletionSource started = new();
        private readonly TaskCompletionSource<(string, Uri)> result = new();
        public Task Started => started.Task;

        public Task<(string, Uri)> WaitAsync(CancellationToken token)
        {
            started.SetResult();
            return result.Task.WaitAsync(token);
        }

        public void Complete() => result.SetResult(("fake-code", new Uri("http://127.0.0.1:1/oauth/callback")));
        public void Timeout() => result.SetException(new TimeoutException());
    }

    private sealed class ManualClock : TimeProvider
    {
        private readonly List<ManualTimer> timers = new();
        private TimeSpan elapsed;

        public override ITimer CreateTimer(TimerCallback callback, object state, TimeSpan dueTime, TimeSpan period)
        {
            Expect(period == Timeout.InfiniteTimeSpan, "The undo clock expects a one-shot timer.");
            var timer = new ManualTimer(callback, state, elapsed + dueTime);
            timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan duration)
        {
            elapsed += duration;
            foreach (var timer in timers.ToArray())
            {
                if (!timer.Disposed && timer.Due <= elapsed)
                    timer.Fire();
            }
        }

        private sealed class ManualTimer(TimerCallback callback, object state, TimeSpan due) : ITimer
        {
            public TimeSpan Due => due;
            public bool Disposed { get; private set; }

            public void Fire()
            {
                Dispose();
                callback(state);
            }

            public void Dispose() => Disposed = true;

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }

            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();
        }
    }

    private sealed class TestContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<Action> queue = new();

        public override void Post(SendOrPostCallback callback, object state) => queue.Add(() => callback(state));

        public void RunNext()
        {
            if (!queue.TryTake(out var run, TimeSpan.FromSeconds(10)))
                throw new TimeoutException("The self-check is waiting for an unexpected request or state transition.");
            run();
        }

        public void Dispose() => queue.Dispose();
    }

    private sealed class InlineDispatcher : IDispatcherService
    {
        public bool TryEnqueue(Action action)
        {
            action();
            return true;
        }
    }

    private sealed class Resources : IResourceService
    {
        public event EventHandler<string> CultureChanged { add { } remove { } }

        public string GetString(string resource) => resource;
        public string GetString(WallpaperType type) => type.ToString();
        public void SetCulture(string name) => throw new NotSupportedException();
        public void SetSystemDefaultCulture() => throw new NotSupportedException();
    }

    private sealed class Navigator : IMainNavigator
    {
        public event EventHandler AccountRequested;
        public event EventHandler<ContentPageType> ContentPageChanged { add { } remove { } }
        public object RootFrame { get; set; }
        public object Frame { get; set; }
        public ContentPageType? CurrentPage => null;

        public void OpenAccount() => AccountRequested?.Invoke(this, EventArgs.Empty);
        public void NavigateTo(ContentPageType contentPage, object navArgs = null) => throw new NotSupportedException();
        public void Reload() => throw new NotSupportedException();
    }

    private sealed class TestDesktop
    {
        public TestDesktop()
        {
            Client = InterfaceStub.Create<IDesktopCoreClient>((method, _) => method.Name switch
            {
                "get_Wallpapers" => Wallpapers,
                "add_WallpaperChanged" or "remove_WallpaperChanged" => null,
                nameof(IDesktopCoreClient.SetWallpaperAndVerifyAsync) => SetWallpaper(),
                _ => throw new NotSupportedException(method.Name)
            });
        }

        public IDesktopCoreClient Client { get; }
        public int SetCount { get; private set; }
        private ReadOnlyCollection<WallpaperData> Wallpapers { get; } = Array.AsReadOnly(Array.Empty<WallpaperData>());

        private Task<bool> SetWallpaper()
        {
            SetCount++;
            return Task.FromResult(true);
        }
    }
}

public class InterfaceStub : DispatchProxy
{
    private Func<MethodInfo, object[], object> invoke;

    public static T Create<T>(Func<MethodInfo, object[], object> invoke) where T : class
    {
        var result = Create<T, InterfaceStub>();
        ((InterfaceStub)(object)result).invoke = invoke;
        return result;
    }

    protected override object Invoke(MethodInfo targetMethod, object[] args) => invoke(targetMethod, args);
}

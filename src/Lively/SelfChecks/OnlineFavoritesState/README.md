# Online Wallpapers and My Favorites state self-check

Run from the repository root on Windows with the .NET 9 runtime and an SDK that supports the project's target framework.

```powershell
dotnet run --project src/Lively/SelfChecks/OnlineFavoritesState/OnlineFavoritesState.SelfCheck.csproj
```

Each scenario prints `PASS: <behavior>`. An assertion or a stalled scenario exits nonzero. As with OnlineWallpaperReplacement, the console project runs independently of the solution.

The check links the shared view models and uses the real HTTP-backed catalog and account services. A scripted HTTP handler holds responses until the scenario releases them, even after cancellation. A single-threaded synchronization context runs view model continuations, and the dispatcher executes callbacks inline. Temporary credentials use a fresh directory per scenario. An internal browser callback seam supplies a synthetic authorization code, and a manual clock advances the five-second undo window.

## Covered from Issues #15 and #19

- Online and favorites paging, retrying the same failed page, preserving cards when refresh fails, ending on an empty continuation, and discarding responses after navigation. Online results distinguish empty, exhausted, and failed lists. Rapid search and filter changes discard superseded responses and deduplicate remote IDs within and across pages.
- Undo restores the previous position without issuing PUT or DELETE, preserving the server-side favorite timestamp. Expiry sends DELETE, successful deletion keeps the card removed, and failure restores it with an error. Unavailable favorites require confirmation.
- Guest sign-in resumes only the latest intent, rechecks availability once, and skips the write if the wallpaper is unavailable. Cancel and timeout both discard pending intent.
- Account changes clear private cards and pending undo. Late reads and DELETE failures cannot repopulate the logged-out view. A favorite paused during activity confirmation cannot write after a switch to a different account.
- User-initiated browsing, favorite, download and set actions send activity confirmation. Repeated browsing input is throttled. Favorites background refresh, account-change refresh, online favorite status synchronization and automatic online paging leave activity untouched.
- Redownload requires confirmation and blocks a duplicate request for the same wallpaper from the favorites card until the original request finishes cancellation.

## Outside the console boundary

- Viewport measurement, automatic first-screen fill triggers, visual states and login flyout behavior need WinUI. The console exercises the same continuation method the viewport calls.
- Browser launch, loopback callback validation and the elapsed browser login timeout need a browser integration check. The console supplies the callback outcome to exercise success, cancellation and timeout handling.
- Live backend timestamp storage and session expiry require server verification. The console checks request behavior and authorization headers. Process shutdown with undo pending requires a running application.
- File download, media import and actual wallpaper playback require real media and the desktop core. The download activity check stops at an unavailable catalog response, and the set check uses a desktop client fake.

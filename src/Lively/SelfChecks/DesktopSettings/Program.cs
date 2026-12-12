using Lively.Common.Helpers;
using Lively.Helpers;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

Console.WriteLine($"Windows {Environment.OSVersion.Version}");
Check(TaskbarThemeUtil.IsSupported(new Version(10, 0, 22621, 1342)), "Earlier revision supports taskbar themes");
Check(!TaskbarThemeUtil.IsSupported(new Version(10, 0, 22621, 1343)), "First unsupported revision");
Check(!TaskbarThemeUtil.IsSupported(new Version(10, 0, 22621, 1344)), "Later revision");
Check(!TaskbarThemeUtil.IsSupported(new Version(10, 0, 26100, 0)), "Later build");
Console.WriteLine($"Current taskbar support: {TaskbarThemeUtil.IsSupportedOnCurrentSystem}");

var wallpapers = new WallpaperAudioSources([10, 20], [20]);
var parents = new Dictionary<int, int> { [21] = 20, [22] = 21, [31] = 30, [11] = 10 };
Check(!wallpapers.HasExternalAudio([10, 20, 22], parents), "Two wallpapers including browser audio");
Check(wallpapers.HasExternalAudio([10, 22, 31], parents), "Unrelated browser blocks automatic start");
Check(wallpapers.HasExternalAudio([11], parents), "Unverified child of a media player");
Check(!wallpapers.HasExternalAudio([], parents), "Silence permits automatic start");

var pending = new TaskCompletionSource<bool>();
bool idle = true;
int starts = 0, errors = 0;
var check = new ScreensaverIdleCheck(() => idle, () => pending.Task,
    () => throw new InvalidOperationException("device disconnected"),
    _ => errors++, () => { starts++; return Task.CompletedTask; });
var first = check.RunAsync();
Check(check.RunAsync().IsCompletedSuccessfully, "Overlapping tick skipped");
idle = false;
pending.SetResult(false);
await first;
Check(starts == 0, "Input or timer stop cancels pending start");
idle = true;
await check.RunAsync();
Check(starts == 1 && errors > 0, "Audio failure logged and original idle rules retained");

bool external = true;
var playback = new ScreensaverIdleCheck(() => true, () => Task.FromResult(false),
    () => external, ex => throw ex, () => { starts++; return Task.CompletedTask; });
await playback.RunAsync();
Check(starts == 1, "External audio blocks automatic start");
external = false;
await playback.RunAsync();
Check(starts == 2, "Stopping external audio allows automatic start");

// Optional live check: pass only the PIDs of the wallpaper hosts under test.
if (args is ["--probe", .. var hosts])
{
    var pids = new HashSet<int>(Array.ConvertAll(hosts, int.Parse));
    Console.WriteLine($"Live external audio: {SystemAudioUtil.HasExternalAudio(() => new WallpaperAudioSources(pids, pids))}");
}

static void Check(bool result, string scenario)
{
    if (!result)
        throw new InvalidOperationException(scenario);
    Console.WriteLine($"PASS {scenario}");
}

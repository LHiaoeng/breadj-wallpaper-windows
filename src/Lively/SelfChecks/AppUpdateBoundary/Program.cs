using Lively.Common.Helpers;
using Lively.Common.Services;
using Lively.Grpc.Common.Proto.Update;
using Lively.Models.Services;
using Lively.RPC;
using Octokit;
using Octokit.Internal;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;
using System.Threading.Tasks;
using Empty = Google.Protobuf.WellKnownTypes.Empty;

const string repositoryUrl = "https://github.com/LHiaoeng/breadj-wallpaper-windows";
const string newerVersion = "2.0.0.0";
var currentVersion = new Version(1, 0, 0, 0);
var releasePage = new Uri(repositoryUrl + "/releases/latest");
var installer = Installer(newerVersion);
Func<Task<Release>> response = null;
(string Owner, string Repository) requestedRepository = default;
int fetchCount = 0;
var updater = new GithubUpdaterService((owner, repository) =>
{
    requestedRepository = (owner, repository);
    fetchCount++;
    return response();
}, currentVersion);

await CheckRelease("newer stable x64 release links to the product's Releases page", AppUpdateStatus.available,
    Fixture(newerVersion, installer), new Version(newerVersion));
await CheckRelease("no release clears the previous update", AppUpdateStatus.error, null);
await CheckRelease("same version is up to date", AppUpdateStatus.uptodate,
    Fixture("1.0.0.0", Installer("1.0.0.0")), currentVersion);
await CheckRelease("older version is invalid", AppUpdateStatus.invalid,
    Fixture("0.9.0.0", Installer("0.9.0.0")), new Version(0, 9, 0, 0));
await CheckRelease("draft rejected", AppUpdateStatus.error, Fixture(newerVersion, installer, draft: true));
await CheckRelease("prerelease rejected", AppUpdateStatus.error, Fixture(newerVersion, installer, prerelease: true));
await CheckRelease("missing asset rejected", AppUpdateStatus.error, Fixture(newerVersion));
await CheckRelease("arm64 asset rejected", AppUpdateStatus.error, Fixture(newerVersion, Installer(newerVersion, "arm64")));
await CheckRelease("zero-size asset rejected", AppUpdateStatus.error, Fixture(newerVersion, installer, size: 0));
await CheckRelease("non-HTTPS asset URL rejected", AppUpdateStatus.error,
    Fixture(newerVersion, installer, url: $"http://github.com/LHiaoeng/breadj-wallpaper-windows/releases/download/v{newerVersion}/{installer}"));
await CheckRelease("off-host asset URL rejected", AppUpdateStatus.error,
    Fixture(newerVersion, installer, url: $"https://github.com.example.invalid/{installer}"));
await CheckRelease("unparsable version rejected", AppUpdateStatus.error, Fixture("unparsable", installer));
response = () => Task.FromException<Release>(new HttpRequestException("Fixture network failure."));
await CheckResult("network failure is reported safely", AppUpdateStatus.error, null);

if (BuildInfoUtil.IsDebugBuild())
{
    Check(await new GithubUpdaterService().CheckUpdate(0) == AppUpdateStatus.notchecked, "The default DEBUG check ran.");
    Console.WriteLine("PASS: default DEBUG updater skips release lookup");
}

var originalDirectory = Directory.GetCurrentDirectory();
var cache = Directory.CreateTempSubdirectory("breadj-update-boundary-");
try
{
    Directory.SetCurrentDirectory(cache.FullName);
    var installerPath = Path.Combine(cache.FullName, installer);
    const string contents = "inert cached installer fixture";
    File.WriteAllText(installerPath, contents);
    var forgedState = new ForgedUpdate(installerPath);
    var server = new AppUpdateServer(forgedState);

    async Task CheckRpc(string name, Func<Task<Empty>> invoke)
    {
        CheckEmptyStub(typeof(AppUpdateServer).GetMethod(name));
        Check(await invoke() is Empty, $"{name} did not return Empty.");
        Check(forgedState.AccessCount == 0, $"{name} accessed updater state.");
        Check(Directory.GetFileSystemEntries(cache.FullName).SequenceEqual(new[] { installerPath })
            && File.ReadAllText(installerPath) == contents, $"{name} changed the temporary cache.");
        Console.WriteLine($"PASS: {name} returns Empty without using forged state, starting a process, or changing the cache");
    }

    await CheckRpc(nameof(AppUpdateServer.StartUpdate), () => server.StartUpdate(new Empty(), null));
    await CheckRpc(nameof(AppUpdateServer.SwitchReleaseChannel), () =>
        server.SwitchReleaseChannel(new SwitchReleaseChannelRequest { Channel = ReleaseChannel.Beta }, null));
}
finally
{
    Directory.SetCurrentDirectory(originalDirectory);
    cache.Delete(recursive: true);
}

Task CheckRelease(string name, AppUpdateStatus expected, Release release, Version version = null)
{
    response = () => Task.FromResult(release);
    return CheckResult(name, expected, version);
}

async Task CheckResult(string name, AppUpdateStatus expected, Version version)
{
    int previousFetchCount = fetchCount;
    var status = await updater.CheckUpdate(0);
    Check(fetchCount == previousFetchCount + 1 && requestedRepository == ("LHiaoeng", "breadj-wallpaper-windows"),
        $"{name}: expected one lookup in the BreadJ Wallpaper repository.");
    Check(status == expected && updater.Status == expected, $"{name}: expected {expected}, got {status}.");
    Check(updater.LastCheckVersion == version, $"{name}: unexpected release version.");
    Check(updater.LastCheckUri == (expected == AppUpdateStatus.error ? null : releasePage),
        $"{name}: unexpected update link.");
    Check(updater.LastCheckFileName == null, $"{name}: exposed an installer filename.");
    Console.WriteLine($"PASS: {name}");
}

static string Installer(string version, string architecture = "x64") => $"BreadJWallpaper_{version}_{architecture}.exe";

static Release Fixture(string version, string fileName = null, bool draft = false, bool prerelease = false,
    int size = 1024, string url = null)
{
    var asset = new
    {
        name = fileName,
        size,
        browser_download_url = url ?? $"{repositoryUrl}/releases/download/v{version}/{fileName}"
    };
    var json = JsonSerializer.Serialize(new
    {
        tag_name = $"v{version}",
        draft,
        prerelease,
        assets = fileName == null ? Array.Empty<object>() : new object[] { asset }
    });
    return new SimpleJsonSerializer().Deserialize<Release>(json);
}

static void CheckEmptyStub(MethodInfo method)
{
    // Check the whole body before invoking it, including calls that could start a short-lived process.
    var il = method.GetMethodBody().GetILAsByteArray();
    Check(il.Length == 11 && il[0] == OpCodes.Newobj.Value && il[5] == OpCodes.Call.Value && il[10] == OpCodes.Ret.Value
        && method.Module.ResolveMethod(BitConverter.ToInt32(il, 1)).Equals(typeof(Empty).GetConstructor(Type.EmptyTypes))
        && method.Module.ResolveMethod(BitConverter.ToInt32(il, 6))
            .Equals(typeof(Task).GetMethod(nameof(Task.FromResult)).MakeGenericMethod(typeof(Empty))),
        $"{method.Name} must only return Task.FromResult(new Empty()).");
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

sealed class ForgedUpdate(string installerPath) : IAppUpdaterService
{
    public int AccessCount { get; private set; }
    public DateTime LastCheckTime => Read(DateTime.UtcNow);
    public Uri LastCheckUri => Read(new Uri("https://example.invalid/forged-installer.exe"));
    public string LastCheckFileName => Read(installerPath);
    public Version LastCheckVersion => Read(new Version(99, 0, 0, 0));
    public AppUpdateStatus Status => Read(AppUpdateStatus.available);

    public event EventHandler<AppUpdaterEventArgs> UpdateChecked
    {
        add => AccessCount++;
        remove => AccessCount++;
    }

    public Task<AppUpdateStatus> CheckUpdate(int fetchDelay) => Task.FromResult(Status);
    public Task<Version> GetLatestReleaseVersion() => Task.FromResult(LastCheckVersion);
    public void Start() => AccessCount++;
    public void Stop() => AccessCount++;

    private T Read<T>(T value)
    {
        AccessCount++;
        return value;
    }
}

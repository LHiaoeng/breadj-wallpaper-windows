using Lively.Common.Factories;
using Lively.Common.Helpers.Files;
using Lively.Common.Helpers.Storage;
using Lively.Core;
using Lively.Grpc.Client;
using Lively.Models;
using Lively.Models.Enums;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;

var root = Path.Combine(Path.GetTempPath(), "lively-online-replacement-" + Guid.NewGuid().ToString("N"));
var target = Path.Combine(root, "online-wallpaper-14");
var manifest = Path.Combine(target, OnlineWallpaperPackage.ManifestName);
var factory = new WallpaperLibraryFactory();
Directory.CreateDirectory(root);

try
{
    Directory.CreateDirectory(target);
    var oldMedia = Path.Combine(target, "old.mp4");
    File.WriteAllText(oldMedia, "old video fixture");
    File.WriteAllText(Path.Combine(target, OnlineWallpaperPackage.AssociationName), "old source");
    StoreManifest(target, "old.mp4", WallpaperType.video);

    var firstUpdate = CreateStage("new source");
    var legacyModel = factory.CreateFromDirectory(target);
    string playingMedia;
    using (var player = File.OpenRead(oldMedia))
    {
        Expect<IOException>(() => Directory.Move(target, Path.Combine(root, "legacy-backup")));
        OnlineWallpaperReplacement.Publish(firstUpdate, target, CancellationToken.None);
        playingMedia = VerifyVersion(firstUpdate, "new source");
        using var reader = new StreamReader(player, leaveOpen: true);
        Check(reader.ReadToEnd() == "old video fixture", "Replacement broke the open media handle.");
        Check(File.ReadAllText(Path.Combine(target, OnlineWallpaperPackage.AssociationName)) == "old source",
            "Replacement modified the old source.");
    }
    Console.WriteLine("PASS: locked legacy media, successful publication, old handle and source intact");

    var installedModel = factory.CreateFromDirectory(target);
    var playback = new WallpaperData { LivelyInfoFolderPath = target, FilePath = legacyModel.FilePath };
    Check(playback.MatchesWallpaper(legacyModel), "The playing legacy media was not recognized.");
    Check(!playback.MatchesWallpaper(installedModel), "Playback of the old media marked the new version active.");
    playback.FilePath = null;
    Check(playback.MatchesWallpaper(legacyModel), "A legacy response without a media path was not recognized.");
    Check(!playback.MatchesWallpaper(installedModel), "A response without a media path confirmed a new version.");
    playback.FilePath = installedModel.FilePath;
    Check(playback.MatchesWallpaper(installedModel), "Playback of the installed media did not mark its version active.");
    Console.WriteLine("PASS: the active media version changes only after the new media is applied");

    Check(!OnlineWallpaperReplacement.TryEdit(legacyModel, () => throw new InvalidOperationException("Stale edit ran.")),
        "An edit opened before replacement was accepted.");
    Check(OnlineWallpaperReplacement.TryEdit(factory.CreateFromDirectory(target), () => { }),
        "An edit for the current version was rejected.");
    Console.WriteLine("PASS: an edit opened against the old version cannot overwrite the new manifest");

    var secondUpdate = CreateStage("new source", firstUpdate);
    using (var player = File.OpenRead(playingMedia))
    using (var manifestLock = File.OpenRead(manifest))
    {
        Expect<UnauthorizedAccessException>(() => OnlineWallpaperReplacement.Publish(secondUpdate, target, CancellationToken.None));
        VerifyVersion(firstUpdate, "new source");
        Check(Directory.Exists(Path.Combine(secondUpdate, OnlineWallpaperPackage.GetVersionName(secondUpdate))),
            "Failed publication did not return the new files to staging.");
        Check(!Directory.Exists(Path.Combine(target, OnlineWallpaperPackage.GetVersionName(secondUpdate))),
            "Failed publication left a version in the install directory.");
    }
    Console.WriteLine("PASS: manifest I/O failure restores staging and retains the previous version and source");

    using var cancel = new CancellationTokenSource();
    cancel.Cancel();
    Expect<OperationCanceledException>(() => OnlineWallpaperReplacement.Publish(secondUpdate, target, cancel.Token));
    VerifyVersion(firstUpdate, "new source");
    Check(Directory.Exists(Path.Combine(secondUpdate, OnlineWallpaperPackage.GetVersionName(secondUpdate))),
        "Cancelled publication altered staging.");
    using var afterCommit = new CancellationTokenSource();
    OnlineWallpaperReplacement.Publish(secondUpdate, target, afterCommit.Token);
    afterCommit.Cancel();
    VerifyVersion(secondUpdate, "new source");
    Console.WriteLine("PASS: cancellation before publication and after commit");

    var corrupt = Path.Combine(root, "corrupt.png");
    File.WriteAllText(corrupt, "not an image");
    var corruptVideo = Path.Combine(root, "corrupt.mp4");
    File.WriteAllText(corruptVideo, "not a video");
    Check(!OnlineWallpaperPackage.IsValidMediaFile(corrupt, 1), "Corrupt media passed production validation.");
    Check(!OnlineWallpaperPackage.IsValidMediaFile(corruptVideo, 2), "Corrupt video passed production validation.");
    Check(OnlineWallpaperPackage.IsValidMediaFile(factory.CreateFromDirectory(target).FilePath, 1),
        "Valid fixture failed production validation.");
    VerifyVersion(secondUpdate, "new source");
    Console.WriteLine("PASS: corrupt media rejected and valid media recognized");

    var incomplete = CreateStage("incomplete source");
    File.Delete(Path.Combine(incomplete, OnlineWallpaperPackage.GetVersionName(incomplete), OnlineWallpaperPackage.AssociationName));
    Expect<InvalidDataException>(() => OnlineWallpaperReplacement.Publish(incomplete, target, CancellationToken.None));
    VerifyVersion(secondUpdate, "new source");
    Console.WriteLine("PASS: incomplete staged source cannot replace the current version");

    var fresh = CreateStage("initial source");
    target = Path.Combine(root, "online-wallpaper-15");
    OnlineWallpaperReplacement.Publish(fresh, target, CancellationToken.None);
    VerifyVersion(fresh, "initial source");
    Console.WriteLine("PASS: initial install uses the same manifest and association format");

    manifest = Path.Combine(target, OnlineWallpaperPackage.ManifestName);
    var validManifest = File.ReadAllText(manifest);
    var validModel = factory.CreateFromDirectory(target);
    foreach (var contents in new[] { "{", "", "null" })
    {
        File.WriteAllText(manifest, contents);
        Check(!OnlineWallpaperReplacement.TryEdit(validModel, () => throw new InvalidOperationException("Invalid manifest was edited.")),
            "TryEdit accepted an invalid manifest.");
        Check(File.ReadAllText(manifest) == contents, "TryEdit modified the invalid manifest.");
        File.WriteAllText(manifest, validManifest);

        var badStage = CreateStage("invalid manifest");
        File.WriteAllText(Path.Combine(badStage, OnlineWallpaperPackage.ManifestName), contents);
        Expect<InvalidDataException>(() => OnlineWallpaperReplacement.Publish(badStage, target, CancellationToken.None));
        Check(Directory.Exists(Path.Combine(badStage, OnlineWallpaperPackage.GetVersionName(badStage))),
            "Invalid manifest publication moved the staged files.");
        Check(File.ReadAllText(manifest) == validManifest, "Invalid manifest publication modified the current manifest.");
        VerifyVersion(fresh, "initial source");
    }
    Console.WriteLine("PASS: corrupt and empty manifests reject edits and publication without changing the previous version");

    var sharedReadUpdate = CreateStage("shared read");
    using (var sharedRead = File.Open(manifest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
    {
        OnlineWallpaperReplacement.Publish(sharedReadUpdate, target, CancellationToken.None);
        VerifyVersion(sharedReadUpdate, "shared read");
        using var originalReader = new StreamReader(sharedRead);
        Check(originalReader.ReadToEnd() == validManifest, "The shared reader lost its original manifest.");
    }
    Console.WriteLine("PASS: a delete-sharing manifest reader can remain open during publication");

    var stagingRoot = Path.Combine(root, OnlineWallpaperPackage.StagingDirectoryName);
    var staleStage = Directory.CreateDirectory(Path.Combine(stagingRoot, Guid.NewGuid().ToString("N"))).FullName;
    var liveStage = Path.Combine(stagingRoot, Guid.NewGuid().ToString("N"));
    using var stagingLease = OnlineWallpaperPackage.AcquireStagingLease(liveStage);
    Directory.CreateDirectory(liveStage);
    var lockedStage = Directory.CreateDirectory(Path.Combine(stagingRoot, Guid.NewGuid().ToString("N"))).FullName;
    var lockedStageFile = Path.Combine(lockedStage, "locked.media");
    File.WriteAllText(lockedStageFile, "staged fixture");

    var playingVersion = Path.Combine(target, OnlineWallpaperPackage.GetVersionName(fresh));
    var lockedVersion = CreateInstalledVersion();
    var orphanVersion = CreateInstalledVersion();
    File.Delete(Path.Combine(orphanVersion, OnlineWallpaperPackage.AssociationName));
    var artworkVersion = CreateInstalledVersion();
    var publishedMetadata = OnlineWallpaperPackage.ReadManifest(target);
    publishedMetadata.Thumbnail = Path.Combine(Path.GetFileName(artworkVersion), "media.png");
    JsonStorage<LivelyInfoModel>.StoreData(manifest, publishedMetadata);
    var playingPath = Path.Combine(playingVersion, "media.png");
    var lockedPath = Path.Combine(lockedVersion, "media.png");
    var warnings = new List<string>();
    using (var stageLock = File.OpenRead(lockedStageFile))
    using (var versionLock = File.OpenRead(lockedPath))
    {
        OnlineWallpaperReplacement.CleanStaging(stagingRoot, DateTime.UtcNow.AddMinutes(1), warnings.Add);
        OnlineWallpaperReplacement.CleanVersions(target, stagingRoot, new[] { playingPath }, warnings.Add);
        Check(!Directory.Exists(staleStage), "Startup cleanup left stale staging files.");
        Check(Directory.Exists(liveStage), "Startup cleanup deleted an import holding a staging lease.");
        Check(File.Exists(lockedStageFile) && File.Exists(lockedPath), "Cleanup removed locked files.");
        Check(warnings.Any(message => message.Contains(lockedStage)) && warnings.Any(message => message.Contains(lockedVersion)),
            "Cleanup did not log the locked staging and version paths.");
        Check(!Directory.Exists(orphanVersion), "Cleanup left an unreferenced version.");
        Check(File.Exists(playingPath), "Cleanup removed the older version still playing on a display.");
        Check(File.Exists(Path.Combine(artworkVersion, "media.png")), "Cleanup removed artwork referenced by the current manifest.");
        VerifyVersion(sharedReadUpdate, "shared read");
    }
    OnlineWallpaperReplacement.CleanVersions(target, stagingRoot, Array.Empty<string>(), warnings.Add);
    Check(!Directory.Exists(playingVersion) && !Directory.Exists(lockedVersion),
        "Cleanup did not reclaim versions after playback and file locks ended.");
    VerifyVersion(sharedReadUpdate, "shared read");
    Console.WriteLine("PASS: cleanup reclaims stale staging and versions while preserving live imports, playback, artwork and locked files");
}
finally
{
    Directory.Delete(root, recursive: true);
}

string CreateStage(string source, string copyFrom = null)
{
    var stage = Path.Combine(root, Guid.NewGuid().ToString("N"));
    var version = OnlineWallpaperPackage.GetVersionName(stage);
    var payload = Directory.CreateDirectory(Path.Combine(stage, version)).FullName;
    var media = Path.Combine(payload, "media.png");
    if (copyFrom == null)
    {
        using var image = new Bitmap(64, 64);
        image.SetPixel(0, 0, Color.Red);
        image.Save(media, ImageFormat.Png);
    }
    else
    {
        File.Copy(Path.Combine(target, OnlineWallpaperPackage.GetVersionName(copyFrom), "media.png"), media);
    }

    File.WriteAllText(Path.Combine(payload, OnlineWallpaperPackage.AssociationName), source);
    StoreManifest(stage, Path.Combine(version, "media.png"), WallpaperType.picture);
    return stage;
}

string VerifyVersion(string stage, string source)
{
    var model = factory.CreateFromDirectory(target);
    var version = OnlineWallpaperPackage.GetVersionNameFromMedia(model.LivelyInfo.FileName);
    Check(version == OnlineWallpaperPackage.GetVersionName(stage), "Unexpected published version.");
    Check(File.Exists(model.FilePath), "The published media is missing.");
    Check(File.ReadAllText(Path.Combine(target, version, OnlineWallpaperPackage.AssociationName)) == source,
        "The published media and association are from different versions.");
    return model.FilePath;
}

string CreateInstalledVersion()
{
    var path = Path.Combine(target, OnlineWallpaperPackage.GetVersionName(Guid.NewGuid().ToString("N")));
    Directory.CreateDirectory(path);
    File.WriteAllText(Path.Combine(path, "media.png"), "media fixture");
    File.WriteAllText(Path.Combine(path, OnlineWallpaperPackage.AssociationName), "source fixture");
    return path;
}

static void StoreManifest(string folder, string media, WallpaperType type)
{
    JsonStorage<LivelyInfoModel>.StoreData(Path.Combine(folder, OnlineWallpaperPackage.ManifestName),
        new LivelyInfoModel { FileName = media, Type = type });
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static void Expect<T>(Action action) where T : Exception
{
    try
    {
        action();
    }
    catch (T)
    {
        return;
    }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

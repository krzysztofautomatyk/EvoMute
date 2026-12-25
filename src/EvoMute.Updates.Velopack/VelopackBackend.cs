using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using EvoMute.Core;
using Velopack;
using Velopack.Exceptions;
using Velopack.Locators;
using Velopack.Sources;

namespace EvoMute.Updates.VelopackAdapter;

/// <param name="Repository">The GitHub repository that publishes releases, or empty while there is none.</param>
/// <param name="TestFeed">A folder or address used instead; only test installations may set it.</param>
/// <param name="PublicKey">
/// Checks who published a release, as base64 of the SubjectPublicKeyInfo. Empty accepts any release of the source.
/// </param>
public sealed record UpdateLocations(string Repository, string? TestFeed, string PublicKey = "");

public sealed class VelopackBackend : IUpdateBackend
{
    private readonly UpdateLocations _locations;
    private readonly IVelopackLocator _locator;
    private readonly string _rollbackFolder;
    private UpdateManager? _manager;
    private UpdateInfo? _found;
    private string _channel = "";

    public VelopackBackend(UpdateLocations locations, string rollbackFolder, IVelopackLocator? locator = null)
    {
        _locations = locations;
        _rollbackFolder = rollbackFolder;
        _locator = locator ?? VelopackLocator.Current;
    }

    public bool IsSupported => _locator is { CurrentlyInstalledVersion: not null, IsPortable: false }
        && (_locations.TestFeed is { Length: > 0 } || _locations.Repository.Length > 0);

    public bool VerifiesPublisher => _locations.PublicKey.Length > 0 || _locations.TestFeed is { Length: > 0 };

    public SemVersion CurrentVersion => _locator.CurrentlyInstalledVersion is { } installed
        ? SemVersion.Parse(installed.ToNormalizedString())
        : default;

    public SemVersion? PreviousVersion => KeptPackage()?.Version;

    /// <summary>One feed for each processor and channel, so that neither can receive the other's files.</summary>
    public static string ChannelName(Architecture architecture, UpdateChannel channel) =>
        $"win-{(architecture == Architecture.Arm64 ? "arm64" : "x64")}-{(channel == UpdateChannel.Beta ? "beta" : "stable")}";

    public async Task<UpdateRelease?> CheckAsync(UpdateChannel channel, CancellationToken cancel)
    {
        var name = ChannelName(RuntimeInformation.ProcessArchitecture, channel);
        _manager = Manager(name, channel);
        try
        {
            _found = await _manager.CheckForUpdatesAsync().WaitAsync(TimeSpan.FromSeconds(30), cancel).ConfigureAwait(false);
        }
        catch (Exception e) when (Named(e) is { } named)
        {
            throw named;
        }

        if (_found is null)
        {
            return null;
        }

        var target = _found.TargetFullRelease;
        if (!target.PackageId.Equals(_locator.AppId, StringComparison.OrdinalIgnoreCase))
        {
            throw new UpdateException(UpdateError.Corrupt); // a feed of another program
        }

        _channel = name;
        RequireSignature(target); // before anything is downloaded
        var notes = ReleaseSignature.Strip(target.NotesMarkdown);
        return new UpdateRelease(
            SemVersion.Parse(target.Version.ToNormalizedString()), target.Size, notes.Length > 0 ? notes : null);
    }

    public async Task DownloadAsync(UpdateRelease release, Action<int> progress, CancellationToken cancel)
    {
        var (manager, found) = Found(release);
        try
        {
            await manager.DownloadUpdatesAsync(found, progress, cancel).ConfigureAwait(false);
        }
        catch (ChecksumFailedException e)
        {
            throw new InvalidDataException(e.Message, e);
        }
        catch (Exception e) when (Named(e) is { } named)
        {
            throw named;
        }
    }

    public async Task VerifyAsync(UpdateRelease release, CancellationToken cancel)
    {
        var (_, found) = Found(release);
        var target = found.TargetFullRelease;
        RequireSignature(target);
        var path = SafePackagePath(_locator.PackagesDir!, target.FileName);
        await using var file = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(file, cancel).ConfigureAwait(false);
        if (file.Length != target.Size || !Convert.ToHexString(hash).Equals(target.SHA256, StringComparison.OrdinalIgnoreCase))
        {
            await file.DisposeAsync().ConfigureAwait(false);
            File.Delete(path); // Velopack would take it as it is the next time
            throw new InvalidDataException($"{target.FileName} is not the announced package");
        }
    }

    public void KeepCurrentForRollback()
    {
        // Without a kept package there is no way back; the update itself goes on.
        var current = _locator.GetLocalPackages()
            .FirstOrDefault(p => p.Type == VelopackAssetType.Full && p.Version == _locator.CurrentlyInstalledVersion);
        if (current is null)
        {
            return;
        }

        Directory.CreateDirectory(_rollbackFolder);
        var source = SafePackagePath(_locator.PackagesDir!, current.FileName);
        var kept = SafePackagePath(_rollbackFolder, current.FileName);
        File.Copy(source, kept, overwrite: true);
        // This one and the newest older one; the rest goes.
        var older = KeptPackage()?.Path;
        foreach (var other in Directory.GetFiles(_rollbackFolder, "*.nupkg").Where(f => f != kept && f != older))
        {
            File.Delete(other);
        }

        SaveRollbackHashes();
    }

    public void ApplyAfterExit(UpdateRelease release)
    {
        var (manager, found) = Found(release);
        manager.WaitExitThenApplyUpdates(found.TargetFullRelease, silent: true, restart: true);
    }

    public void RollBackAfterExit()
    {
        var kept = KeptPackage() ?? throw new FileNotFoundException("No previous version is kept");
        VerifyRollbackHash(kept.Path);
        var destination = SafePackagePath(_locator.PackagesDir!, Path.GetFileName(kept.Path));
        File.Copy(kept.Path, destination, overwrite: true);
        var asset = VelopackAsset.FromNupkgNoChecksum(destination);
        Manager(null, UpdateChannel.Stable).WaitExitThenApplyUpdates(asset, silent: true, restart: true);
    }

    private string RollbackHashFile =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_rollbackFolder))!, "rollback.sha256");

    private void SaveRollbackHashes()
    {
        var lines = new List<string>();
        foreach (var file in Directory.GetFiles(_rollbackFolder, "*.nupkg").Order())
        {
            using var stream = File.OpenRead(file);
            var hash = Convert.ToHexString(SHA256.HashData(stream));
            lines.Add($"{hash}  {Path.GetFileName(file)}");
        }

        AtomicFile.Write(RollbackHashFile, System.Text.Encoding.UTF8.GetBytes(string.Join('\n', lines)));
    }

    private void VerifyRollbackHash(string path)
    {
        if (!File.Exists(RollbackHashFile))
        {
            return;
        }

        var fileName = Path.GetFileName(path);
        var expected = File.ReadAllLines(RollbackHashFile)
            .Select(line => line.Split("  ", 2))
            .FirstOrDefault(parts => parts.Length == 2 && parts[1].Equals(fileName, StringComparison.OrdinalIgnoreCase))?[0];
        if (expected is null)
        {
            return;
        }

        using var stream = File.OpenRead(path);
        var actual = Convert.ToHexString(SHA256.HashData(stream));
        if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Rollback package {fileName} failed integrity verification");
        }
    }

    private static string SafePackagePath(string directory, string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)
            || !fileName.Equals(Path.GetFileName(fileName), StringComparison.Ordinal)
            || !fileName.EndsWith(".nupkg", StringComparison.OrdinalIgnoreCase)
            || fileName.Contains("..", StringComparison.Ordinal))
        {
            throw new UpdateException(UpdateError.Corrupt);
        }

        var root = Path.GetFullPath(directory);
        if (!root.EndsWith(Path.DirectorySeparatorChar))
        {
            root += Path.DirectorySeparatorChar;
        }

        var full = Path.GetFullPath(Path.Combine(root, fileName));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new UpdateException(UpdateError.Corrupt);
        }

        return full;
    }

    /// <summary>A network failure under its name, or null when the exception is none.</summary>
    public static UpdateException? Named(Exception e) => e switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests } =>
            new(UpdateError.RateLimited, e),
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => new(UpdateError.NotFound, e),
        HttpRequestException { StatusCode: >= HttpStatusCode.InternalServerError } => new(UpdateError.Server, e),
        HttpRequestException => new(UpdateError.Offline, e),
        _ => null,
    };

    // The signature covers the announced hash, and VerifyAsync holds the file against that hash.
    private void RequireSignature(VelopackAsset target)
    {
        if (_locations.PublicKey.Length > 0
            && !ReleaseSignature.Verify(
                _locations.PublicKey,
                target.NotesMarkdown,
                ReleaseSignature.Message(
                    target.PackageId, target.Version.ToNormalizedString(), target.SHA256, target.Size, _channel)))
        {
            throw new UpdateException(UpdateError.Untrusted);
        }
    }

    private (UpdateManager, UpdateInfo) Found(UpdateRelease release) =>
        _manager is { } manager && _found is { } found
            && found.TargetFullRelease.Version.ToNormalizedString() == release.Version.ToString()
            ? (manager, found)
            : throw new InvalidOperationException("Check for the update first");

    public static bool IsLocalWeb(string feed) =>
        Uri.TryCreate(feed, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp
        && uri.Host == "127.0.0.1" && uri.UserInfo.Length == 0;

    private UpdateManager Manager(string? channel, UpdateChannel kind)
    {
        // No deltas: the package Velopack rebuilds from them cannot be compared with the hash of the release.
        var options = new UpdateOptions { ExplicitChannel = channel, MaximumDeltasBeforeFallback = -1 };
        IUpdateSource source;
        if (_locations.TestFeed is { Length: > 0 } feed)
        {
            source = IsLocalWeb(feed) ? new SimpleWebSource(feed) : new SimpleFileSource(new DirectoryInfo(feed));
        }
        else
        {
            if (!Uri.TryCreate(_locations.Repository, UriKind.Absolute, out var repo) || repo.Scheme != Uri.UriSchemeHttps)
            {
                throw new UpdateException(UpdateError.Untrusted);
            }

            source = new GithubSource(_locations.Repository, null, kind == UpdateChannel.Beta);
        }

        return new UpdateManager(source, options, _locator);
    }

    /// <summary>The newest kept package older than the installed version.</summary>
    private (string Path, SemVersion Version)? KeptPackage()
    {
        if (!Directory.Exists(_rollbackFolder))
        {
            return null;
        }

        var valid = new List<(string Path, SemVersion Version)>();
        foreach (var path in Directory.GetFiles(_rollbackFolder, "*.nupkg"))
        {
            try
            {
                var version = SemVersion.Parse(VelopackAsset.FromNupkgNoChecksum(path).Version.ToNormalizedString());
                if (version.CompareTo(CurrentVersion) < 0)
                {
                    valid.Add((path, version));
                }
            }
            catch
            {
                // Skip unreadable or corrupt rollback archives instead of crashing startup or UI.
            }
        }

        return valid.OrderByDescending(p => p.Version).Select(p => ((string, SemVersion)?)p).FirstOrDefault();
    }
}

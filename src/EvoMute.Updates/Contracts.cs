using EvoMute.Core;

namespace EvoMute.Updates;

public sealed record UpdateRelease(SemVersion Version, long Size, string? Notes);

/// <summary>Where versions come from and how they replace this one. The only part that may use the network.</summary>
public interface IUpdateBackend
{
    /// <summary>False for a copy that was not installed, such as a portable or a development one.</summary>
    bool IsSupported { get; }

    /// <summary>True when this backend verifies release signatures before trusting a package.</summary>
    bool VerifiesPublisher => true;

    SemVersion CurrentVersion { get; }

    /// <summary>The version that <see cref="RollBackAfterExit"/> would bring back, or null.</summary>
    SemVersion? PreviousVersion { get; }

    Task<UpdateRelease?> CheckAsync(UpdateChannel channel, CancellationToken cancel);

    Task DownloadAsync(UpdateRelease release, Action<int> progress, CancellationToken cancel);

    /// <summary>Throws <see cref="InvalidDataException"/> when the downloaded package is not what was announced.</summary>
    Task VerifyAsync(UpdateRelease release, CancellationToken cancel);

    void KeepCurrentForRollback();

    /// <summary>Starts the installer, which waits for this process to end and starts the new version.</summary>
    void ApplyAfterExit(UpdateRelease release);

    void RollBackAfterExit();
}

/// <summary>What the application does around an installation.</summary>
public interface IUpdateHost
{
    /// <summary>Nothing is muted and nobody speaks or is in a call.</summary>
    bool IsIdle { get; }

    /// <summary>Stops automatic muting and restores audio.</summary>
    /// <returns>True only when audio is restored and nothing is left in the recovery journal.</returns>
    Task<bool> PrepareAsync();

    /// <summary>Takes <see cref="PrepareAsync"/> back.</summary>
    void Cancel();

    void Exit();
}

public enum UpdatePhase
{
    Idle,
    Unsupported,
    Checking,
    UpToDate,
    Available,
    Downloading,
    Verifying,
    ReadyToInstall,
    WaitingForSafeAudio,
    Installing,
    Failed,
    RecoveryRequired,
}

public enum UpdateError
{
    None,
    Offline,
    Timeout,
    RateLimited,
    NotFound,
    Server,
    Corrupt,
    DiskFull,
    NoPermission,

    /// <summary>The release does not carry the signature of the publisher.</summary>
    Untrusted,
    Other,
}

/// <summary>A failure the backend can name, above all one of the network.</summary>
public sealed class UpdateException(UpdateError error, Exception? inner = null) : Exception(error.ToString(), inner)
{
    public UpdateError Error { get; } = error;
}

public sealed record UpdatePreferences(UpdateMode Mode, UpdateChannel Channel);

public sealed record UpdateState
{
    public UpdatePhase Phase { get; init; }
    public UpdateRelease? Release { get; init; }
    public SemVersion? Version => Release?.Version;

    /// <summary>Of the download, 0 to 100, as reported by the source.</summary>
    public int Progress { get; init; }
    public UpdateError Error { get; init; }
    public DateTimeOffset? LastChecked { get; init; }
    public DateTimeOffset? NextCheck { get; init; }
}

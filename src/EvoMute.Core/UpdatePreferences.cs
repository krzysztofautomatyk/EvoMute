namespace EvoMute.Core;

public enum UpdateChannel
{
    Stable,
    Beta,
}

public enum UpdateMode
{
    /// <summary>No contact with the update source at all.</summary>
    Disabled,

    /// <summary>Only when the user asks.</summary>
    Manual,
    NotifyOnly,
    Download,

    /// <summary>Downloads and installs while nothing is being muted or listened for.</summary>
    InstallWhenIdle,
}

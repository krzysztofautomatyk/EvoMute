namespace EvoMute.Core;

public static class AudioFormat
{
    public const int SampleRate = 16_000;

    /// <summary>Samples per detector frame (32 ms), fixed by the Silero model.</summary>
    public const int FrameSamples = 512;

    public const double FrameMs = FrameSamples * 1000.0 / SampleRate;
}

/// <param name="IsLoudspeaker">Windows describes it as speakers or a display; some wired headphones are reported so too.</param>
public sealed record AudioDeviceInfo(string Id, string Name, bool IsBluetooth, bool IsDefault, bool IsLoudspeaker = false);

/// <summary>A program that is recording right now.</summary>
public sealed record MicrophoneUser(string Application, bool IsBluetooth, string DeviceId = "");

public interface IVoiceActivityDetector : IDisposable
{
    /// <summary>Returns the speech probability (0..1) of one frame of <see cref="AudioFormat.FrameSamples"/> samples.</summary>
    float Process(ReadOnlySpan<float> frame);

    void Reset();
}

/// <summary>Delivers 16 kHz mono samples. Events are raised on the capture thread.</summary>
public interface IAudioCapture : IDisposable
{
    event Action<float[]>? SamplesAvailable;

    /// <summary>The stream ended unexpectedly, e.g. because the device was unplugged.</summary>
    event Action<Exception>? Failed;

    /// <summary>Starts capturing, replacing any previous stream.</summary>
    /// <exception cref="AudioDeviceException">The device is missing or refuses access.</exception>
    void Start(string deviceId);

    void Stop();
}

public enum HeadsetProfile
{
    /// <summary>No Bluetooth output, or one that never showed stereo, such as a single earpiece.</summary>
    Unknown,

    /// <summary>A2DP: stereo, good quality.</summary>
    Music,

    /// <summary>HFP: one channel, call quality.</summary>
    Call,
}

public interface IAudioDeviceManager
{
    /// <summary>Devices or defaults changed. Raised on a system thread.</summary>
    event Action? DevicesChanged;

    IReadOnlyList<AudioDeviceInfo> GetMicrophones();

    IReadOnlyList<AudioDeviceInfo> GetOutputs();

    /// <summary>Maps a configured id ("default" included) to an active microphone, or null.</summary>
    AudioDeviceInfo? ResolveMicrophone(string configuredId);

    /// <summary>Other programs that record from any microphone at this moment.</summary>
    /// <remarks>An open Bluetooth microphone is what switches a classic headset from A2DP to HFP.</remarks>
    IReadOnlyCollection<MicrophoneUser> GetMicrophoneUsers();

    /// <summary>The profile the headset link really uses. It returns to music seconds after the microphone is closed.</summary>
    HeadsetProfile GetHeadsetProfile();
}

public interface IAudioEndpoint : IDisposable
{
    string Id { get; }

    /// <summary>False for Bluetooth, where every volume step is a radio command and is rounded late and coarsely.</summary>
    bool CanFade { get; }

    float Volume { get; set; }

    bool Muted { get; set; }
}

public interface IAudioSession : IDisposable
{
    /// <summary>Identifies this one running stream group.</summary>
    string InstanceId { get; }

    /// <summary>Survives an application restart; Windows stores the session's mute state under it.</summary>
    string PersistentId { get; }

    /// <summary>Process name without extension, or <see cref="KnownApplications.SystemSounds"/>.</summary>
    string Application { get; }

    bool Muted { get; set; }

    /// <summary>0..1, relative to the volume of the output. Windows stores it per application, like the mute.</summary>
    float Volume { get; set; }
}

public interface IAudioOutputs
{
    /// <summary>An application opened a new session. Raised on a system thread.</summary>
    event Action? SessionCreated;

    /// <summary>Active endpoints to act on. "default" covers the multimedia and the communications default.</summary>
    IReadOnlyList<IAudioEndpoint> OpenTargets(string configuredId);

    /// <summary>Returns null when the endpoint is not active.</summary>
    IAudioEndpoint? OpenEndpoint(string id);

    IReadOnlyList<IAudioSession> OpenSessions(string endpointId);
}

/// <summary>The programs that run at this moment, as process names without ".exe".</summary>
public interface IRunningApplications
{
    IReadOnlyCollection<string> GetNames();
}

/// <summary>Players that report what they play to Windows. Neither method throws.</summary>
public interface IMediaPlayback
{
    /// <summary>Pauses what plays now, for the applications <paramref name="include"/> accepts.</summary>
    void Pause(Func<string, bool> include);

    /// <summary>Starts again what <see cref="Pause"/> paused, also in an earlier run of this program.</summary>
    void Resume();
}

public static class MediaApplications
{
    /// <summary>The name application rules use, from the id Windows gives a player.</summary>
    /// <remarks>Firefox reports a hash instead of a name, so rules cannot select it directly.</remarks>
    public static string Name(string appUserModelId) =>
        ApplicationRules.CleanName(appUserModelId[(appUserModelId.LastIndexOf('!') + 1)..]);

    /// <summary>
    /// True when Windows reports a bare hexadecimal installation hash instead of a process name (as Firefox does).
    /// </summary>
    public static bool IsOpaqueHash(string name) =>
        name.Length >= 12 && name.All(Uri.IsHexDigit);
}

public static class KnownApplications
{
    public const string SystemSounds = "System Sounds";

    /// <summary>Process names of common call programs. Calls in a browser cannot be told from dictation.</summary>
    public static IReadOnlyList<string> Calls { get; } =
    [
        "ms-teams", "Teams", "Zoom", "Discord", "DiscordPTB", "DiscordCanary", "Skype", "slack", "WhatsApp", "WhatsApp.Root",
        "Telegram", "Signal", "CiscoCollabHost", "Webex", "RingCentral",
    ];

    /// <summary>Recording in one of these may be a call or a dictation; only the user knows which.</summary>
    public static IReadOnlyList<string> Browsers { get; } = ["chrome", "msedge", "firefox", "brave", "opera", "vivaldi"];

    public static IReadOnlyList<string> Defaults { get; } = ["Spotify", "chrome", "msedge", "firefox", "brave", "vlc"];
}

public class AudioDeviceException : Exception
{
    public AudioDeviceException(string message, bool accessDenied = false, Exception? inner = null)
        : base(message, inner) => AccessDenied = accessDenied;

    public bool AccessDenied { get; }
}

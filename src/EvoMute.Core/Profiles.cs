using System.Text.Json;
using System.Text.Json.Serialization;

namespace EvoMute.Core;

/// <summary>The part of the settings that changes with the profile.</summary>
public sealed record ProfileSettings
{
    public string MicrophoneDeviceId { get; init; } = AppSettings.DefaultDevice;
    public string OutputDeviceId { get; init; } = AppSettings.DefaultDevice;
    public MuteTrigger Trigger { get; init; } = MuteTrigger.Speech;
    public MuteMode MuteMode { get; init; } = MuteMode.CompleteSilence;
    public bool PauseMedia { get; init; }
    public double VoiceSensitivity { get; init; } = 0.5;
    public int MinimumLevelDb { get; init; } = -60;
    public bool OnlyWhenMicrophoneInUse { get; init; } = true;
    public int SpeechActivationMs { get; init; } = 60;
    public int SpeechReleaseMs { get; init; } = 1200;
    public int MutedVolumePercent { get; init; }
    public int RestoreFadeMs { get; init; } = 150;
    public bool PauseDuringCalls { get; init; } = true;
    public IReadOnlyList<string> CallApplications { get; init; } = KnownApplications.Calls;
    public IReadOnlyList<ApplicationRule> Rules { get; init; } = [];

    public static ProfileSettings From(AppSettings s) => new()
    {
        MicrophoneDeviceId = s.MicrophoneDeviceId,
        OutputDeviceId = s.OutputDeviceId,
        Trigger = s.Trigger,
        MuteMode = s.MuteMode,
        PauseMedia = s.PauseMedia,
        VoiceSensitivity = s.VoiceSensitivity,
        MinimumLevelDb = s.MinimumLevelDb,
        OnlyWhenMicrophoneInUse = s.OnlyWhenMicrophoneInUse,
        SpeechActivationMs = s.SpeechActivationMs,
        SpeechReleaseMs = s.SpeechReleaseMs,
        MutedVolumePercent = s.MutedVolumePercent,
        RestoreFadeMs = s.RestoreFadeMs,
        PauseDuringCalls = s.PauseDuringCalls,
        CallApplications = s.CallApplications,
        Rules = s.Rules,
    };

    public AppSettings ApplyTo(AppSettings s) => s with
    {
        MicrophoneDeviceId = MicrophoneDeviceId,
        OutputDeviceId = OutputDeviceId,
        Trigger = Trigger,
        MuteMode = MuteMode,
        PauseMedia = PauseMedia,
        VoiceSensitivity = VoiceSensitivity,
        MinimumLevelDb = MinimumLevelDb,
        OnlyWhenMicrophoneInUse = OnlyWhenMicrophoneInUse,
        SpeechActivationMs = SpeechActivationMs,
        SpeechReleaseMs = SpeechReleaseMs,
        MutedVolumePercent = MutedVolumePercent,
        RestoreFadeMs = RestoreFadeMs,
        PauseDuringCalls = PauseDuringCalls,
        CallApplications = CallApplications,
        Rules = Rules,
    };

    public bool ValueEquals(ProfileSettings other) =>
        MicrophoneDeviceId == other.MicrophoneDeviceId
        && OutputDeviceId == other.OutputDeviceId
        && Trigger == other.Trigger
        && MuteMode == other.MuteMode
        && PauseMedia == other.PauseMedia
        && VoiceSensitivity.Equals(other.VoiceSensitivity)
        && MinimumLevelDb == other.MinimumLevelDb
        && OnlyWhenMicrophoneInUse == other.OnlyWhenMicrophoneInUse
        && SpeechActivationMs == other.SpeechActivationMs
        && SpeechReleaseMs == other.SpeechReleaseMs
        && MutedVolumePercent == other.MutedVolumePercent
        && RestoreFadeMs == other.RestoreFadeMs
        && PauseDuringCalls == other.PauseDuringCalls
        && CallApplications.SequenceEqual(other.CallApplications, StringComparer.OrdinalIgnoreCase)
        && Rules.SequenceEqual(other.Rules);

    // The same limits as for the settings themselves.
    internal ProfileSettings Normalize() =>
        From(ApplyTo(new AppSettings { SettingsVersion = AppSettings.CurrentVersion }).NormalizeValues());
}

/// <summary>How a profile relates to the built-in Default profile.</summary>
public enum ProfileConfigurationState
{
    /// <summary>The built-in Default profile.</summary>
    Default,
    /// <summary>Never activated or saved; inherits Default when first used.</summary>
    Unconfigured,
    /// <summary>Saved or active, but all settings match Default.</summary>
    SameAsDefault,
    /// <summary>Differs from Default in at least one setting.</summary>
    Customized,
}

public sealed record Profile
{
    public const string Default = "Default";

    /// <summary>Always present, in this order; they cannot be removed or renamed.</summary>
    public static IReadOnlyList<string> BuiltIn { get; } = [Default, "Gaming", "Work", "Meetings", "Streaming"];

    public string Name { get; init; } = "";

    /// <summary>Programs whose running activates the profile; names or patterns as in application rules.</summary>
    public IReadOnlyList<string> Applications { get; init; } = [];

    /// <summary>
    /// Null until the profile was used; it then starts like Default. Stale for the active profile, whose values are the
    /// settings themselves.
    /// </summary>
    public ProfileSettings? Settings { get; init; }

    public static bool IsBuiltIn(string name) => BuiltIn.Contains(name, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The settings at the top level always are those of <see cref="ActiveProfile"/>, so everything that edits settings edits
/// the active profile. All operations return the same instance when there is nothing to do.
/// </summary>
public sealed partial record AppSettings
{
    public IReadOnlyList<Profile> Profiles { get; init; } = [];
    public string ActiveProfile { get; init; } = Profile.Default;

    /// <summary>The profile every start begins with.</summary>
    public string DefaultProfile { get; init; } = Profile.Default;

    public Profile? FindProfile(string name) =>
        Profiles.FirstOrDefault(p => p.Name.Equals(name?.Trim(), StringComparison.OrdinalIgnoreCase));

    private bool IsActiveProfile(Profile profile) => profile.Name.Equals(ActiveProfile, StringComparison.OrdinalIgnoreCase);

    public ProfileSettings SettingsOf(Profile profile) =>
        IsActiveProfile(profile) ? ProfileSettings.From(this)
        : profile.Settings
            ?? (FindProfile(Profile.Default) is { } standard && standard.Name != profile.Name
                ? SettingsOf(standard)
                : ProfileSettings.From(this));

    public ProfileConfigurationState GetConfigurationState(Profile profile)
    {
        if (profile.Name.Equals(Profile.Default, StringComparison.OrdinalIgnoreCase))
        {
            return ProfileConfigurationState.Default;
        }

        if (!IsActiveProfile(profile) && profile.Settings is null)
        {
            return ProfileConfigurationState.Unconfigured;
        }

        var baseline = FindProfile(Profile.Default) is { } standard
            ? SettingsOf(standard)
            : ProfileSettings.From(this);
        return SettingsOf(profile).ValueEquals(baseline)
            ? ProfileConfigurationState.SameAsDefault
            : ProfileConfigurationState.Customized;
    }

    public AppSettings SwitchProfile(string name)
    {
        if (FindProfile(name) is not { } target || IsActiveProfile(target))
        {
            return this;
        }

        var values = SettingsOf(target);
        return values.ApplyTo(this) with
        {
            ActiveProfile = target.Name,
            Profiles = [.. Profiles.Select(p => IsActiveProfile(p) ? p with { Settings = ProfileSettings.From(this) } : p)],
        };
    }

    public AppSettings AddProfile(string name) =>
        string.IsNullOrWhiteSpace(name)
            ? this
            : this with { Profiles = [.. Profiles, new Profile { Name = FreeName(name), Settings = ProfileSettings.From(this) }] };

    public AppSettings DuplicateProfile(string source, string name) =>
        FindProfile(source) is not { } profile || string.IsNullOrWhiteSpace(name)
            ? this
            // Without the programs: two profiles for the same one could never both be activated.
            : this with { Profiles = [.. Profiles, new Profile { Name = FreeName(name), Settings = SettingsOf(profile) }] };

    public AppSettings RemoveProfile(string name)
    {
        if (FindProfile(name) is not { } profile || Profile.IsBuiltIn(profile.Name))
        {
            return this;
        }

        var left = IsActiveProfile(profile) ? SwitchProfile(Profile.Default) : this;
        return left with
        {
            Profiles = [.. left.Profiles.Where(p => p.Name != profile.Name)],
            DefaultProfile = left.DefaultProfile == profile.Name ? Profile.Default : left.DefaultProfile,
        };
    }

    public AppSettings RenameProfile(string name, string newName)
    {
        if (FindProfile(name) is not { } profile || Profile.IsBuiltIn(profile.Name)
            || string.IsNullOrWhiteSpace(newName) || newName.Trim() == profile.Name)
        {
            return this;
        }

        var free = newName.Trim().Equals(profile.Name, StringComparison.OrdinalIgnoreCase) ? newName.Trim() : FreeName(newName);
        return this with
        {
            Profiles = [.. Profiles.Select(p => p.Name == profile.Name ? p with { Name = free } : p)],
            ActiveProfile = ActiveProfile == profile.Name ? free : ActiveProfile,
            DefaultProfile = DefaultProfile == profile.Name ? free : DefaultProfile,
        };
    }

    public AppSettings AssignApplications(string name, IReadOnlyList<string> applications) =>
        FindProfile(name) is not { } profile
            ? this
            : this with
            {
                Profiles = [.. Profiles.Select(p => p.Name == profile.Name ? p with { Applications = CleanNames(applications) } : p)],
            };

    public AppSettings SetDefaultProfile(string name) =>
        FindProfile(name) is { } profile ? this with { DefaultProfile = profile.Name } : this;

    /// <summary>Adds the profile under a free name; nothing is replaced.</summary>
    public AppSettings ImportProfile(Profile profile) => this with
    {
        Profiles = [.. Profiles, profile with { Name = FreeName(profile.Name) }],
    };

    private string FreeName(string wanted)
    {
        var name = wanted.Trim();
        for (var number = 2; FindProfile(name) is not null; number++)
        {
            name = $"{wanted.Trim()} ({number})";
        }

        return name;
    }

    // Built-in profiles first and always there; a name is used once.
    private static Profile[] CleanProfiles(IReadOnlyList<Profile>? profiles)
    {
        var named = (profiles ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p?.Name))
            .Select(p => p with
            {
                Name = p.Name.Trim(),
                Applications = CleanNames(p.Applications),
                Settings = p.Settings?.Normalize(),
            })
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return
        [
            .. Profile.BuiltIn.Select(builtIn =>
                named.Find(p => p.Name.Equals(builtIn, StringComparison.OrdinalIgnoreCase)) is { } found
                    ? found with { Name = builtIn }
                    : new Profile { Name = builtIn }),
            .. named.Where(p => !Profile.IsBuiltIn(p.Name)),
        ];
    }
}

/// <summary>
/// Decides which profile automation wants. Priorities: a choice made by the user holds as long as the programs that asked
/// for something else keep running; otherwise a running program's profile wins over the chosen one, the profile listed
/// first over the others; when the programs end, the profile in use before them returns.
/// </summary>
public sealed class ProfileSelector
{
    private string? _wanted;      // the profile of the running programs
    private string? _previous;    // to return to
    private string? _requested;   // asked for, not yet applied
    private string? _seen;
    private bool _overridden;

    /// <returns>The profile to switch to, or null.</returns>
    public string? Next(AppSettings settings, IReadOnlyCollection<string> running)
    {
        var active = settings.ActiveProfile;
        var chosenByUser = _seen is not null
            && !string.Equals(active, _seen, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(active, _requested, StringComparison.OrdinalIgnoreCase);
        _seen = active;
        if (string.Equals(active, _requested, StringComparison.OrdinalIgnoreCase))
        {
            _requested = null;
        }

        var wanted = settings.Profiles.FirstOrDefault(p => p.Applications.Any(
            pattern => running.Any(name => ApplicationRules.Matches(pattern, name))))?.Name;
        if (chosenByUser && _wanted is not null)
        {
            _overridden = true;
        }

        if (!string.Equals(wanted, _wanted, StringComparison.OrdinalIgnoreCase))
        {
            if (_wanted is null)
            {
                _previous = active;
            }

            var back = wanted is null && !_overridden ? _previous : null;
            _wanted = wanted;
            _overridden = false;
            _requested = wanted ?? back;
            if (back is not null)
            {
                _requested = settings.FindProfile(back)?.Name ?? settings.DefaultProfile;
            }
        }
        else if (chosenByUser)
        {
            _requested = null;
        }

        return _requested is not null && !string.Equals(_requested, active, StringComparison.OrdinalIgnoreCase) ? _requested : null;
    }
}

/// <summary>A profile as a file to share or keep.</summary>
public static class ProfileFile
{
    private const string Format = "evomute-profile";
    private const int MaxBytes = 1024 * 1024;

    public static byte[] Write(AppSettings settings, string name)
    {
        var profile = settings.FindProfile(name) ?? throw new ArgumentException("No such profile", nameof(name));
        var document = new ProfileDocument(Format, 1, profile with { Settings = settings.SettingsOf(profile) });
        return JsonSerializer.SerializeToUtf8Bytes(document, CoreJsonContext.Default.ProfileDocument);
    }

    /// <returns>Null if the content is no profile of a known version.</returns>
    public static Profile? Read(byte[] content)
    {
        if (content.Length > MaxBytes)
        {
            return null;
        }

        try
        {
            var document = JsonSerializer.Deserialize(content, CoreJsonContext.Default.ProfileDocument);
            return document is { Format: Format, Version: 1, Profile: { } profile } && !string.IsNullOrWhiteSpace(profile.Name)
                ? profile with { Settings = profile.Settings?.Normalize() }
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

internal sealed record ProfileDocument(string? Format, int Version, Profile? Profile);

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace EvoMute.Core;

public enum MuteMode
{
    CompleteSilence,
    ApplicationMuting,
    AudioDucking,
}

public enum MuteTrigger
{
    Speech,
    HeadsetCallMode,
}

public sealed partial record AppSettings
{
    public const string DefaultDevice = "default";
    public const int CurrentVersion = 3;

    /// <summary>Version 1 files (1.0.0) have no such value and are upgraded in <see cref="Normalize"/>.</summary>
    public int SettingsVersion { get; init; } = 1;

    public bool Enabled { get; init; } = true;
    public bool StartWithWindows { get; init; } = true;
    public bool StartMinimized { get; init; } = true;
    public string MicrophoneDeviceId { get; init; } = DefaultDevice;
    public string OutputDeviceId { get; init; } = DefaultDevice;
    public MuteTrigger Trigger { get; init; } = MuteTrigger.Speech;
    public MuteMode MuteMode { get; init; } = MuteMode.CompleteSilence;
    /// <summary>Pause the players as well, and start them again when the audio is restored.</summary>
    public bool PauseMedia { get; init; }

    public double VoiceSensitivity { get; init; } = 0.5;

    /// <summary>Anything quieter never counts as speech, whatever the detector says.</summary>
    public int MinimumLevelDb { get; init; } = -60;

    /// <summary>
    /// Keep the microphone closed until another application uses one. On by default: measured on a real headset, a person
    /// who was not dictating still caused about two mutes a minute by talking and by short sounds.
    /// </summary>
    public bool OnlyWhenMicrophoneInUse { get; init; } = true;

    public int SpeechActivationMs { get; init; } = 60;
    public int SpeechReleaseMs { get; init; } = 1200;
    public int MutedVolumePercent { get; init; }
    public int RestoreFadeMs { get; init; } = 150;
    public bool ShowNotifications { get; init; } = true;

    /// <summary>Do nothing while one of <see cref="CallApplications"/> records, or the other person would be muted too.</summary>
    public bool PauseDuringCalls { get; init; } = true;
    public IReadOnlyList<string> CallApplications { get; init; } = KnownApplications.Calls;

    /// <summary>Ask whether it is a call when a browser records and the sound is muted.</summary>
    public bool AskAboutBrowserCalls { get; init; } = true;

    /// <summary>Show the pages and sliders that most people never need.</summary>
    public bool ShowAdvanced { get; init; }

    /// <summary>The three questions of the first start still wait for an answer.</summary>
    public bool OnboardingPending { get; init; }
    public IReadOnlyList<ApplicationRule> Rules { get; init; } = [];

    /// <summary>The names with an <see cref="RulePolicy.Exclude"/> rule. Setting it replaces those rules.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> ExcludedApplications
    {
        get => [.. Rules.Where(r => r is { Policy: RulePolicy.Exclude, Enabled: true }).Select(r => r.Application)];
        init => Rules = WithExcluded(WithoutUnlisted(Rules, CleanNames(value)), value);
    }

    /// <summary>The list of versions 1 and 2, only read; <see cref="Normalize"/> turns it into rules.</summary>
    [JsonPropertyName("excludedApplications")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? LegacyExcluded { get; init; }
    public string GlobalHotkey { get; init; } = "Ctrl+Alt+M";

    /// <summary>"auto" or the code of a language file, such as "pl".</summary>
    public string Language { get; init; } = "auto";

    public UpdateMode UpdateMode { get; init; } = UpdateMode.NotifyOnly;
    public UpdateChannel UpdateChannel { get; init; } = UpdateChannel.Stable;

    /// <summary>Returns a copy in which every hand-edited value is inside its supported range.</summary>
    public AppSettings Normalize()
    {
        var profiles = CleanProfiles(Profiles);
        string Existing(string? name) =>
            profiles.FirstOrDefault(p => p.Name.Equals(name?.Trim(), StringComparison.OrdinalIgnoreCase))?.Name ?? Profile.Default;

        return NormalizeValues() with
        {
            Profiles = profiles,
            ActiveProfile = Existing(ActiveProfile),
            DefaultProfile = Existing(DefaultProfile),
        };
    }

    internal AppSettings NormalizeValues() => this with
    {
        MicrophoneDeviceId = string.IsNullOrWhiteSpace(MicrophoneDeviceId) ? DefaultDevice : MicrophoneDeviceId,
        OutputDeviceId = string.IsNullOrWhiteSpace(OutputDeviceId) ? DefaultDevice : OutputDeviceId,
        Trigger = Enum.IsDefined(Trigger) ? Trigger : MuteTrigger.Speech,
        MuteMode = Enum.IsDefined(MuteMode) ? MuteMode : MuteMode.CompleteSilence,
        SettingsVersion = CurrentVersion,

        // 0.65 was the default of 1.0.0 and muted on faint noises. A value the user chose is kept.
        VoiceSensitivity = SettingsVersion < 2 && VoiceSensitivity == 0.65 ? 0.5
            : double.IsFinite(VoiceSensitivity) ? Math.Clamp(VoiceSensitivity, 0.05, 0.95) : 0.5,
        MinimumLevelDb = Math.Clamp(MinimumLevelDb, -90, -20),
        SpeechActivationMs = Math.Clamp(SpeechActivationMs, 0, 1000),
        SpeechReleaseMs = Math.Clamp(SpeechReleaseMs, 100, 10_000),
        MutedVolumePercent = Math.Clamp(MutedVolumePercent, 0, 100),
        RestoreFadeMs = Math.Clamp(RestoreFadeMs, 0, 3000),
        Rules = ApplicationRules.Clean(LegacyExcluded is null ? Rules : WithExcluded(Rules, LegacyExcluded)),
        LegacyExcluded = null,
        CallApplications = CleanNames(CallApplications),
        GlobalHotkey = GlobalHotkey?.Trim() ?? "",
        Shortcuts = CleanShortcuts(Shortcuts),
        Theme = Enum.IsDefined(Theme) ? Theme : AppTheme.System,
        UpdateMode = Enum.IsDefined(UpdateMode) ? UpdateMode : UpdateMode.NotifyOnly,
        UpdateChannel = Enum.IsDefined(UpdateChannel) ? UpdateChannel : UpdateChannel.Stable,
        AccentColor = CleanColor(AccentColor),
        Language = string.IsNullOrWhiteSpace(Language) ? "auto" : Language.Trim(),
    };

    // A list of names knows nothing about priorities or other policies, so it must not destroy them.
    private static ApplicationRule[] WithExcluded(IEnumerable<ApplicationRule> rules, IReadOnlyList<string>? names)
    {
        var excluded = CleanNames(names);
        ApplicationRule[] kept =
        [
            .. rules.Select(r => r.Policy == RulePolicy.Exclude && Lists(excluded, r) ? r with { Enabled = true } : r),
        ];
        return
        [
            .. kept,
            .. excluded.Where(n => !kept.Any(r => Lists([n], r)))
                .Select(n => new ApplicationRule { Application = n, Policy = RulePolicy.Exclude }),
        ];
    }

    // A name taken off the list: its plain exclusion goes, one with a priority is only switched off.
    private static IEnumerable<ApplicationRule> WithoutUnlisted(IEnumerable<ApplicationRule> rules, string[] listed) =>
        rules.Where(r => r is not { Policy: RulePolicy.Exclude, Enabled: true, Priority: 0 } || Lists(listed, r))
            .Select(r => r is { Policy: RulePolicy.Exclude, Enabled: true } && !Lists(listed, r) ? r with { Enabled = false } : r);

    private static bool Lists(string[] names, ApplicationRule rule) =>
        names.Contains(ApplicationRules.CleanName(rule.Application), StringComparer.OrdinalIgnoreCase);

    private static string[] CleanNames(IReadOnlyList<string>? names) =>
    [
        .. (names ?? [])
            .Select(ApplicationRules.CleanName)
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(JournalDocument))]
[JsonSerializable(typeof(ProfileDocument))]
internal sealed partial class CoreJsonContext : JsonSerializerContext;

public static class AtomicFile
{
    /// <summary>Readers see either the old or the new content, also after a power loss.</summary>
    public static void Write(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = $"{path}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                WriteOnce(path, temp, content);
                return;
            }
            catch (Exception e) when (attempt < 4 && (e is IOException or UnauthorizedAccessException))
            {
                TryDelete(temp);
                Thread.Sleep(15); // virus scanners and indexers hold new files for a moment
            }
            catch
            {
                TryDelete(temp);
                throw;
            }
        }
    }

    public static void Delete(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Delete(path);
                return;
            }
            catch (Exception e) when (attempt < 4 && (e is IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(15);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best-effort cleanup of our temporary file.
        }
    }

    private static void WriteOnce(string path, string temp, byte[] content)
    {
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(content);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, path, overwrite: true);
    }
}

public static class AppPaths
{
    /// <summary>EVOMUTE_INSTANCE lets a test copy run next to the installed one without sharing its autostart entry.</summary>
    public static string InstanceName { get; } = NameOfInstance(Environment.GetEnvironmentVariable("EVOMUTE_INSTANCE"));

    /// <summary>Running under another name, beside a real installation.</summary>
    public static bool IsTestCopy => InstanceName != "EvoMute";

    /// <summary>
    /// Registry value names ignore case, so "evomute" is the installed program's autostart entry and has to be its
    /// instance too; a separate copy under that name would delete the entry. Only safe identifier characters are kept
    /// because the name is used in kernel object names and registry values.
    /// </summary>
    public static string NameOfInstance(string? custom)
    {
        if (string.IsNullOrWhiteSpace(custom))
        {
            return "EvoMute";
        }

        var trimmed = custom.Trim();
        if (trimmed.Equals("EvoMute", StringComparison.OrdinalIgnoreCase))
        {
            return "EvoMute";
        }

        var cleaned = new string([.. trimmed.Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')]);
        if (cleaned.Length == 0 || cleaned.Equals("EvoMute", StringComparison.OrdinalIgnoreCase))
        {
            return "EvoMute";
        }

        return cleaned.Length > 64 ? cleaned[..64] : cleaned;
    }

    /// <summary>EVOMUTE_DATA_DIR redirects all files, e.g. for tests.</summary>
    public static string DataDirectory { get; } =
        Environment.GetEnvironmentVariable("EVOMUTE_DATA_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EvoMute");

    /// <summary>The players that were paused and not yet started again.</summary>
    public static string MediaJournal => Path.Combine(DataDirectory, "paused.txt");

    /// <summary>Data of VoiceMute 1.x; null for test copies, which must not touch a real installation.</summary>
    public static string? LegacyDataDirectory { get; } =
        !IsTestCopy && Environment.GetEnvironmentVariable("EVOMUTE_DATA_DIR") is null or ""
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoiceMute")
            : null;

    public static string Settings => Path.Combine(DataDirectory, "settings.json");

    public static string Journal => Path.Combine(DataDirectory, "recovery.json");

    public static string Logs => Path.Combine(DataDirectory, "logs");
}

public sealed class SettingsService
{
    private readonly Lock _gate = new();
    private readonly string _path;
    private readonly ILogger<SettingsService> _logger;
    private volatile AppSettings _current;

    /// <summary>The file exists but could not be read; writing over it would lose everything in it.</summary>
    private bool _unread;

    public SettingsService(string path, ILogger<SettingsService> logger)
    {
        _path = path;
        _logger = logger;
        _current = Load();
    }

    public event Action<AppSettings>? Changed;

    /// <summary>No settings were found, so this is the first start.</summary>
    public bool IsFirstRun { get; private set; }

    /// <summary>The last change could not be written to disk.</summary>
    public bool SaveFailed { get; private set; }

    public AppSettings Current => _current;

    public void Update(Func<AppSettings, AppSettings> change)
    {
        AppSettings updated;
        lock (_gate)
        {
            if (_unread)
            {
                var loaded = Load();
                if (!_unread)
                {
                    _current = loaded;
                }
            }

            updated = change(_current).Normalize();
            _current = updated;
            Save();
        }

        Changed?.Invoke(updated);
    }

    /// <summary>
    /// Writes the defaults of a first start. Without the file every start would be a first one, with its window and
    /// its open microphone, until the user changes a setting. <see cref="IsFirstRun"/> stays true for this run.
    /// </summary>
    public void RecordFirstRun()
    {
        lock (_gate)
        {
            if (IsFirstRun && !File.Exists(_path))
            {
                _current = _current with { OnboardingPending = true };
                Save();
            }
        }
    }

    private void Save()
    {
        try
        {
            if (_unread)
            {
                throw new IOException("The settings file is still in use");
            }

            AtomicFile.Write(_path, JsonSerializer.SerializeToUtf8Bytes(_current, CoreJsonContext.Default.AppSettings));
            SaveFailed = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SaveFailed = true;
            _logger.LogError(e, "Settings could not be saved; the change applies to this run only");
        }
    }

    private AppSettings Load()
    {
        _unread = false;
        try
        {
            if (File.Exists(_path))
            {
                var settings = (Parse(ReadPatiently()) ?? new AppSettings()).Normalize();
                return settings.SwitchProfile(settings.DefaultProfile);
            }

            IsFirstRun = true;
        }
        catch (JsonException e)
        {
            _logger.LogWarning(e, "Settings are damaged; defaults are used and the file is kept as .bad");
            KeepCopy();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _unread = true;
            _logger.LogError(e, "Settings could not be read; defaults are used and the file is left alone");
        }

        return new AppSettings().Normalize();
    }

    /// <summary>A virus scanner or a backup may hold the file for a moment.</summary>
    private byte[] ReadPatiently()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllBytes(_path);
            }
            catch (IOException) when (attempt < 5)
            {
                Thread.Sleep(50);
            }
        }
    }

    /// <summary>A value that cannot be read, such as a choice added by a newer version, falls back to its default alone.</summary>
    private AppSettings? Parse(byte[] bytes)
    {
        JsonNode? root = null;
        var copied = false;
        for (var dropped = 0; ; dropped++)
        {
            try
            {
                return root is null
                    ? JsonSerializer.Deserialize(bytes, CoreJsonContext.Default.AppSettings)
                    : root.Deserialize(CoreJsonContext.Default.AppSettings);
            }
            catch (JsonException e) when (dropped < 20)
            {
                root ??= JsonNode.Parse(bytes); // throws for a file that is not JSON at all
                if (!Remove(root, e.Path))
                {
                    throw;
                }

                _logger.LogWarning("The setting {Path} cannot be read; its default is used, the file is kept as .bad", e.Path);
                if (!copied)
                {
                    KeepCopy();
                    copied = true;
                }
            }
        }
    }

    // Paths look like $.rules[0].policy
    private static bool Remove(JsonNode? node, string? path)
    {
        var steps = path?.Split(['.', '[', ']'], StringSplitOptions.RemoveEmptyEntries);
        if (steps is not ["$", .. var way, var last])
        {
            return false;
        }

        foreach (var step in way)
        {
            node = node switch
            {
                JsonObject o => o[step],
                JsonArray a when int.TryParse(step, out var i) && i < a.Count => a[i],
                _ => null,
            };
        }

        if (node is JsonArray list && int.TryParse(last, out var index) && index >= 0 && index < list.Count)
        {
            list.RemoveAt(index);
            return true;
        }

        return node is JsonObject target && target.Remove(last);
    }

    private void KeepCopy()
    {
        try
        {
            File.Copy(_path, _path + ".bad", overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "The settings file could not be copied");
        }
    }
}

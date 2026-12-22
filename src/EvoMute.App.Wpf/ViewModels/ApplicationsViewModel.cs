using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Desktop.ViewModels;

/// <summary>One application: its rule, or the default it gets without one.</summary>
public sealed partial class ApplicationRow : ObservableObject
{
    private readonly Action<ApplicationRow> _changed;
    private readonly Action<ApplicationRow> _removed;
    private ApplicationRule _rule;

    private readonly IconStore _icons;
    private readonly IDialogs _dialogs;

    internal ApplicationRow(
        ApplicationRule rule, bool hasRule, bool isRunning, IconStore icons, IDialogs dialogs,
        Action<ApplicationRow> changed, Action<ApplicationRow> removed)
    {
        _icons = icons;
        _dialogs = dialogs;
        _rule = rule;
        HasRule = hasRule;
        IsRunning = isRunning;
        _changed = changed;
        _removed = removed;
    }

    internal ApplicationRule Rule => _rule;

    public string Name => _rule.Application;

    public bool IsRunning { get; }

    // Every row has the same controls, so a screen reader needs to hear which application they belong to.
    public string PolicyName => Named("AppRules.Policy");

    public string VolumeName => Named("AppRules.Volume");

    public string EnabledName => Named("AppRules.Enabled");

    public string PriorityName => Named("AppRules.Priority");

    public string RemoveName => Named("AppRules.Remove");

    public string ChooseIconName => Named("AppRules.ChooseIcon");

    public string DefaultIconName => Named("AppRules.DefaultIcon");

    private string Named(string key) => $"{Name}: {Strings.Get(key)}";

    /// <summary>A PNG, or null; then <see cref="Letter"/> stands in.</summary>
    public byte[]? Icon => _icons.Get(Name);

    public string Letter => Name.TrimStart('*', ' ') is { Length: > 0 } text ? text[..1].ToUpperInvariant() : "?";

    public bool HasCustomIcon => _icons.HasCustom(Name);

    [RelayCommand]
    private void ChooseIcon()
    {
        if (_dialogs.ChooseOpenFile("PNG, ICO|*.png;*.ico") is not { } path)
        {
            return;
        }

        if (_icons.SetCustom(Name, path))
        {
            IconChanged();
        }
        else
        {
            _dialogs.Error(Strings.Get("AppRules.IconFailed"));
        }
    }

    [RelayCommand]
    private void DefaultIcon()
    {
        _icons.Reset(Name);
        IconChanged();
    }

    private void IconChanged()
    {
        OnPropertyChanged(nameof(Icon));
        OnPropertyChanged(nameof(HasCustomIcon));
    }

    public bool HasRule { get; private set; }

    public RulePolicy Policy
    {
        get => _rule.Policy;
        set => Change(_rule with { Policy = value });
    }

    public bool Enabled
    {
        get => _rule.Enabled;
        set => Change(_rule with { Enabled = value });
    }

    public int VolumePercent
    {
        get => _rule.VolumePercent;
        set => Change(_rule with { VolumePercent = value });
    }

    public int Priority
    {
        get => _rule.Priority;
        set => Change(_rule with { Priority = value });
    }

    public bool ShowVolume => Policy is RulePolicy.Duck or RulePolicy.Custom;

    [RelayCommand]
    private void Remove() => _removed(this);

    private void Change(ApplicationRule rule)
    {
        if (rule == _rule)
        {
            return;
        }

        _rule = rule;
        HasRule = true;
        OnPropertyChanged(string.Empty);
        _changed(this);
    }
}

/// <summary>Rules per application. Changes are saved by themselves after a short quiet time.</summary>
public sealed partial class ApplicationsViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settings;
    private readonly IAudioOutputs _outputs;
    private readonly IDialogs _dialogs;
    private readonly IDebouncer _debouncer;

    /// <summary>Changes not saved yet; null removes the rule.</summary>
    private readonly Dictionary<string, ApplicationRule?> _pending = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _running = [];
    private string _profile;
    private bool _disposed;

    private readonly IconStore _icons;

    public ApplicationsViewModel(
        SettingsService settings, IAudioOutputs outputs, IDialogs dialogs, IDebouncer debouncer, IconStore icons)
    {
        _icons = icons;
        _settings = settings;
        _outputs = outputs;
        _dialogs = dialogs;
        _debouncer = debouncer;
        _profile = settings.Current.ActiveProfile;
        settings.Changed += OnSettingsChanged;
        Rescan();
    }

    public ObservableCollection<ApplicationRow> Rows { get; } = [];

    public IReadOnlyList<Choice<RulePolicy>> Policies { get; private set; } = [];

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    [ObservableProperty]
    public partial string NewName { get; set; } = "";

    partial void OnSearchChanged(string value) => Load();

    /// <summary>Looks again for programs that have a sound session.</summary>
    [RelayCommand]
    private void Rescan()
    {
        var names = new List<string>();
        try
        {
            foreach (var endpoint in _outputs.OpenTargets(_settings.Current.OutputDeviceId))
            {
                foreach (var session in _outputs.OpenSessions(endpoint.Id))
                {
                    names.Add(session.Application);
                    session.Dispose();
                }

                endpoint.Dispose();
            }
        }
        catch (COMException)
        {
            // A device that disappears just now; the next rescan sees the rest.
        }

        _running = names;
        Load();
    }

    [RelayCommand]
    private void Add() => AddApplication(NewName);

    [RelayCommand]
    private void ChooseFile()
    {
        if (_dialogs.ChooseProgram() is { } path)
        {
            AddApplication(path);
        }
    }

    public void Flush()
    {
        _debouncer.Cancel();
        if (_pending.Count == 0)
        {
            return;
        }

        var rules = Shown();
        _pending.Clear();
        _settings.Update(s => s with { Rules = rules });
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Flush();
            _settings.Changed -= OnSettingsChanged;
        }
    }

    /// <summary>The saved rules with the changes that still wait, in their saved order.</summary>
    private List<ApplicationRule> Shown()
    {
        var rules = _settings.Current.Rules.ToList();
        foreach (var (name, rule) in _pending)
        {
            var at = rules.FindIndex(r => r.Application.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (rule is null)
            {
                if (at >= 0)
                {
                    rules.RemoveAt(at);
                }
            }
            else if (at >= 0)
            {
                rules[at] = rule;
            }
            else
            {
                rules.Add(rule);
            }
        }

        return rules;
    }

    private void Load()
    {
        Policies = [.. Enum.GetValues<RulePolicy>().Select(p => new Choice<RulePolicy>(p, Strings.Get("Policy." + p)))];
        var rules = Shown().ToDictionary(r => r.Application, StringComparer.OrdinalIgnoreCase);
        var names = rules.Keys
            .Concat(_running)
            .Append(KnownApplications.SystemSounds)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(n => n.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase);
        Rows.Clear();
        foreach (var name in names)
        {
            var saved = rules.GetValueOrDefault(name);
            Rows.Add(new ApplicationRow(
                saved ?? new ApplicationRule { Application = name },
                saved is not null,
                _running.Contains(name, StringComparer.OrdinalIgnoreCase),
                _icons,
                _dialogs,
                OnRowChanged,
                OnRowRemoved));
        }

        OnPropertyChanged(nameof(Policies));
    }

    private void AddApplication(string text)
    {
        var name = ApplicationRules.CleanName(text);
        if (name.Length == 0)
        {
            return;
        }

        if (!Shown().Exists(r => r.Application.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            Queue(name, new ApplicationRule { Application = name });
        }

        NewName = "";
        Search = "";
        Load();
    }

    private void OnRowChanged(ApplicationRow row) => Queue(row.Name, row.Rule);

    private void OnRowRemoved(ApplicationRow row)
    {
        Queue(row.Name, null);
        Load();
    }

    private void Queue(string name, ApplicationRule? rule)
    {
        _pending[name] = rule;
        _debouncer.Schedule(Flush);
    }

    // Saving its own changes needs no reload, which would close an open drop-down.
    private void OnSettingsChanged(AppSettings settings)
    {
        if (settings.ActiveProfile != _profile)
        {
            // What still waits belongs to the profile that was just left.
            _profile = settings.ActiveProfile;
            _debouncer.Cancel();
            _pending.Clear();
            Load();
            return;
        }

        var shown = Rows.Where(r => r.HasRule).Select(r => r.Rule).ToList();
        var saved = settings.Rules.Where(r => shown.Exists(s => s.Application.Equals(r.Application, StringComparison.OrdinalIgnoreCase))).ToList();
        if (saved.Count != shown.Count || shown.Exists(s => !saved.Contains(s)) || (Search.Length == 0 && settings.Rules.Count != shown.Count))
        {
            Load();
        }
    }
}

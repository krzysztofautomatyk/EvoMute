using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Desktop.ViewModels;

public enum ApplicationSort
{
    Name,
    Sound,
    Policy,
}

public enum ApplicationFilter
{
    All,
    WithSound,
    WithRule,
    NotRunning,
    Protected,
}

/// <summary>One application: its rule, or the default it gets without one.</summary>
public sealed partial class ApplicationRow : ObservableObject
{
    private readonly Action<ApplicationRow> _changed;
    private readonly Action<ApplicationRow> _removed;
    private ApplicationRule _rule;

    private readonly IconStore _icons;
    private readonly IDialogs _dialogs;

    internal ApplicationRow(
        ApplicationRule rule, bool hasRule, int? soundPercent, bool processRuns, IconStore icons, IDialogs dialogs,
        Action<ApplicationRow> changed, Action<ApplicationRow> removed)
    {
        _icons = icons;
        _dialogs = dialogs;
        _rule = rule;
        HasRule = hasRule;
        _soundPercent = soundPercent;
        ProcessRuns = processRuns;
        _changed = changed;
        _removed = removed;
    }

    internal ApplicationRule Rule => _rule;

    public string Name => _rule.Application;

    /// <summary>The name its maker gave the program, or the process name while that is not known.</summary>
    public string Title => Name == KnownApplications.SystemSounds ? Strings.Get("AppRules.SystemSounds") : _icons.TitleOf(Name, IsRunning || ProcessRuns) ?? Name;

    /// <summary>What it does now, with the process name when the title hides it.</summary>
    public string Detail => Title.Equals(Name, StringComparison.OrdinalIgnoreCase) || Name == KnownApplications.SystemSounds
        ? Status
        : $"{Name} · {Status}";

    private readonly int? _soundPercent;

    /// <summary>Has a sound session now.</summary>
    public bool IsRunning => _soundPercent is not null;

    public bool ProcessRuns { get; }

    public string Status => _soundPercent is { } level
        ? Strings.Format("AppRules.HasSound", level)
        : Name == KnownApplications.SystemSounds ? Strings.Get("AppRules.NoSoundNow")
        : Strings.Get(ProcessRuns ? "AppRules.Silent" : "AppRules.NotRunning");

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    public string SelectName => Named("AppRules.Select");

    public string DetailsName => Named("AppRules.Details");

    // Every row has the same controls, so a screen reader needs to hear which application they belong to.
    public string PolicyName => Named("AppRules.Policy");

    public string VolumeName => Named("AppRules.Volume");

    public string EnabledName => Named("AppRules.Enabled");

    public string PriorityName => Named("AppRules.Priority");

    public string RemoveName => Named("AppRules.Remove");

    public string ChooseIconName => Named("AppRules.ChooseIcon");

    public string DefaultIconName => Named("AppRules.DefaultIcon");

    private string Named(string key) => $"{Title}: {Strings.Get(key)}";

    /// <summary>A PNG, or null; then <see cref="Letter"/> stands in.</summary>
    public byte[]? Icon => _icons.Get(Name);

    public string Letter => Title.TrimStart('*', ' ') is { Length: > 0 } text ? text[..1].ToUpperInvariant() : "?";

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
    private readonly IRunningApplications _processes;

    /// <summary>Changes not saved yet; null removes the rule.</summary>
    private readonly Dictionary<string, ApplicationRule?> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _sound = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyCollection<string> _running = [];
    private string _profile;
    private bool _disposed;

    private readonly IconStore _icons;

    public ApplicationsViewModel(
        SettingsService settings, IAudioOutputs outputs, IRunningApplications processes, IDialogs dialogs,
        IDebouncer debouncer, IconStore icons)
    {
        _icons = icons;
        _settings = settings;
        _outputs = outputs;
        _processes = processes;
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

    [ObservableProperty]
    public partial ApplicationSort Sort { get; set; }

    [ObservableProperty]
    public partial ApplicationFilter Filter { get; set; }

    public IReadOnlyList<Choice<ApplicationSort>> Sorts { get; private set; } = [];

    public IReadOnlyList<Choice<ApplicationFilter>> Filters { get; private set; } = [];

    /// <summary>Rules belong to the active profile.</summary>
    public string ProfileText => Strings.Format("AppRules.Profile", ProfileRow.Label(_profile));

    public bool HasSelection => Rows.Any(r => r.IsSelected);

    public string SelectionText => Strings.Format("AppRules.Selected", Rows.Count(r => r.IsSelected));

    public bool IsEmpty => Rows.Count == 0;

    /// <summary>Why the list is empty.</summary>
    public string EmptyText => Strings.Get(Search.Trim().Length > 0 || Filter != ApplicationFilter.All ? "AppRules.NoMatch" : "AppRules.None");

    /// <summary>The boxes for choosing several programs are shown.</summary>
    [ObservableProperty]
    public partial bool IsSelecting { get; set; }

    /// <summary>The line for a new rule is shown.</summary>
    [ObservableProperty]
    public partial bool IsAdding { get; set; }

    // A selection nobody sees must not be changed by the next command.
    partial void OnIsSelectingChanged(bool value)
    {
        if (!value)
        {
            ClearSelection();
        }
    }

    partial void OnSearchChanged(string value) => Load();

    partial void OnSortChanged(ApplicationSort value) => Load();

    partial void OnFilterChanged(ApplicationFilter value) => Load();

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var row in Rows)
        {
            row.IsSelected = true;
        }
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var row in Rows)
        {
            row.IsSelected = false;
        }
    }

    // Only what is in the list is changed: nothing hidden by the search or the filter.
    [RelayCommand]
    private void ApplyToSelected(RulePolicy policy)
    {
        foreach (var row in Rows.Where(r => r.IsSelected))
        {
            Queue(row.Name, row.Rule with { Policy = policy });
        }

        Load();
    }

    [RelayCommand]
    private void ResetSelected()
    {
        var count = Rows.Count(r => r.IsSelected && r.HasRule);
        if (count == 0 || !_dialogs.Confirm(Strings.Format("AppRules.ConfirmReset", count), Strings.Get("AppRules.Reset")))
        {
            return;
        }

        foreach (var row in Rows.Where(r => r.IsSelected && r.HasRule))
        {
            Queue(row.Name, null);
        }

        Load();
    }

    /// <summary>Looks again for programs that have a sound session.</summary>
    [RelayCommand]
    private void Rescan()
    {
        _sound.Clear();
        try
        {
            foreach (var endpoint in _outputs.OpenTargets(_settings.Current.OutputDeviceId))
            {
                using (endpoint)
                {
                    var sessions = _outputs.OpenSessions(endpoint.Id);
                    try
                    {
                        foreach (var session in sessions)
                        {
                            _sound.TryAdd(session.Application, (int)Math.Round(session.Volume * 100));
                        }
                    }
                    finally
                    {
                        foreach (var session in sessions)
                        {
                            session.Dispose();
                        }
                    }
                }
            }
        }
        catch (COMException)
        {
            // A device that disappears just now; the next rescan sees the rest.
        }

        _running = _processes.GetNames();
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
        Sorts = [.. Enum.GetValues<ApplicationSort>().Select(v => new Choice<ApplicationSort>(v, Strings.Get("AppRules.Sort." + v)))];
        Filters = [.. Enum.GetValues<ApplicationFilter>().Select(v => new Choice<ApplicationFilter>(v, Strings.Get("AppRules.Filter." + v)))];
        var rows = rules.Keys
            .Concat(_sound.Keys)
            .Append(KnownApplications.SystemSounds)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => Row(name, rules.GetValueOrDefault(name)))
            .Where(row => row.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)
                || row.Title.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(row => Filter switch
            {
                ApplicationFilter.WithSound => row.IsRunning,
                ApplicationFilter.WithRule => row.HasRule,
                ApplicationFilter.NotRunning => row.HasRule && !row.IsRunning && !row.ProcessRuns,
                ApplicationFilter.Protected => row is { HasRule: true, Enabled: true, Policy: RulePolicy.Exclude or RulePolicy.Suspend },
                _ => true,
            })
            .OrderBy(row => Sort switch
            {
                ApplicationSort.Sound => row.IsRunning ? 0 : row.ProcessRuns ? 1 : 2,
                ApplicationSort.Policy => (int)row.Policy,
                _ => 0,
            })
            .ThenBy(row => row.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        // A rebuilt row keeps what the user did with it.
        var before = Rows.ToDictionary(r => r.Name, StringComparer.OrdinalIgnoreCase);
        Rows.Clear();
        foreach (var row in rows)
        {
            if (before.TryGetValue(row.Name, out var old))
            {
                row.IsSelected = old.IsSelected;
                row.IsExpanded = old.IsExpanded;
            }

            row.PropertyChanged += OnRowProperty;
            Rows.Add(row);
        }

        OnPropertyChanged(nameof(Policies));
        OnPropertyChanged(nameof(Sorts));
        OnPropertyChanged(nameof(Filters));
        OnPropertyChanged(nameof(ProfileText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
        OnSelectionChanged();
    }

    private ApplicationRow Row(string name, ApplicationRule? saved) => new(
        saved ?? new ApplicationRule { Application = name },
        saved is not null,
        _sound.TryGetValue(name, out var level) ? level : null,
        _running.Any(process => ApplicationRules.Matches(name, process)),
        _icons,
        _dialogs,
        OnRowChanged,
        OnRowRemoved);

    private void OnRowProperty(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ApplicationRow.IsSelected))
        {
            OnSelectionChanged();
        }
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionText));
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
        IsAdding = false;
        Search = "";
        Filter = ApplicationFilter.All;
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

using System.Collections.ObjectModel;
using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Desktop.ViewModels;

/// <summary>One mute in the history: when, why, and how it ended.</summary>
public sealed record ActivityRow(MuteReason Reason, string Time, string Cause, string Result)
{
    /// <summary>What a screen reader says for the entry.</summary>
    public override string ToString() => $"{Time}, {Cause}, {Result}";
}

public sealed partial class SettingsViewModel
{
    private IReadOnlyList<MuteEvent>? _shownEvents;
    private string _shownLanguage = "";

    /// <summary>The latest mutes since the start, the newest first.</summary>
    public ObservableCollection<ActivityRow> Activity { get; } = [];

    public bool HasActivity => Activity.Count > 0;

    public bool HasNoActivity => !HasActivity;

    /// <summary>Nothing happened yet, or only things of another cause.</summary>
    public string NoActivityText => Strings.Get(_shownEvents is { Count: > 0 } ? "Activity.NoneOfCause" : "Activity.None");

    public IReadOnlyList<Choice<MuteReason?>> ActivityFilters { get; private set; } = [];

    /// <summary>Null shows every cause.</summary>
    public MuteReason? ActivityFilter
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                _shownEvents = null;
                OnPropertyChanged();
                ShowActivity(_controller.Status.RecentMutes);
            }
        }
    }

    private void ShowActivity(IReadOnlyList<MuteEvent> events)
    {
        // The language is part of the texts, so a change of it rewrites the list too.
        var language = Strings.CurrentCode;
        if (ReferenceEquals(events, _shownEvents) && language == _shownLanguage)
        {
            return;
        }

        if (language != _shownLanguage)
        {
            _shownLanguage = language;
            ActivityFilters =
            [
                new(null, Strings.Get("Activity.All")),
                .. Enum.GetValues<MuteReason>().Select(r => new Choice<MuteReason?>(r, Strings.Get("Activity.Cause." + r))),
            ];
            OnPropertyChanged(nameof(ActivityFilters));
            OnPropertyChanged(nameof(ActivityFilter));
            OnPropertyChanged(nameof(SpeechText));
        }

        _shownEvents = events;
        Activity.Clear();
        foreach (var mute in events.Where(e => ActivityFilter is not { } wanted || e.Reason == wanted))
        {
            Activity.Add(new(mute.Reason, mute.Start.ToLocalTime().ToString("T", Strings.CurrentCulture), Strings.Get("Activity.Cause." + mute.Reason),
                mute.Duration is { } duration
                    ? Strings.Format("Activity.Restored", duration.TotalSeconds.ToString("F1", Strings.CurrentCulture))
                    : Strings.Get("Activity.Running")));
        }

        OnPropertyChanged(nameof(HasActivity));
        OnPropertyChanged(nameof(HasNoActivity));
        OnPropertyChanged(nameof(NoActivityText));
    }
}

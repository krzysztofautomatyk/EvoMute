namespace EvoMute.Core;

/// <summary>What a system-wide shortcut can do; when two share keys, the one listed first gets them.</summary>
public enum ShortcutAction
{
    Toggle,
    PauseResume,
    EmergencyRestore,
    NextProfile,
    PreviousProfile,
    Open,
}

public enum ShortcutState
{
    Active,
    Off,
    Invalid,
    Duplicate,
    Taken,
}

/// <summary>The shortcuts beside <see cref="AppSettings.GlobalHotkey"/>; empty is off.</summary>
public sealed record ShortcutSettings
{
    public string PauseResume { get; init; } = "";
    public string EmergencyRestore { get; init; } = "Ctrl+Alt+Shift+R";
    public string NextProfile { get; init; } = "";
    public string PreviousProfile { get; init; } = "";
    public string Open { get; init; } = "";
}

public sealed partial record AppSettings
{
    public ShortcutSettings Shortcuts { get; init; } = new();

    public string ShortcutOf(ShortcutAction action) => action switch
    {
        ShortcutAction.Toggle => GlobalHotkey,
        ShortcutAction.PauseResume => Shortcuts.PauseResume,
        ShortcutAction.EmergencyRestore => Shortcuts.EmergencyRestore,
        ShortcutAction.NextProfile => Shortcuts.NextProfile,
        ShortcutAction.PreviousProfile => Shortcuts.PreviousProfile,
        ShortcutAction.Open => Shortcuts.Open,
        _ => "",
    };

    public AppSettings WithShortcut(ShortcutAction action, string keys) => action switch
    {
        ShortcutAction.Toggle => this with { GlobalHotkey = keys },
        ShortcutAction.PauseResume => this with { Shortcuts = Shortcuts with { PauseResume = keys } },
        ShortcutAction.EmergencyRestore => this with { Shortcuts = Shortcuts with { EmergencyRestore = keys } },
        ShortcutAction.NextProfile => this with { Shortcuts = Shortcuts with { NextProfile = keys } },
        ShortcutAction.PreviousProfile => this with { Shortcuts = Shortcuts with { PreviousProfile = keys } },
        ShortcutAction.Open => this with { Shortcuts = Shortcuts with { Open = keys } },
        _ => this,
    };

    public AppSettings ResetShortcuts() => this with { GlobalHotkey = new AppSettings().GlobalHotkey, Shortcuts = new() };

    /// <summary>The profile a number of places further in the list, around its ends.</summary>
    public string AdjacentProfile(int step)
    {
        if (Profiles.Count == 0)
        {
            return ActiveProfile;
        }

        var at = 0;
        for (var i = 0; i < Profiles.Count; i++)
        {
            if (string.Equals(Profiles[i].Name, ActiveProfile, StringComparison.OrdinalIgnoreCase))
            {
                at = i;
                break;
            }
        }

        return Profiles[((at + step) % Profiles.Count + Profiles.Count) % Profiles.Count].Name;
    }

    private static ShortcutSettings CleanShortcuts(ShortcutSettings? shortcuts)
    {
        var s = shortcuts ?? new();
        return new()
        {
            PauseResume = s.PauseResume?.Trim() ?? "",
            EmergencyRestore = s.EmergencyRestore?.Trim() ?? "",
            NextProfile = s.NextProfile?.Trim() ?? "",
            PreviousProfile = s.PreviousProfile?.Trim() ?? "",
            Open = s.Open?.Trim() ?? "",
        };
    }
}

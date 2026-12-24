using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Desktop.Tests;

public sealed class ShortcutTests
{
    private static AppSettings Settings(params (ShortcutAction Action, string Keys)[] shortcuts)
    {
        var settings = Enum.GetValues<ShortcutAction>().Aggregate(new AppSettings(), (s, a) => s.WithShortcut(a, ""));
        return shortcuts.Aggregate(settings, (s, c) => s.WithShortcut(c.Action, c.Keys));
    }

    // A global shortcut takes the keys away from every other program.
    [Theory]
    [InlineData("Alt+F4", false)]
    [InlineData("Alt+Tab", false)]
    [InlineData("Ctrl+C", false)]
    [InlineData("Ctrl+V", false)]
    [InlineData("Ctrl+S", false)]
    [InlineData("Ctrl+Alt+C", false)] // AltGr+C types a Polish letter
    [InlineData("Ctrl+Alt+Shift+L", false)]
    [InlineData("Ctrl+Alt+K", true)]
    [InlineData("Ctrl+Shift+C", true)]
    [InlineData("Ctrl+Alt+M", true)]
    public void Keys_that_windows_or_every_program_need_are_refused(string text, bool accepted) =>
        Assert.Equal(accepted, Hotkey.TryParse(text, out _));

    [Fact]
    public void Conflicts_between_own_shortcuts_and_with_other_programs_are_found()
    {
        var registered = new List<ShortcutAction>();
        var settings = Settings(
            (ShortcutAction.Toggle, "Ctrl+Alt+M"),
            (ShortcutAction.PauseResume, "alt+ctrl+m"),
            (ShortcutAction.EmergencyRestore, "Ctrl+Alt+R"),
            (ShortcutAction.NextProfile, "M"),
            (ShortcutAction.PreviousProfile, "Ctrl+Alt+P"));

        var states = ShortcutRegistrar.Apply(settings, (action, _) =>
        {
            registered.Add(action);
            return action != ShortcutAction.PreviousProfile; // another program owns it
        });

        Assert.Equal(
            [ShortcutState.Active, ShortcutState.Duplicate, ShortcutState.Active, ShortcutState.Invalid, ShortcutState.Taken, ShortcutState.Off],
            Enum.GetValues<ShortcutAction>().Select(a => states[a]));
        Assert.Equal([ShortcutAction.Toggle, ShortcutAction.EmergencyRestore, ShortcutAction.PreviousProfile], registered);
    }

    [Fact]
    public void Each_shortcut_does_its_action()
    {
        using var h = new Harness();
        var opened = 0;
        h.Tray.SettingsRequested += () => opened++;

        h.Hotkey.Press(ShortcutAction.PauseResume);
        h.Hotkey.Press(ShortcutAction.PauseResume);
        h.Hotkey.Press(ShortcutAction.EmergencyRestore);
        h.Hotkey.Press(ShortcutAction.NextProfile);
        Assert.Equal("Gaming", h.Settings.Current.ActiveProfile);
        h.Hotkey.Press(ShortcutAction.PreviousProfile);
        h.Hotkey.Press(ShortcutAction.Open);
        h.Hotkey.Press(ShortcutAction.Toggle);

        Assert.Equal(["suspend User", "resume User", "suspend User", "restore"], h.Controller.Calls);
        Assert.Equal(("Default", false, 1), (h.Settings.Current.ActiveProfile, h.Settings.Current.Enabled, opened));
    }

    [Fact]
    public void Shortcuts_are_released_while_one_is_being_typed()
    {
        using var h = new Harness();
        Assert.Equal(ShortcutState.Active, h.Tray.ShortcutStates[ShortcutAction.Toggle]);

        h.Tray.CaptureShortcuts(true);
        Assert.Empty(h.Hotkey.Registered);

        h.Tray.CaptureShortcuts(false);
        Assert.Equal("Ctrl+Alt+M", h.Hotkey.Registered[ShortcutAction.Toggle]);
    }
}

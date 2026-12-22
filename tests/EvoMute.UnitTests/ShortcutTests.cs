using EvoMute.Core;

namespace EvoMute.UnitTests;

public sealed class ShortcutTests
{
    [Fact]
    public void Only_switching_and_the_emergency_restore_have_a_shortcut_by_default()
    {
        var settings = new AppSettings().Normalize();

        Assert.Equal(
            ["Ctrl+Alt+M", "", "Ctrl+Alt+Shift+R", "", "", ""],
            Enum.GetValues<ShortcutAction>().Select(settings.ShortcutOf));
    }

    [Fact]
    public void Every_shortcut_can_be_changed_switched_off_and_reset()
    {
        var settings = new AppSettings().Normalize();
        foreach (var action in Enum.GetValues<ShortcutAction>())
        {
            settings = settings.WithShortcut(action, $" Ctrl+F{(int)action + 1} ");
            Assert.Equal($"Ctrl+F{(int)action + 1}", settings.Normalize().ShortcutOf(action));
        }

        Assert.Equal("", settings.WithShortcut(ShortcutAction.Toggle, "").Normalize().ShortcutOf(ShortcutAction.Toggle));
        Assert.Equal(
            Enum.GetValues<ShortcutAction>().Select(new AppSettings().ShortcutOf),
            Enum.GetValues<ShortcutAction>().Select(settings.ResetShortcuts().ShortcutOf));
    }

    [Fact]
    public void The_next_and_the_previous_profile_wrap_around()
    {
        var settings = new AppSettings().Normalize();

        Assert.Equal("Gaming", settings.AdjacentProfile(1));
        Assert.Equal("Streaming", settings.AdjacentProfile(-1));
        Assert.Equal("Default", settings.SwitchProfile("Streaming").AdjacentProfile(1));
    }
}

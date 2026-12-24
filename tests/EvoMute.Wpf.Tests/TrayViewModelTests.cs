using EvoMute.App;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Tests;

public sealed class TrayViewModelTests
{
    private static MenuEntry Entry(TrayViewModel tray, string key) => tray.BuildMenu().Single(e => e.Text == Strings.Get(key));

    [Fact]
    public void Menu_offers_everything_the_old_menu_offered()
    {
        using var h = new Harness();

        var texts = h.Tray.BuildMenu().Where(e => !e.IsSeparator).Select(e => e.Text).ToList();

        string[] keys =
        [
            "State.Listening", "Disable", "Pause", "MuteNow", "RestoreAudio", "SelectMicrophone", "SelectOutput", "AppRules", "Settings",
            "StartWithWindows", "OpenLogs", "Diagnostics", "About", "Exit",
        ];
        var expected = keys.Select(Strings.Get).ToList();
        expected.Insert(7, "Profile: Default");
        Assert.Equal(expected, texts);
    }

    [Fact]
    public void Menu_entries_act()
    {
        using var h = new Harness();
        var requested = new List<string>();
        h.Tray.SettingsRequested += () => requested.Add("settings");
        h.Tray.ExitRequested += () => requested.Add("exit");

        Entry(h.Tray, "MuteNow").Run!();
        Entry(h.Tray, "RestoreAudio").Run!();
        Entry(h.Tray, "Settings").Run!();
        Entry(h.Tray, "Exit").Run!();
        Entry(h.Tray, "Disable").Run!();

        Assert.Equal(["mute", "restore"], h.Controller.Calls);
        Assert.Equal(["settings", "exit"], requested);
        Assert.False(h.Settings.Current.Enabled);
        Assert.Equal(Strings.Get("Enable"), Entry(h.Tray, "Enable").Text);
    }

    [Fact]
    public void Device_menu_checks_and_selects()
    {
        using var h = new Harness();
        var outputs = Entry(h.Tray, "SelectOutput").Children!;
        Assert.True(outputs[0].Checked);

        outputs.Single(e => e.Text == "Television").Run!();

        Assert.Equal("tv", h.Settings.Current.OutputDeviceId);
        Assert.True(Entry(h.Tray, "SelectOutput").Children!.Single(e => e.Text == "Television").Checked);
    }

    [Fact]
    public void Shortcut_toggles_and_autostart_follows_the_setting()
    {
        using var h = new Harness();
        _ = h.Tray;
        Assert.Equal("Ctrl+Alt+M", h.Hotkey.Registered[ShortcutAction.Toggle]);
        Assert.True(h.Startup.Enabled);

        h.Hotkey.Press();
        Entry(h.Tray, "StartWithWindows").Run!();

        Assert.False(h.Settings.Current.Enabled);
        Assert.False(h.Startup.Enabled);
    }

    [Fact]
    public void Icon_and_tooltip_follow_the_state()
    {
        using var h = new Harness();
        var changes = 0;
        h.Tray.Changed += () => changes++;

        h.Controller.Report(s => s with { State = EvoMuteState.Muted });

        Assert.Equal(1, changes);
        Assert.Equal(TrayGlyph.Muted, h.Tray.Glyph);
        Assert.Equal("EvoMute - " + Strings.Get("State.Muted"), h.Tray.Tooltip);
    }

    [Fact]
    public void Problems_are_announced_once_and_a_long_mute_always()
    {
        using var h = new Harness(new AppSettings { ShowNotifications = false });
        var shown = new List<string>();
        h.Tray.Notify += shown.Add;

        h.Controller.Report(s => s with { Problem = StatusProblem.NoMicrophone });
        h.Controller.Report(s => s with { Problem = StatusProblem.LongMute });
        h.Controller.Report(s => s with { Problem = StatusProblem.LongMute });

        Assert.Equal([Strings.Get("Problem.LongMute")], shown);

        h.Tray.NotificationClicked();
        Assert.Equal(["restore"], h.Controller.Calls);
    }

    [Fact]
    public void A_browser_call_is_asked_about_even_without_notifications_and_a_click_answers()
    {
        using var h = new Harness(new AppSettings { ShowNotifications = false });
        var shown = new List<string>();
        h.Tray.Notify += shown.Add;

        h.Controller.SuspectBrowserCall("chrome");

        Assert.Equal([Strings.Format("BrowserCall.Question", "chrome")], shown);
        Assert.False(h.Tray.NotificationIsWarning);
        h.Tray.NotificationClicked();
        Assert.Equal(["call"], h.Controller.Calls);
    }

    [Fact]
    public void The_menu_offers_to_say_it_is_a_call_only_while_a_browser_records()
    {
        using var h = new Harness();
        bool Offered() => h.Tray.BuildMenu().Any(e => e.Text == Strings.Get("BrowserCall.Menu"));
        Assert.False(Offered());

        h.Controller.Report(s => s with { Browser = "msedge" });

        Assert.True(Offered());
    }

    [Fact]
    public void A_diagnostic_report_is_saved_only_after_consent()
    {
        using var h = new Harness();
        var path = Path.Combine(h.Folder, "report.zip");
        h.Dialogs.SaveFile = path;
        h.Dialogs.Answer = false;
        Entry(h.Tray, "Diagnostics").Run!();
        Assert.False(File.Exists(path));

        h.Dialogs.Answer = true;
        Entry(h.Tray, "Diagnostics").Run!();

        Assert.True(File.Exists(path));
        Assert.Contains("reveal:" + path, h.Dialogs.Shown);
    }
}

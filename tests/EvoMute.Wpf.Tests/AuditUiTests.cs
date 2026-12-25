using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EvoMute.Core;
using EvoMute.Desktop.ViewModels;
using EvoMute.Desktop.Views;

namespace EvoMute.Desktop.Tests;

public sealed class AuditUiTests
{
    [Fact]
    public void Update_notification_click_opens_updates_section()
    {
        using var h = new Harness();
        var openedUpdates = false;
        var openedSettings = false;
        h.Tray.UpdatesRequested += () => openedUpdates = true;
        h.Tray.SettingsRequested += () => openedSettings = true;

        h.Tray.ShowUpdate("3.1.0");
        h.Tray.NotificationClicked();

        Assert.True(openedUpdates);
        Assert.False(openedSettings);
    }

    [Fact]
    public void Long_tray_tooltip_truncates_with_ellipsis()
    {
        using var h = new Harness();
        h.Controller.Report(s => s with { State = EvoMuteState.Listening, SuspendedBy = new string('x', 200) });

        h.Tray.Refresh();

        Assert.True(h.Tray.Tooltip.Length <= 127);
    }

    [Fact]
    public void Palette_enforces_switch_non_text_contrast_for_extreme_accents()
    {
        Color[] accents =
        [
            Color.FromRgb(0x10, 0x7C, 0x10), // green (was 2.88:1 on dark)
            Colors.Black,
            Colors.Yellow,
            Color.FromRgb(0xC9, 0x4F, 0x12),
        ];

        foreach (var dark in new[] { true, false })
        {
            foreach (var accent in accents)
            {
                var palette = Palette.Of(dark, accent);
                var ratio = Palette.Contrast(palette["Switch"], palette["Surface"]);
                Assert.True(ratio >= 3.0, $"dark={dark} accent={accent} switch contrast={ratio:F2}");
            }
        }
    }

    [Fact]
    public void Program_icons_rejects_invalid_or_corrupt_payload()
    {
        Assert.Null(ProgramIcons.ToPng([]));
        Assert.Null(ProgramIcons.ToPng([1, 2, 3, 4]));
    }

    [Fact]
    public void Escape_does_not_close_onboarding_and_backs_out_subpages()
    {
        using var h = Scenes.Create(AppTheme.Dark, "en");
        Ui.Show(h, (window, model) =>
        {
            model.Show(Section.Updates);
            Ui.Settle();
            PressKey(window, Key.Escape);
            Ui.Settle();
            Assert.Equal(Section.Settings, model.Section);

            model.Show(Section.Applications);
            model.Applications.IsAdding = true;
            Ui.Settle();
            PressKey(window, Key.Escape);
            Ui.Settle();
            Assert.False(model.Applications.IsAdding);

            model.Settings.StartOnboardingCommand.Execute(null);
            Ui.Settle();
            PressKey(window, Key.Escape);
            Ui.Settle();
            Assert.True(model.Settings.IsOnboarding);
        });
    }

    [Fact]
    public void Shortcuts_row_does_not_auto_record_on_focus()
    {
        using var h = Scenes.Create(AppTheme.Dark, "en");
        Ui.Show(h, (window, model) =>
        {
            model.Show(Section.Shortcuts);
            Ui.Settle();
            var box = Ui.Find<System.Windows.Controls.TextBox>(window).First(b => b.IsVisible && b.Tag is ShortcutAction.Toggle);
            var row = (ShortcutRow)box.DataContext;

            box.Focus();
            Ui.Settle();
            Assert.False(row.Recording);

            PressKey(box, Key.Enter);
            Assert.True(row.Recording);

            PressKey(box, Key.Escape);
            Assert.False(row.Recording);
        });
    }

    [Fact]
    public void Polish_settings_formats_release_seconds_with_comma()
    {
        using var h = Scenes.Create(AppTheme.Dark, "pl");
        EvoMute.App.Strings.Use("pl");
        Ui.Show(h, (_, model) =>
        {
            Assert.Contains("1,2", model.Settings.ReturnText);
        });
    }

    private static void PressKey(UIElement target, Key key)
    {
        var e = new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), 0, key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        };
        target.RaiseEvent(e);
    }
}

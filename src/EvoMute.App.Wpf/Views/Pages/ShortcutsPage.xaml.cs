using System.Windows.Input;
using EvoMute.Core;

namespace EvoMute.Desktop.Views.Pages;

public partial class ShortcutsPage : System.Windows.Controls.UserControl
{
    public ShortcutsPage() => InitializeComponent();

    private EvoMute.Desktop.ViewModels.SettingsViewModel Model => (EvoMute.Desktop.ViewModels.SettingsViewModel)DataContext;

    private void OnHotkeyFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Do not auto-enter recording mode on Tab focus; wait for click, Enter, or Space.
    }

    private void OnHotkeyClicked(object sender, MouseButtonEventArgs e)
    {
        Record(sender, true);
        Model.CaptureShortcuts(true);
    }

    private static void Record(object box, bool on)
    {
        if (((System.Windows.FrameworkElement)box).DataContext is EvoMute.Desktop.ViewModels.ShortcutRow row)
        {
            row.Recording = on;
        }
    }

    private void OnHotkeyLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        Record(sender, false);
        Model.Flush();
        Model.CaptureShortcuts(false);
    }

    private void OnClear(object sender, System.Windows.RoutedEventArgs e)
    {
        Model.CaptureShortcuts(false);
        Model.SetShortcut((ShortcutAction)((System.Windows.FrameworkElement)sender).Tag, "");
    }

    private void OnHotkeyKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab)
        {
            return; // moves on, as everywhere
        }

        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            // Ends the recording and changes nothing, re-enabling global hotkeys immediately.
            if (((System.Windows.FrameworkElement)sender).DataContext is EvoMute.Desktop.ViewModels.ShortcutRow { Recording: true } row)
            {
                row.Recording = false;
                Model.CaptureShortcuts(false);
                e.Handled = true;
            }

            return;
        }

        e.Handled = true;
        if (((System.Windows.FrameworkElement)sender).DataContext is EvoMute.Desktop.ViewModels.ShortcutRow { Recording: false } idle)
        {
            // Enter or Space begins recording; other keys do nothing.
            if (key is Key.Enter or Key.Space)
            {
                idle.Recording = true;
                Model.CaptureShortcuts(true);
            }

            return;
        }

        var action = (ShortcutAction)((System.Windows.FrameworkElement)sender).Tag;
        if (key is Key.Back or Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            Model.SetShortcut(action, "");
            Record(sender, false);
            Model.CaptureShortcuts(false);
            return;
        }

        var pressed = (System.Windows.Forms.Keys)KeyInterop.VirtualKeyFromKey(key);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            pressed |= System.Windows.Forms.Keys.Control;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            pressed |= System.Windows.Forms.Keys.Alt;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            pressed |= System.Windows.Forms.Keys.Shift;
        }

        var text = EvoMute.App.Hotkey.Format(new System.Windows.Forms.KeyEventArgs(pressed));
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows))
        {
            text = "Win+" + text;
        }

        if (EvoMute.App.Hotkey.TryParse(text, out _))
        {
            Model.SetShortcut(action, text);
            Record(sender, false);
            Model.CaptureShortcuts(false);
        }
        else if (key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin))
        {
            Model.RejectShortcut(action);
        }
    }

}

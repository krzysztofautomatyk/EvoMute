using System.Windows.Input;
using EvoMute.Core;

namespace EvoMute.Desktop.Views.Pages;

public partial class ShortcutsPage : System.Windows.Controls.UserControl
{
    public ShortcutsPage() => InitializeComponent();

    private EvoMute.Desktop.ViewModels.SettingsViewModel Model => (EvoMute.Desktop.ViewModels.SettingsViewModel)DataContext;

    private void OnHotkeyFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        Record(sender, true);
        Model.CaptureShortcuts(true);
    }

    private void OnHotkeyClicked(object sender, MouseButtonEventArgs e) => Record(sender, true);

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

    private void OnClear(object sender, System.Windows.RoutedEventArgs e) =>
        Model.SetShortcut((ShortcutAction)((System.Windows.FrameworkElement)sender).Tag, "");

    private void OnHotkeyKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab)
        {
            return; // moves on, as everywhere
        }

        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            // Ends the recording and changes nothing; the next Esc closes the window as usual.
            if (((System.Windows.FrameworkElement)sender).DataContext is EvoMute.Desktop.ViewModels.ShortcutRow { Recording: true } row)
            {
                row.Recording = false;
                e.Handled = true;
            }

            return;
        }

        e.Handled = true;
        if (((System.Windows.FrameworkElement)sender).DataContext is EvoMute.Desktop.ViewModels.ShortcutRow { Recording: false } idle)
        {
            // After Esc or a new shortcut the box still has the focus; Enter or Space records again, other keys do nothing.
            idle.Recording = key is Key.Enter or Key.Space;
            return;
        }

        var action = (ShortcutAction)((System.Windows.FrameworkElement)sender).Tag;
        if (key is Key.Back or Key.Delete)
        {
            Model.SetShortcut(action, "");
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
        if (EvoMute.App.Hotkey.TryParse(text, out _))
        {
            Model.SetShortcut(action, text);
        }
        else if (key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin))
        {
            Model.RejectShortcut(action);
        }
    }

}

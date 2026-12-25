using System.Windows.Input;
using EvoMute.Core;

namespace EvoMute.Desktop.Views.Pages;

public partial class ShortcutsPage : System.Windows.Controls.UserControl
{
    public ShortcutsPage() => InitializeComponent();

    private EvoMute.Desktop.ViewModels.SettingsViewModel Model => (EvoMute.Desktop.ViewModels.SettingsViewModel)DataContext;

    private void OnHotkeyFocused(object sender, KeyboardFocusChangedEventArgs e) => Model.CaptureShortcuts(true);

    private void OnHotkeyLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        Model.Flush();
        Model.CaptureShortcuts(false);
    }

    private void OnClear(object sender, System.Windows.RoutedEventArgs e) =>
        Model.SetShortcut((ShortcutAction)((System.Windows.FrameworkElement)sender).Tag, "");

    private void OnHotkeyKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        // Tab and Esc keep their meaning: move on, and close the window.
        if (key == Key.Tab || (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None))
        {
            return;
        }

        e.Handled = true;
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

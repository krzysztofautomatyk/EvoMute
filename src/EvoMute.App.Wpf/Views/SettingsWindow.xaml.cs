using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using EvoMute.App;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views;

public partial class SettingsWindow : FluentWindow
{
    private readonly SettingsViewModel _model;
    private readonly DispatcherTimer _meter = new() { Interval = TimeSpan.FromMilliseconds(50) };

    public SettingsWindow(SettingsViewModel model)
    {
        _model = model;
        SystemThemeWatcher.Watch(this);
        InitializeComponent();
        DataContext = model;
        MaxHeight = SystemParameters.WorkArea.Height - 16;
        model.PropertyChanged += OnModelChanged;
        _meter.Tick += (_, _) => model.Refresh();
        _meter.Start();
        ShowGlyph();
    }

    protected override void OnClosed(EventArgs e)
    {
        _meter.Stop();
        _model.PropertyChanged -= OnModelChanged;
        base.OnClosed(e);
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // An empty name means everything changed, the language possibly too.
        if (string.IsNullOrEmpty(e.PropertyName))
        {
            Localizer.Instance.Refresh();
        }
        else if (e.PropertyName == nameof(SettingsViewModel.Glyph))
        {
            ShowGlyph();
        }
    }

    private void ShowGlyph()
    {
        using var icon = TrayIcons.Create(_model.Glyph, 64);
        StateIcon.Source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnHotkeyFocused(object sender, KeyboardFocusChangedEventArgs e) => _model.CaptureShortcuts(true);

    private void OnHotkeyLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        _model.Flush();
        _model.CaptureShortcuts(false);
    }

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
            _model.SetShortcut(action, "");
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
            _model.SetShortcut(action, text);
        }
    }
}

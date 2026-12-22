using EvoMute.Core;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using EvoMute.App;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop;

internal sealed class WindowsDialogs : IDialogs
{
    public void Info(string text) => Show(text, MessageBoxButton.OK, MessageBoxImage.Information);

    public void Error(string text) => Show(text, MessageBoxButton.OK, MessageBoxImage.Error);

    public bool Confirm(string text) => Show(text, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;

    public string? ChooseOpenFile(string filter)
    {
        var dialog = new OpenFileDialog { Filter = filter };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? ChooseSaveFile(string fileName, string filter = "ZIP|*.zip")
    {
        var dialog = new SaveFileDialog
        {
            FileName = fileName,
            Filter = filter,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? ChooseProgram()
    {
        var dialog = new OpenFileDialog { Filter = "EXE|*.exe" };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public void OpenFolder(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    public void RevealFile(string path) => Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose();

    private static MessageBoxResult Show(string text, MessageBoxButton buttons, MessageBoxImage image) =>
        System.Windows.MessageBox.Show(text, "EvoMute", buttons, image);
}

internal sealed class DispatcherUi(Dispatcher dispatcher) : IUiDispatcher
{
    public void Post(Action action)
    {
        // Nothing to update any more once the message loop has ended.
        if (!dispatcher.HasShutdownStarted)
        {
            dispatcher.BeginInvoke(action);
        }
    }
}

internal sealed class TimerDebouncer : IDebouncer
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private Action? _action;

    public TimerDebouncer() => _timer.Tick += (_, _) =>
    {
        _timer.Stop();
        _action?.Invoke();
    };

    public void Schedule(Action action)
    {
        _action = action;
        _timer.Stop();
        _timer.Start();
    }

    public void Cancel() => _timer.Stop();
}

internal sealed class WindowsHotkey : IGlobalHotkey, IDisposable
{
    private readonly HotkeyWindow _window = new();

    public WindowsHotkey() => _window.Pressed += action => Pressed?.Invoke(action);

    public event Action<ShortcutAction>? Pressed;

    public IReadOnlyDictionary<ShortcutAction, ShortcutState> Apply(AppSettings settings) => _window.Apply(settings);

    public void Release() => _window.Release();

    public void Dispose() => _window.Dispose();
}

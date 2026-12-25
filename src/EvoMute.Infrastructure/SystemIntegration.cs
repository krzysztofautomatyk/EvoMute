using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using EvoMute.Core;

namespace EvoMute.App;

/// <summary>Per-user autostart through the Run key; needs no administrator rights.</summary>
internal sealed class StartupManager(ILogger<StartupManager> logger)
{
    public const string MinimizedArgument = "--minimized";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static string ValueName => EvoMute.Core.AppPaths.InstanceName;

    public static string Command => $"\"{Environment.ProcessPath}\" {MinimizedArgument}";

    public static void RemoveLegacyEntry(ILogger logger)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue("VoiceMute", throwOnMissingValue: false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            logger.LogError(e, "The autostart entry of VoiceMute could not be removed");
        }
    }

    public void Apply(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                using var existing = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                existing?.DeleteValue(ValueName, throwOnMissingValue: false);
                return;
            }

            if (string.IsNullOrEmpty(Environment.ProcessPath))
            {
                return;
            }

            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (key.GetValue(ValueName) as string != Command)
            {
                key.SetValue(ValueName, Command);
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            logger.LogError(e, "Autostart could not be changed");
        }
    }
}

/// <summary>A parsed shortcut such as "Ctrl+Alt+M".</summary>
internal readonly record struct Hotkey(uint Modifiers, Keys Key)
{
    private const uint Alt = 1, Control = 2, Shift = 4, Win = 8;

    public static bool TryParse(string text, out Hotkey hotkey)
    {
        hotkey = default;
        uint modifiers = 0;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        foreach (var part in parts[..^1])
        {
            var modifier = part.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => Control,
                "ALT" => Alt,
                "SHIFT" => Shift,
                "WIN" => Win,
                _ => 0u,
            };
            if (modifier == 0)
            {
                return false;
            }

            modifiers |= modifier;
        }

        var name = parts[^1];
        if (name.Length == 1 && char.IsAsciiDigit(name[0]))
        {
            name = "D" + name;
        }

        // Without Ctrl, Alt or Win the shortcut would swallow normal typing.
        if ((modifiers & ~Shift) == 0
            || name.Length == 0
            || !char.IsAsciiLetter(name[0])
            || !name.All(char.IsAsciiLetterOrDigit)
            || !Enum.TryParse<Keys>(name, true, out var key)
            || !Enum.IsDefined(key)
            || key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.None
            || (key & Keys.Modifiers) != 0
            || IsNeededElsewhere(modifiers, key))
        {
            return false;
        }

        hotkey = new Hotkey(modifiers, key);
        return true;
    }

    // Registered as a global shortcut, these would be taken away from every other program.
    private static bool IsNeededElsewhere(uint modifiers, Keys key) => modifiers switch
    {
        // Ctrl+Alt is AltGr: these type ą ć ę ł ń ó ś ź ż on a Polish keyboard, and accented letters on others.
        Control | Alt or Control | Alt | Shift when key is Keys.A or Keys.C or Keys.E or Keys.L or Keys.N or Keys.O
            or Keys.S or Keys.X or Keys.Z => true,
        Alt => key is Keys.F4 or Keys.Tab or Keys.Escape or Keys.Space,
        Control => key is Keys.A or Keys.C or Keys.F or Keys.N or Keys.O or Keys.P or Keys.S or Keys.T or Keys.V
            or Keys.W or Keys.X or Keys.Y or Keys.Z or Keys.Escape or Keys.Tab or Keys.F4,
        _ => false,
    };

    public static string Format(KeyEventArgs e)
    {
        var parts = new List<string>();
        if (e.Control)
        {
            parts.Add("Ctrl");
        }

        if (e.Alt)
        {
            parts.Add("Alt");
        }

        if (e.Shift)
        {
            parts.Add("Shift");
        }

        parts.Add(e.KeyCode is >= Keys.D0 and <= Keys.D9 ? ((char)e.KeyCode).ToString() : e.KeyCode.ToString());
        return string.Join('+', parts);
    }
}

internal static class ShortcutRegistrar
{
    /// <param name="register">Returns false when another application owns the keys.</param>
    public static IReadOnlyDictionary<ShortcutAction, ShortcutState> Apply(
        AppSettings settings, Func<ShortcutAction, Hotkey, bool> register)
    {
        var states = new Dictionary<ShortcutAction, ShortcutState>();
        var used = new HashSet<Hotkey>();
        foreach (var action in Enum.GetValues<ShortcutAction>())
        {
            var text = settings.ShortcutOf(action);
            states[action] = text.Length == 0 ? ShortcutState.Off
                : !Hotkey.TryParse(text, out var hotkey) ? ShortcutState.Invalid
                : !used.Add(hotkey) ? ShortcutState.Duplicate
                : register(action, hotkey) ? ShortcutState.Active
                : ShortcutState.Taken;
        }

        return states;
    }
}

/// <summary>Hidden window that receives the system-wide shortcuts.</summary>
internal sealed partial class HotkeyWindow : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint NoRepeat = 0x4000;
    private readonly List<int> _registered = [];

    public HotkeyWindow() => CreateHandle(new CreateParams { Parent = new IntPtr(-3) /* HWND_MESSAGE */ });

    public event Action<ShortcutAction>? Pressed;

    /// <summary>Replaces all registered shortcuts with those of the settings.</summary>
    public IReadOnlyDictionary<ShortcutAction, ShortcutState> Apply(AppSettings settings)
    {
        Unregister();
        return ShortcutRegistrar.Apply(settings, Register);
    }

    public void Release() => Unregister();

    private bool Register(ShortcutAction action, Hotkey hotkey)
    {
        var id = (int)action + 1;
        if (!RegisterHotKey(Handle, id, hotkey.Modifiers | NoRepeat, (uint)hotkey.Key))
        {
            return false;
        }

        _registered.Add(id);
        return true;
    }

    public void Dispose()
    {
        Unregister();
        DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey)
        {
            var index = (int)m.WParam - 1;
            if (Enum.IsDefined((ShortcutAction)index))
            {
                Pressed?.Invoke((ShortcutAction)index);
            }
        }

        base.WndProc(ref m);
    }

    private void Unregister()
    {
        _registered.ForEach(id => UnregisterHotKey(Handle, id));
        _registered.Clear();
    }

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}

/// <summary>Plain text log with four older files. Contains events and errors, never audio.</summary>
internal sealed class FileLoggerProvider(string directory) : ILoggerProvider
{
    private const long MaxBytes = 2_000_000;
    private const int OldFiles = 4;
    private readonly Lock _gate = new();
    private readonly string _path = Path.Combine(directory, "evomute.log");
    private FileStream? _stream;
    private StreamWriter? _writer;
    private long _bytesWritten;

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName.Split('.')[^1]);

    public void Dispose()
    {
        lock (_gate)
        {
            CloseStream();
        }
    }

    private void CloseStream()
    {
        _writer?.Dispose();
        _writer = null;
        _stream?.Dispose();
        _stream = null;
        _bytesWritten = 0;
    }

    private string Numbered(int number) => Path.Combine(directory, $"evomute.{number}.log");

    private void Write(string line)
    {
        lock (_gate)
        {
            try
            {
                if (_writer is null)
                {
                    Directory.CreateDirectory(directory);
                    _stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                    _bytesWritten = _stream.Length;
                    _writer = new StreamWriter(_stream, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
                }

                if (_bytesWritten > MaxBytes)
                {
                    CloseStream();
                    for (var i = OldFiles - 1; i >= 1; i--)
                    {
                        if (File.Exists(Numbered(i)))
                        {
                            File.Move(Numbered(i), Numbered(i + 1), overwrite: true);
                        }
                    }

                    if (File.Exists(_path))
                    {
                        File.Move(_path, Numbered(1), overwrite: true);
                    }

                    _stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                    _bytesWritten = _stream.Length;
                    _writer = new StreamWriter(_stream, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
                }

                _writer.WriteLine(line);
                _bytesWritten += System.Text.Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                CloseStream();
                // Logging must never disturb audio handling.
            }
        }
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        // State changes are frequent, so Debug is written only when explicitly requested.
        public bool IsEnabled(LogLevel logLevel) => logLevel >= MinimumLevel;

        private static LogLevel MinimumLevel { get; } =
            Environment.GetEnvironmentVariable("EVOMUTE_DEBUG") == "1" ? LogLevel.Debug : LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                provider.Write($"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{logLevel}] {category}: {formatter(state, exception)}"
                    + (exception is null ? "" : Environment.NewLine + exception));
            }
        }
    }
}

using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using EvoMute.Core;

namespace EvoMute.App;

internal enum TrayGlyph
{
    Listening,
    Muted,
    Disabled,
    Problem,
    Standby,
}

/// <summary>Tray icon, its menu, the global shortcut and power events. Lives on the UI thread.</summary>
internal sealed class TrayIconController : ApplicationContext
{
    private readonly ApplicationCoordinator _coordinator;
    private readonly SettingsService _settings;
    private readonly IAudioDeviceManager _devices;
    private readonly IAudioOutputs _outputs;
    private readonly StartupManager _startup;
    private readonly ILogger<TrayIconController> _logger;
    private readonly NotifyIcon _tray;
    private readonly HotkeyWindow _hotkey = new();
    private readonly Control _invoker = new();
    private readonly Dictionary<TrayGlyph, Icon> _icons;
    private string _registeredHotkey = "";
    private StatusProblem _notifiedProblem;
    private SettingsForm? _form;

    public TrayIconController(
        ApplicationCoordinator coordinator,
        SettingsService settings,
        IAudioDeviceManager devices,
        IAudioOutputs outputs,
        StartupManager startup,
        ILogger<TrayIconController> logger)
    {
        _logger = logger;
        _coordinator = coordinator;
        _settings = settings;
        _devices = devices;
        _outputs = outputs;
        _startup = startup;
        _invoker.CreateControl();
        _ = _invoker.Handle;
        _icons = Enum.GetValues<TrayGlyph>().ToDictionary(g => g, g => TrayIcons.Create(g, SystemInformation.SmallIconSize.Width));

        var menu = new ContextMenuStrip();
        menu.Opening += (_, e) =>
        {
            BuildMenu(menu);
            e.Cancel = false;
        };
        _tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => ShowSettings();
        _tray.BalloonTipClicked += (_, _) =>
        {
            if (_coordinator.Status.Problem == StatusProblem.LongMute)
            {
                _coordinator.RestoreAudio();
            }
            else
            {
                ShowSettings();
            }
        };
        ShowStatus(coordinator.Status);

        RegisterShortcuts(settings.Current);
        _hotkey.Pressed += OnShortcut;
        startup.Apply(settings.Current.StartWithWindows);

        coordinator.StateChanged += OnStateChanged;
        coordinator.ProfileRequested += name => _invoker.BeginInvoke(() =>
        {
            if (!settings.Current.ActiveProfile.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                settings.Update(s => s.SwitchProfile(name));
            }
        });
        settings.Changed += OnSettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionEnding += OnSessionEnding;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    public bool HotkeyRegistered { get; private set; }

    public void ShowSettingsFromAnyThread() => _invoker.BeginInvoke(ShowSettings);

    public void ExitFromAnyThread() => _invoker.BeginInvoke(ExitThread);

    public void ShowSettings()
    {
        if (_form is null)
        {
            _form = new SettingsForm(_coordinator, _settings, _devices, _outputs, this);
            _form.FormClosed += (_, _) => _form = null;
        }

        _form.Show();
        _form.WindowState = FormWindowState.Normal;
        _form.Activate();
    }

    protected override void ExitThreadCore()
    {
        _tray.Visible = false;
        _coordinator.Dispose(); // restores audio before the message loop ends
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.SessionEnding -= OnSessionEnding;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            _coordinator.StateChanged -= OnStateChanged;
            _settings.Changed -= OnSettingsChanged;
            _form?.Dispose();
            _tray.ContextMenuStrip?.Dispose();
            _tray.Dispose();
            _hotkey.Dispose();
            _invoker.Dispose();
            foreach (var icon in _icons.Values)
            {
                icon.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private void BuildMenu(ContextMenuStrip menu)
    {
        while (menu.Items.Count > 0)
        {
            menu.Items[0].Dispose();
        }

        var settings = _settings.Current;
        menu.Items.Add(new ToolStripMenuItem(StatusText(_coordinator.Status)) { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        Add(settings.Enabled ? "Disable" : "Enable", ToggleEnabled);
        Add(_coordinator.Status.Paused ? "Resume" : "Pause", TogglePause).Enabled = settings.Enabled;
        Add("MuteNow", _coordinator.MuteNow);
        Add("RestoreAudio", _coordinator.RestoreAudio);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(DeviceMenu("SelectMicrophone", _devices.GetMicrophones(), settings.MicrophoneDeviceId, (s, id) => s with { MicrophoneDeviceId = id }));
        menu.Items.Add(DeviceMenu("SelectOutput", _devices.GetOutputs(), settings.OutputDeviceId, (s, id) => s with { OutputDeviceId = id }));
        menu.Items.Add(new ToolStripSeparator());
        Add("Settings", ShowSettings).Font = new Font(menu.Font, FontStyle.Bold);
        Add("StartWithWindows", () => _settings.Update(s => s with { StartWithWindows = !s.StartWithWindows })).Checked = settings.StartWithWindows;
        Add("OpenLogs", OpenLogs);
        Add("Diagnostics", SaveDiagnostics);
        Add("About", () => MessageBox.Show(
            string.Format(Strings.Get("AboutText"), Application.ProductVersion.Split('+')[0]), "EvoMute", MessageBoxButtons.OK, MessageBoxIcon.Information));
        menu.Items.Add(new ToolStripSeparator());
        Add("Exit", ExitThread);

        ToolStripMenuItem Add(string key, Action action)
        {
            var item = new ToolStripMenuItem(Strings.Get(key), null, (_, _) => action());
            menu.Items.Add(item);
            return item;
        }
    }

    private ToolStripMenuItem DeviceMenu(
        string key, IReadOnlyList<AudioDeviceInfo> devices, string selected, Func<AppSettings, string, AppSettings> change)
    {
        var menu = new ToolStripMenuItem(Strings.Get(key));
        Add(Strings.Get("DefaultDevice"), AppSettings.DefaultDevice);
        foreach (var device in devices)
        {
            Add(device.Name, device.Id);
        }

        return menu;

        void Add(string text, string id) => menu.DropDownItems.Add(
            new ToolStripMenuItem(text.Replace("&", "&&"), null, (_, _) => _settings.Update(s => change(s, id))) { Checked = id == selected });
    }

    private static string ShortcutTexts(AppSettings settings) =>
        string.Join('\n', Enum.GetValues<ShortcutAction>().Select(settings.ShortcutOf));

    private void RegisterShortcuts(AppSettings settings)
    {
        _registeredHotkey = ShortcutTexts(settings);
        HotkeyRegistered = _hotkey.Apply(settings)[ShortcutAction.Toggle] is ShortcutState.Active or ShortcutState.Off;
    }

    // Suspend waits until audio is restored.
    private void TogglePause()
    {
        if (_coordinator.Status.Paused)
        {
            _coordinator.Resume(SuspendReason.User);
        }
        else
        {
            _coordinator.Suspend(SuspendReason.User);
        }
    }

    private void OnShortcut(ShortcutAction action)
    {
        switch (action)
        {
            case ShortcutAction.Toggle:
                ToggleEnabled();
                break;
            case ShortcutAction.PauseResume:
                TogglePause();
                break;
            case ShortcutAction.EmergencyRestore:
                // Also paused, so that the next word does not mute again.
                _coordinator.Suspend(SuspendReason.User);
                _coordinator.RestoreAudio();
                break;
            case ShortcutAction.NextProfile:
                _settings.Update(s => s.SwitchProfile(s.AdjacentProfile(1)));
                break;
            case ShortcutAction.PreviousProfile:
                _settings.Update(s => s.SwitchProfile(s.AdjacentProfile(-1)));
                break;
            case ShortcutAction.Open:
                ShowSettings();
                break;
        }
    }

    private void ToggleEnabled() => _settings.Update(s => s with { Enabled = !s.Enabled });

    private void OpenLogs() => OpenFolder(AppPaths.Logs);

    public void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            _logger.LogError(e, "Folder could not be opened");
            MessageBox.Show(e.Message, "EvoMute", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public void SaveDiagnostics()
    {
        if (MessageBox.Show(Strings.Get("DiagnosticsInfo"), "EvoMute", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
        {
            return;
        }

        using var dialog = new SaveFileDialog
        {
            FileName = $"EvoMute-{DateTime.Now:yyyyMMdd-HHmm}.zip",
            Filter = "ZIP|*.zip",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        };
        if (dialog.ShowDialog() != DialogResult.OK)
        {
            return;
        }

        try
        {
            DiagnosticReport.Save(dialog.FileName, _coordinator.Status, _devices);
            Process.Start("explorer.exe", $"/select,\"{dialog.FileName}\"")?.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or System.ComponentModel.Win32Exception)
        {
            _logger.LogError(e, "Diagnostic report could not be saved");
            MessageBox.Show(Strings.Format("DiagnosticsFailed", e.Message), "EvoMute", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnStateChanged(CoordinatorStatus status)
    {
        try
        {
            _invoker.BeginInvoke(() => ShowStatus(status));
        }
        catch (InvalidOperationException)
        {
            // The window is already gone during shutdown.
        }
    }

    private void OnSettingsChanged(AppSettings settings)
    {
        Strings.Use(settings.Language);
        _startup.Apply(settings.StartWithWindows);
        if (ShortcutTexts(settings) != _registeredHotkey)
        {
            RegisterShortcuts(settings);
        }

        ShowStatus(_coordinator.Status);
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        switch (e.Mode)
        {
            case PowerModes.Suspend:
                _coordinator.Suspend(SuspendReason.Sleep);
                break;
            case PowerModes.Resume:
                _coordinator.Resume(SuspendReason.Sleep);
                break;
        }
    }

    // Windows may kill the process right after this event, so audio must be restored inside it.
    private void OnSessionEnding(object sender, SessionEndingEventArgs e)
    {
        _coordinator.Suspend(SuspendReason.SessionEnding);

        // Windows does not report a cancelled sign-out. If this process is still here, continue listening.
        _ = Task.Delay(TimeSpan.FromSeconds(60)).ContinueWith(_ => _coordinator.Resume(SuspendReason.SessionEnding), TaskScheduler.Default);
    }

    // The mute flag of an output is shared by all users, so a switched-out session must not hold it.
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect:
                _coordinator.Suspend(SuspendReason.SwitchedAway);
                break;
            case SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect:
                _coordinator.Resume(SuspendReason.SwitchedAway);
                break;
        }
    }

    private void ShowStatus(CoordinatorStatus status)
    {
        _tray.Icon = _icons[Glyph(status.State)];
        var text = "EvoMute - " + StatusText(status);
        _tray.Text = text.Length <= 127 ? text : text[..127];

        if (status.Problem != _notifiedProblem)
        {
            _notifiedProblem = status.Problem;
            // Unexplained silence for minutes looks like a defect, so that message cannot be turned off.
            if (status.Problem == StatusProblem.LongMute
                || (status.Problem != StatusProblem.None && _settings.Current.ShowNotifications))
            {
                _tray.ShowBalloonTip(5000, "EvoMute", Strings.Get("Problem." + status.Problem), ToolTipIcon.Warning);
            }
        }
    }

    public static string StatusText(CoordinatorStatus status) => status is { State: EvoMuteState.Disabled, Paused: true, SuspendedBy: null }
        ? Strings.Get("State.Paused")
        : status is { State: EvoMuteState.Disabled, SuspendedBy: { } application }
        ? Strings.Format("State.Suspended", application)
        : Strings.Get(status.Reason == MuteReason.Manual ? "State.ManualMuted"
            : status.Reason == MuteReason.HeadsetCallMode ? "State.CallMuted"
            : status is { State: EvoMuteState.Standby, InCall: true } ? "State.InCall"
            : status is { State: EvoMuteState.Standby, Trigger: MuteTrigger.HeadsetCallMode } ? "State.CallStandby"
            : status is { State: EvoMuteState.Muted, Mode: MuteMode.AudioDucking } ? "State.Lowered"
            : "State." + status.State);

    public static TrayGlyph Glyph(EvoMuteState state) => state switch
    {
        EvoMuteState.Disabled => TrayGlyph.Disabled,
        EvoMuteState.Standby => TrayGlyph.Standby,
        EvoMuteState.Listening or EvoMuteState.SpeechDetected => TrayGlyph.Listening,
        EvoMuteState.Muted or EvoMuteState.ReleasePending or EvoMuteState.Restoring => TrayGlyph.Muted,
        _ => TrayGlyph.Problem,
    };
}

/// <summary>Icons that differ in outline as well as in colour.</summary>
internal static class TrayIcons
{
    public static Color ColorOf(TrayGlyph glyph) => glyph switch
    {
        TrayGlyph.Listening or TrayGlyph.Standby => Color.FromArgb(22, 148, 84),
        TrayGlyph.Muted => Color.FromArgb(230, 126, 20),
        TrayGlyph.Disabled => Color.FromArgb(128, 134, 140),
        _ => Color.FromArgb(212, 48, 48),
    };

    public static Icon Create(TrayGlyph glyph, int size)
    {
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            Draw(g, glyph, size);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    public static void Draw(Graphics g, TrayGlyph glyph, float size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(size / 32, size / 32);
        using var fill = new SolidBrush(ColorOf(glyph));
        using var white = new Pen(Color.White, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        switch (glyph)
        {
            case TrayGlyph.Listening: // disc with sound bars
                g.FillEllipse(fill, 0, 0, 32, 32);
                g.DrawLine(white, 9, 14, 9, 18);
                g.DrawLine(white, 16, 8, 16, 24);
                g.DrawLine(white, 23, 13, 23, 19);
                break;
            case TrayGlyph.Muted: // square with a cross
                g.FillRectangle(fill, 1, 1, 30, 30);
                g.DrawLine(white, 9, 9, 23, 23);
                g.DrawLine(white, 23, 9, 9, 23);
                break;
            case TrayGlyph.Standby: // ring with a dot
                using (var ring = new Pen(ColorOf(glyph), 4))
                {
                    g.DrawEllipse(ring, 3, 3, 26, 26);
                    g.FillEllipse(fill, 11, 11, 10, 10);
                }

                break;
            case TrayGlyph.Disabled: // hollow ring with a bar
                using (var ring = new Pen(ColorOf(glyph), 5))
                {
                    g.DrawEllipse(ring, 3, 3, 26, 26);
                    g.DrawLine(ring, 10, 16, 22, 16);
                }

                break;
            default: // triangle with an exclamation mark
                g.FillPolygon(fill, [new PointF(16, 0), new PointF(32, 31), new PointF(0, 31)]);
                g.DrawLine(white, 16, 12, 16, 19);
                g.FillEllipse(Brushes.White, 13.7f, 23.5f, 4.6f, 4.6f);
                break;
        }

        g.ResetTransform();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}

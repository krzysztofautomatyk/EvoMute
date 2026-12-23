using EvoMute.Core;

namespace EvoMute.App;

/// <summary>Compact settings window. Every change is applied and saved immediately.</summary>
internal sealed class SettingsForm : Form
{
    private const int ContentWidth = 440;
    private const int LabelWidth = 185;

    private readonly ApplicationCoordinator _coordinator;
    private readonly SettingsService _settings;
    private readonly IAudioDeviceManager _devices;
    private readonly IAudioOutputs _outputs;
    private readonly TrayIconController _owner;
    private readonly System.Windows.Forms.Timer _meterTimer = new() { Interval = 50 };
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 300 };
    private readonly Dictionary<string, Func<AppSettings, AppSettings>> _pending = [];

    private FlowLayoutPanel _root = null!;
    private FlowLayoutPanel _column = null!;
    private ListBox _activity = null!;
    private IReadOnlyList<MuteEvent>? _shownEvents;
    private Label _saveError = null!;
    private Label _loudspeaker = null!;
    private bool _advanced;
    private StatusHeader _header = null!;
    private LevelMeter _meter = null!;
    private Label _speech = null!;
    private Label _problem = null!;
    private Label _bluetooth = null!;
    private Label _hotkeyError = null!;
    private ComboBox _microphone = null!;
    private ComboBox _output = null!;
    private CheckBox _enabled = null!;
    private CheckBox _startup = null!;
    private Control _volumeRow = null!;
    private Control _fadeRow = null!;
    private Control _applications = null!;
    private string _profile;
    private readonly HashSet<Label> _shownNotes = [];
    private bool _loading;

    public SettingsForm(
        ApplicationCoordinator coordinator,
        SettingsService settings,
        IAudioDeviceManager devices,
        IAudioOutputs outputs,
        TrayIconController owner)
    {
        _coordinator = coordinator;
        _settings = settings;
        _devices = devices;
        _outputs = outputs;
        _owner = owner;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        Text = "EvoMute";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScroll = true;
        BuildContent();
        ResumeLayout(true);

        _meterTimer.Tick += (_, _) => RefreshStatus();
        _saveTimer.Tick += (_, _) => Flush();
        _profile = settings.Current.ActiveProfile;
        _settings.Changed += OnSettingsChanged;
        _devices.DevicesChanged += OnDevicesChanged;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitToScreen(center: true);
        _meterTimer.Start();
        _coordinator.KeepListening = true;
    }

    // Closing the window only leaves the tray icon; the form is rebuilt when opened again.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        Flush();
        _coordinator.KeepListening = false;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _settings.Changed -= OnSettingsChanged;
            _devices.DevicesChanged -= OnDevicesChanged;
            _meterTimer.Dispose();
            _saveTimer.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Later changes keep the window where the user put it, unless it would leave the screen.</summary>
    private void FitToScreen(bool center = false)
    {
        var area = Screen.FromControl(this).WorkingArea;
        var chrome = Height - ClientSize.Height;
        var needed = _root.PreferredSize;
        var height = Math.Min(needed.Height, area.Height - chrome - 16);
        var scrollBar = height < needed.Height ? SystemInformation.VerticalScrollBarWidth : 0;
        ClientSize = new Size(Math.Min(needed.Width + scrollBar, area.Width), height);
        Location = center
            ? new Point(area.X + Math.Max(0, (area.Width - Width) / 2), area.Y + Math.Max(0, (area.Height - Height) / 2))
            : new Point(Math.Clamp(Left, area.X, Math.Max(area.X, area.Right - Width)), Math.Clamp(Top, area.Y, Math.Max(area.Y, area.Bottom - Height)));
    }

    private void BuildContent()
    {
        _loading = true;
        var s = _settings.Current;
        _root = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(18, 14, 18, 14),
        };

        _header = new StatusHeader { Size = new Size(2 * ContentWidth, 44) };
        _root.Controls.Add(_header);
        _column = _root;
        _problem = Note(ErrorColor);
        _saveError = Note(ErrorColor);
        _saveError.Text = Strings.Get("SaveFailed");
        if (_settings.IsFirstRun)
        {
            var hint = Note(ForeColor);
            hint.Text = Strings.Get("FirstRun");
            hint.Visible = true;
        }

        _enabled = Check("Enabled", s.Enabled, (x, v) => x with { Enabled = v });

        var columns = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        var left = Column();
        var right = Column();
        right.Margin = new Padding(36, 0, 0, 0);
        columns.Controls.AddRange([left, right]);
        _root.Controls.Add(columns);

        _column = left;
        Section("Devices");
        _microphone = DeviceBox("Microphone", (x, id) => x with { MicrophoneDeviceId = id });
        _bluetooth = Note(WarningColor);
        _bluetooth.Text = Strings.Get("BluetoothWarning");
        _loudspeaker = Note(WarningColor);
        _output = DeviceBox("Output", (x, id) => x with { OutputDeviceId = id });
        _column.Controls.SetChildIndex(_loudspeaker, _column.Controls.Count - 1);
        _loudspeaker.Text = Strings.Get("LoudspeakerWarning");
        _meter = new LevelMeter { Size = new Size(ContentWidth - LabelWidth - 6, 10), AccessibleName = Strings.Get("Level") };
        var byHeadset = s.Trigger == MuteTrigger.HeadsetCallMode;
        var speechOnly = new List<Control> { Row("Level", _meter) };
        var tuning = new List<Control>();
        _speech = new Label { AutoSize = true };
        speechOnly.Add(Row(null, _speech));
        speechOnly.Add(Check("OnlyInUse", s.OnlyWhenMicrophoneInUse, (x, v) => x with { OnlyWhenMicrophoneInUse = v }));
        var help = Note(ForeColor);
        help.Text = Strings.Get(byHeadset ? "Trigger.HeadsetHelp" : "OnlyInUseHelp");
        help.Visible = true;

        Section("Detection");
        var trigger = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        trigger.Items.AddRange([.. Enum.GetValues<MuteTrigger>().Select(t => (object)new Choice(t.ToString(), Strings.Get("Trigger." + t)))]);
        trigger.SelectedIndex = (int)s.Trigger;
        trigger.SelectedIndexChanged += (_, _) => ChangeAndRebuild(x => x with { Trigger = (MuteTrigger)trigger.SelectedIndex });
        Row("Trigger", trigger);
        speechOnly.Add(Slider("Sensitivity", 5, 95, (int)Math.Round(s.VoiceSensitivity * 100), 5, "{0}%", (x, v) => x with { VoiceSensitivity = v / 100.0 }));
        tuning.Add(Slider("MinimumLevel", -90, -20, s.MinimumLevelDb, 5, "{0} dB", (x, v) => x with { MinimumLevelDb = v }));
        tuning.Add(Slider("Activation", 0, 500, s.SpeechActivationMs, 10, "{0} ms", (x, v) => x with { SpeechActivationMs = v }));
        var release = Slider("Release", 200, 5000, s.SpeechReleaseMs, 100, "{0} ms", (x, v) => x with { SpeechReleaseMs = v });
        speechOnly.ForEach(c => c.Visible = !byHeadset);
        tuning.ForEach(c => c.Visible = !byHeadset && _advanced);
        release.Visible = _advanced;

        Check("PauseDuringCalls", s.PauseDuringCalls, (x, v) => x with { PauseDuringCalls = v });
        var callHelp = Note(ForeColor);
        callHelp.Text = Strings.Get("PauseDuringCallsHelp");
        callHelp.Visible = true;
        var calls = new TextBox { Text = string.Join(", ", s.CallApplications) };
        calls.TextChanged += (_, _) => Change("Calls", x => x with { CallApplications = calls.Text.Split(',') });
        Row("CallApplications", calls).Visible = _advanced;

        Section("Activity");
        _activity = new ListBox { Size = new Size(ContentWidth, 92), IntegralHeight = false, SelectionMode = SelectionMode.None, AccessibleName = Strings.Get("Activity") };
        _shownEvents = null;
        _column.Controls.Add(_activity);
        var activityHelp = Note(ForeColor);
        activityHelp.Text = Strings.Get("Activity.Help");
        activityHelp.Visible = true;

        _column = right;
        Section("Muting");
        var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        mode.Items.AddRange([.. Enum.GetValues<MuteMode>().Select(m => (object)new Choice(m.ToString(), Strings.Get("Mode." + m)))]);
        mode.SelectedIndex = (int)s.MuteMode;
        mode.SelectedIndexChanged += (_, _) =>
        {
            var selected = (MuteMode)mode.SelectedIndex;

            // At 0 % "lower the volume" would be the same as silence.
            if (selected == MuteMode.AudioDucking && _settings.Current.MutedVolumePercent == 0)
            {
                ChangeAndRebuild(x => x with { MuteMode = selected, MutedVolumePercent = 20 });
                return;
            }

            Change("Mode", x => x with { MuteMode = selected });
            ShowModeOptions(selected);
        };
        Row("Mode", mode);
        Check("PauseMedia", s.PauseMedia, (x, v) => x with { PauseMedia = v });
        _volumeRow = Slider("MutedVolume", 0, 100, s.MutedVolumePercent, 5, "{0}%", (x, v) => x with { MutedVolumePercent = v });
        _fadeRow = Slider("Fade", 0, 1000, s.RestoreFadeMs, 50, "{0} ms", (x, v) => x with { RestoreFadeMs = v });
        _applications = ApplicationList(s);
        Row(null, MakeButton("TestMute", () => _coordinator.TestMute(TimeSpan.FromSeconds(2))));

        Section("System");
        _startup = Check("StartWithWindows", s.StartWithWindows, (x, v) => x with { StartWithWindows = v });
        Check("StartMinimized", s.StartMinimized, (x, v) => x with { StartMinimized = v });
        Check("Notifications", s.ShowNotifications, (x, v) => x with { ShowNotifications = v });
        var hotkey = new TextBox { Text = s.GlobalHotkey, ReadOnly = true, ShortcutsEnabled = false };
        hotkey.KeyDown += (_, e) => CaptureHotkey(hotkey, e);
        hotkey.AccessibleDescription = Strings.Get("HotkeyHelp");
        Row("Hotkey", hotkey);
        var hotkeyHelp = Note(ForeColor);
        hotkeyHelp.Text = Strings.Get("HotkeyHelp");
        hotkeyHelp.Visible = true;
        _hotkeyError = Note(ErrorColor);
        _hotkeyError.Text = Strings.Get("HotkeyFailed");
        var language = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        Strings.Load(Strings.UserFolder);
        Choice[] languages = [new Choice("auto", Strings.Get("LanguageAuto")), .. Strings.Available.Select(l => new Choice(l.Code, l.Name))];
        language.Items.AddRange(languages);
        language.SelectedIndex = Math.Max(0, Array.FindIndex(languages, l => l.Id.Equals(s.Language, StringComparison.OrdinalIgnoreCase)));
        language.SelectedIndexChanged += (_, _) => ChangeAndRebuild(x => x with { Language = ((Choice)language.SelectedItem!).Id });
        Row("Language", language);
        Row(null, MakeButton("AddLanguage", AddLanguage)).Visible = _advanced;

        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 14, 0, 0) };
        var reset = MakeButton("Reset", () =>
        {
            var current = _settings.Current;
            var question = Strings.Format(
                "ResetConfirm", current.Profiles.Count(p => !Profile.IsBuiltIn(p.Name)), current.Rules.Count);
            if (MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                ChangeAndRebuild(_ => new AppSettings());
            }
        });
        var close = MakeButton("Close", Close);
        CancelButton = close;
        var advanced = MakeButton(_advanced ? "Simple" : "Advanced", () =>
        {
            _advanced = !_advanced;
            ChangeAndRebuild(x => x);
        });
        buttons.Controls.AddRange([advanced, MakeButton("Diagnostics", _owner.SaveDiagnostics), reset, close]);
        _root.Controls.Add(buttons);

        Controls.Add(_root);
        FillDevices();
        ShowModeOptions(s.MuteMode);
        RefreshStatus();
        _loading = false;
    }

    private static Color ErrorColor => ThemeColor(Color.FromArgb(255, 138, 128), Color.FromArgb(176, 0, 32));

    private static Color WarningColor => ThemeColor(Color.FromArgb(255, 183, 77), Color.FromArgb(138, 75, 0));

    /// <summary>Both variants reach a contrast of 4.5:1; high contrast themes keep their own colours.</summary>
    private static Color ThemeColor(Color dark, Color light) =>
        SystemInformation.HighContrast ? SystemColors.WindowText : Application.IsDarkModeEnabled ? dark : light;

    private static FlowLayoutPanel Column() => new()
    {
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Margin = Padding.Empty,
    };

    private static Button MakeButton(string key, Action click)
    {
        var button = new Button { Text = Strings.Get(key), AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
        button.Click += (_, _) => click();
        return button;
    }

    private void AddLanguage()
    {
        MessageBox.Show(this, Strings.Get("AddLanguageInfo"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        try
        {
            Strings.WriteTemplate();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _owner.OpenFolder(Strings.UserFolder);
    }

    private void ShowActivity(IReadOnlyList<MuteEvent> events)
    {
        if (ReferenceEquals(events, _shownEvents))
        {
            return;
        }

        _shownEvents = events;
        _activity.BeginUpdate();
        _activity.Items.Clear();
        foreach (var mute in events)
        {
            var seconds = mute.Duration is { } duration ? duration.TotalSeconds.ToString("F1") : "...";
            var start = mute.Start.ToString("T");
            _activity.Items.Add(mute.Reason switch
            {
                MuteReason.Manual => Strings.Format("Activity.Manual", start, seconds),
                MuteReason.HeadsetCallMode => Strings.Format("Activity.CallMode", start, seconds),
                _ => Strings.Format("Activity.Speech", start, seconds),
            });
        }

        if (events.Count == 0)
        {
            _activity.Items.Add(Strings.Get("Activity.None"));
        }

        _activity.EndUpdate();
    }

    private void Section(string key)
    {
        _column.Controls.Add(new Label
        {
            Text = Strings.Get(key),
            Font = new Font("Segoe UI Semibold", 11f),
            AutoSize = true,
            Margin = new Padding(0, 14, 0, 4),
        });
    }

    private Label Note(Color color)
    {
        var label = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(ContentWidth, 0),
            ForeColor = color,
            Visible = false,
            Margin = new Padding(0, 2, 0, 4),
        };
        _column.Controls.Add(label);
        return label;
    }

    private CheckBox Check(string key, bool value, Func<AppSettings, bool, AppSettings> change)
    {
        var box = new CheckBox { Text = Strings.Get(key), Checked = value, AutoSize = true, Margin = new Padding(0, 3, 0, 3) };
        box.CheckedChanged += (_, _) => Change(key, s => change(s, box.Checked));
        _column.Controls.Add(box);
        return box;
    }

    private TableLayoutPanel Row(string? labelKey, Control content)
    {
        var row = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 2, 0, 2),
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelWidth));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ContentWidth - LabelWidth));
        if (labelKey is not null)
        {
            row.Controls.Add(new Label { Text = Strings.Get(labelKey), AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            content.AccessibleName ??= Strings.Get(labelKey);
        }

        if (content is not (Label or Button))
        {
            content.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        }

        row.Controls.Add(content, 1, 0);
        _column.Controls.Add(row);
        return row;
    }

    private Control Slider(string key, int minimum, int maximum, int value, int step, string format, Func<AppSettings, int, AppSettings> change)
    {
        var track = new TrackBar
        {
            Minimum = minimum / step,
            Maximum = maximum / step,
            Value = Math.Clamp(value / step, minimum / step, maximum / step),
            TickStyle = TickStyle.None,
            AutoSize = false,
            Height = 26,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            AccessibleName = $"{Strings.Get(key)} {string.Format(format, value)}",
        };
        var text = new Label { Text = string.Format(format, value), AutoSize = true, Anchor = AnchorStyles.Right };
        track.ValueChanged += (_, _) =>
        {
            text.Text = string.Format(format, track.Value * step);
            track.AccessibleName = $"{Strings.Get(key)} {text.Text}";
            Change(key, s => change(s, track.Value * step));
        };
        var panel = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Height = 28, Margin = Padding.Empty };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 66));
        panel.Controls.Add(track, 0, 0);
        panel.Controls.Add(text, 1, 0);
        return Row(key, panel);
    }

    private ComboBox DeviceBox(string key, Func<AppSettings, string, AppSettings> change)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        box.SelectedIndexChanged += (_, _) =>
        {
            if (box.SelectedItem is Choice choice)
            {
                Change(key, s => change(s, choice.Id));
            }
        };
        Row(key, box);
        return box;
    }

    private Control ApplicationList(AppSettings settings)
    {
        var list = new CheckedListBox { CheckOnClick = true, Height = 104, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle };
        var names = KnownApplications.Defaults
            .Concat(RunningApplications(settings.OutputDeviceId))
            .Concat(settings.ExcludedApplications)
            .Append(KnownApplications.SystemSounds)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            // A tick cannot express ducking and the like; such rules are not offered here, so they cannot be lost.
            .Where(name => !settings.Rules.Any(r => r.Policy != RulePolicy.Exclude
                && ApplicationRules.CleanName(r.Application).Equals(name, StringComparison.OrdinalIgnoreCase)));
        foreach (var name in names)
        {
            list.Items.Add(name, !settings.ExcludedApplications.Contains(name, StringComparer.OrdinalIgnoreCase));
        }

        list.ItemCheck += (_, e) =>
        {
            var name = (string)list.Items[e.Index];
            var excluded = e.NewValue != CheckState.Checked;
            Change("App:" + name, s => s with
            {
                ExcludedApplications =
                [
                    .. s.ExcludedApplications.Where(a => !a.Equals(name, StringComparison.OrdinalIgnoreCase)),
                    .. excluded ? [name] : Array.Empty<string>(),
                ],
            });
        };
        return Row("Applications", list);
    }

    private List<string> RunningApplications(string outputId)
    {
        var names = new List<string>();
        foreach (var endpoint in _outputs.OpenTargets(outputId))
        {
            foreach (var session in _outputs.OpenSessions(endpoint.Id))
            {
                names.Add(session.Application);
                session.Dispose();
            }

            endpoint.Dispose();
        }

        return names;
    }

    private void FillDevices()
    {
        var loading = _loading;
        _loading = true;
        Fill(_microphone, _devices.GetMicrophones(), _settings.Current.MicrophoneDeviceId);
        var outputs = _devices.GetOutputs();
        Fill(_output, outputs, _settings.Current.OutputDeviceId);
        var chosen = _settings.Current.OutputDeviceId;
        SetNote(_loudspeaker, _settings.Current.Trigger == MuteTrigger.Speech
            && outputs.Any(o => o.IsLoudspeaker && (chosen == AppSettings.DefaultDevice ? o.IsDefault : o.Id == chosen)));
        _loading = loading;

        static void Fill(ComboBox box, IReadOnlyList<AudioDeviceInfo> devices, string selected)
        {
            var current = devices.FirstOrDefault(d => d.IsDefault)?.Name;
            var choices = new List<Choice>
            {
                new(AppSettings.DefaultDevice, Strings.Get("DefaultDevice") + (current is null ? "" : $" - {current}")),
            };
            choices.AddRange(devices.Select(d => new Choice(d.Id, d.Name)));
            if (choices.TrueForAll(c => c.Id != selected))
            {
                choices.Add(new Choice(selected, Strings.Get("MissingDevice")));
            }

            box.BeginUpdate();
            box.Items.Clear();
            box.Items.AddRange([.. choices]);
            box.SelectedIndex = choices.FindIndex(c => c.Id == selected);
            box.DropDownWidth = Math.Max(box.Width, choices.Max(c => TextRenderer.MeasureText(c.Text, box.Font).Width) + 24);
            box.EndUpdate();
        }
    }

    private void ShowModeOptions(MuteMode mode)
    {
        _volumeRow.Visible = mode == MuteMode.AudioDucking;
        _fadeRow.Visible = _advanced && mode != MuteMode.ApplicationMuting;
        _applications.Visible = mode == MuteMode.ApplicationMuting;
        if (IsHandleCreated)
        {
            FitToScreen();
        }
    }

    private void CaptureHotkey(TextBox box, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Tab)
        {
            return;
        }

        e.SuppressKeyPress = true;
        if (e.KeyCode is Keys.Back or Keys.Delete)
        {
            box.Text = "";
        }
        else if (Hotkey.TryParse(Hotkey.Format(e), out _))
        {
            box.Text = Hotkey.Format(e);
        }
        else
        {
            return;
        }

        Change("Hotkey", s => s with { GlobalHotkey = box.Text });
    }

    private void Change(string key, Func<AppSettings, AppSettings> change)
    {
        if (_loading)
        {
            return;
        }

        _pending[key] = change; // sliders fire often; only the last value per control is saved
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void Flush()
    {
        _saveTimer.Stop();
        if (_pending.Count == 0)
        {
            return;
        }

        var changes = _pending.Values.ToList();
        _pending.Clear();
        _settings.Update(s => changes.Aggregate(s, (current, change) => change(current)));
    }

    private void ChangeAndRebuild(Func<AppSettings, AppSettings> change)
    {
        if (_loading)
        {
            return;
        }

        Flush();
        _settings.Update(change);
        Rebuild();
    }

    // Deferred: the control that raised the event is about to be disposed.
    private void Rebuild() =>
        BeginInvoke(() =>
        {
            SuspendLayout();
            Controls.Remove(_root);
            _root.Dispose();
            _shownNotes.Clear();
            AutoScrollPosition = Point.Empty;
            BuildContent();
            _root.Scale(new SizeF(DeviceDpi / 96f, DeviceDpi / 96f));
            ResumeLayout(true);
            FitToScreen();
        });

    private void OnSettingsChanged(AppSettings settings)
    {
        if (settings.ActiveProfile != _profile)
        {
            // Another profile: what still waits belongs to the old one, and every control shows stale values.
            _profile = settings.ActiveProfile;
            _saveTimer.Stop();
            _pending.Clear();
            Rebuild();
            return;
        }

        // The tray menu and the shortcut can change these while the window is open.
        _loading = true;
        _enabled.Checked = settings.Enabled;
        _startup.Checked = settings.StartWithWindows;
        _loading = false;
        FillDevices();
    }

    private void OnDevicesChanged()
    {
        if (IsHandleCreated)
        {
            BeginInvoke(FillDevices);
        }
    }

    private void RefreshStatus()
    {
        var status = _coordinator.Status;
        _header.Show(TrayIcons.GlyphOf(status), TrayIconController.StatusText(status));
        _meter.Set(status.Level, TrayIcons.ColorOf(status.IsSpeech ? TrayGlyph.Muted : TrayGlyph.Listening));
        SetText(_speech, Strings.Get(status.IsSpeech ? "SpeechYes" : "SpeechNo"));
        ShowActivity(status.RecentMutes);
        if (status.Problem != StatusProblem.None)
        {
            SetText(_problem, Strings.Get("Problem." + status.Problem));
        }

        SetNote(_problem, status.Problem != StatusProblem.None);
        SetNote(_bluetooth, status.Microphone?.IsBluetooth == true);
        SetNote(_saveError, _settings.SaveFailed);
        SetNote(_hotkeyError, !_owner.HotkeyRegistered);
    }

    private void SetNote(Label note, bool visible)
    {
        // Visible reads false while the window is hidden, so the wanted state is tracked separately.
        if (visible ? _shownNotes.Add(note) : _shownNotes.Remove(note))
        {
            note.Visible = visible;
            if (IsHandleCreated)
            {
                FitToScreen();
            }
        }
    }

    private static void SetText(Label label, string text)
    {
        if (label.Text != text)
        {
            label.Text = text;
        }
    }

    private sealed record Choice(string Id, string Text)
    {
        public override string ToString() => Text;
    }
}

/// <summary>Large state symbol with its description.</summary>
internal sealed class StatusHeader : Control
{
    private TrayGlyph _glyph;

    public StatusHeader()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.StaticText;
        Margin = new Padding(0, 0, 0, 8);
    }

    public void Show(TrayGlyph glyph, string text)
    {
        if (_glyph != glyph || Text != text)
        {
            _glyph = glyph;
            Text = text;
            AccessibleName = text;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var size = Height * 0.8f;
        var offset = (Height - size) / 2;
        var state = e.Graphics.Save();
        e.Graphics.TranslateTransform(0, offset);
        using (var image = new Bitmap((int)size, (int)size))
        {
            using (var g = Graphics.FromImage(image))
            {
                TrayIcons.Draw(g, _glyph, size);
            }

            e.Graphics.DrawImageUnscaled(image, 0, 0);
        }

        e.Graphics.Restore(state);
        using var font = new Font("Segoe UI Semibold", 13f);
        var left = (int)(size + offset * 3);
        TextRenderer.DrawText(
            e.Graphics, Text, font, new Rectangle(left, 0, Width - left, Height), ForeColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>Logarithmic input level, -60 dB to 0 dB.</summary>
internal sealed class LevelMeter : Control
{
    private float _shown;
    private Color _color;

    public LevelMeter()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.ProgressBar;
    }

    public void Set(float rms, Color color)
    {
        var target = Math.Clamp(1 + 20 * MathF.Log10(Math.Max(rms, 1e-6f)) / 60, 0, 1);
        var next = target > _shown ? target : _shown + (target - _shown) * 0.3f;
        if (Math.Abs(next - _shown) > 0.002f || color != _color)
        {
            _shown = next;
            _color = color;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var track = new SolidBrush(Color.FromArgb(70, 128, 128, 128));
        using var bar = new SolidBrush(_color);
        e.Graphics.FillRectangle(track, ClientRectangle);
        e.Graphics.FillRectangle(bar, 0, 0, Width * _shown, Height);
    }
}

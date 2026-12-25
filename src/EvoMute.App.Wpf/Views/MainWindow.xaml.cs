using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using EvoMute.Desktop.Controls;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views;

public partial class MainWindow : Window
{
    /// <summary>Below this width the side bar shows icons only.</summary>
    private const double CompactWidth = 900;

    /// <summary>Below this height the header and the side bar move together.</summary>
    private const double ShortHeight = 640;

    private const int HitTest = 0x84;
    private const int NonClientDown = 0xA1;
    private const int NonClientUp = 0xA2;
    private const int NonClientLeave = 0x2A2;
    private const int OnMaximizeButton = 9;

    private readonly SettingsViewModel _settings;
    private readonly MainViewModel _model;

    // Ten times a second is smooth enough for a level meter.
    private readonly DispatcherTimer _meter = new() { Interval = TimeSpan.FromMilliseconds(100) };

    public MainWindow(MainViewModel model)
    {
        _model = model;
        _settings = model.Settings;
        InitializeComponent();
        DataContext = model;
        var scale = TextScale.Factor;
        Root.LayoutTransform = new ScaleTransform(scale, scale);
        Width = Math.Min(Width * scale, SystemParameters.WorkArea.Width - 16);
        Height = Math.Min(Height * scale, SystemParameters.WorkArea.Height - 16);
        _settings.PropertyChanged += OnSettingsChanged;
        model.PropertyChanged += OnModelChanged;
        _meter.Tick += (_, _) => Poll();
        IsVisibleChanged += (_, _) => RunMeter();
        StateChanged += (_, _) =>
        {
            RunMeter();
            ShowState();
        };
        SizeChanged += (_, _) =>
        {
            _model.IsCompact = ActualWidth / scale < CompactWidth;
            _model.IsShort = ActualHeight / scale < ShortHeight;
            ((WindowChrome)GetValue(WindowChrome.WindowChromeProperty)).CaptionHeight = (_model.IsShort ? 62 : 88) * scale;
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ((HwndSource)PresentationSource.FromVisual(this)).AddHook(OnMessage);
        ShowState();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        TypedText.Commit(Keyboard.FocusedElement);
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _meter.Stop();
        _settings.PropertyChanged -= OnSettingsChanged;
        _model.PropertyChanged -= OnModelChanged;
        base.OnClosed(e);
    }

    // Nothing to draw while minimized, so nothing is polled either.
    private void RunMeter()
    {
        var seen = IsVisible && WindowState != WindowState.Minimized;
        _settings.ShowsLevels(seen);
        if (seen)
        {
            Poll();
            _meter.Start();
        }
        else
        {
            _meter.Stop();
        }
    }

    /// <summary>For tests, which move the picture on by themselves.</summary>
    internal void StopPolling() => _meter.Stop();

    private void Poll()
    {
        _settings.Refresh();
        _model.Overview.Refresh();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        // An empty name means everything changed, the language possibly too.
        if (string.IsNullOrEmpty(e.PropertyName))
        {
            Localizer.Instance.Refresh();
        }

        // Each step begins at its first question.
        if (_step != _settings.OnboardingStep)
        {
            _step = _settings.OnboardingStep;
            if (_step > 0)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Onboarding.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)));
            }
        }
    }

    private Section _section = Section.Overview;
    private int _step;

    // The button that opened a page inside Settings disappears with it, and the focus would be lost.
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.Section))
        {
            return;
        }

        var from = _section;
        _section = _model.Section;
        if (_model.IsSubPage)
        {
            FocusLater("Back");
        }
        else if (_section == Section.Settings && from > Section.Settings)
        {
            FocusLater("Page." + from);
        }
    }

    private void FocusLater(string id) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        Buttons(this).FirstOrDefault(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetAutomationId(b) == id)?.Focus());

    private static IEnumerable<System.Windows.Controls.Button> Buttons(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            foreach (var button in child is System.Windows.Controls.Button found ? [found] : Buttons(child))
            {
                yield return button;
            }
        }
    }

    private void ShowState()
    {
        var maximized = WindowState == WindowState.Maximized;
        Look.SetIcon(Maximize, (Geometry)FindResource(maximized ? "Icon.CaptionRestore" : "Icon.CaptionMaximize"));

        // Windows lets a maximized window reach over the edges of the screen by the width of its border.
        var scale = Math.Max(0.5, TextScale.Factor);
        var border = SystemParameters.WindowResizeBorderThickness;
        var padding = maximized ? GetSystemMetrics(92) / VisualTreeHelper.GetDpi(this).DpiScaleX : 0;
        Root.Margin = maximized
            ? new Thickness(
                (border.Left + padding) / scale,
                (border.Top + padding) / scale,
                (border.Right + padding) / scale,
                (border.Bottom + padding) / scale)
            : default;
    }

    // "Settings" is selected already while one of its pages is open; a click then leads back to it.
    private void OnSettingsEntry(object sender, MouseButtonEventArgs e)
    {
        if (_model.IsSubPage && e.OriginalSource is DependencyObject source
            && Pages.ItemContainerGenerator.ContainerFromIndex((int)Section.Settings) is Visual entry
            && source is Visual visual && entry.IsAncestorOf(visual))
        {
            _model.BackCommand.Execute(null);
        }
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (_settings.IsOnboarding && (key == Key.BrowserBack || (key == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt)))
        {
            if (_settings.OnboardingCanGoBack)
            {
                _settings.OnboardingBackCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None)
        {
            return;
        }

        if (_settings.IsOnboarding)
        {
            e.Handled = true; // never accidentally dismiss onboarding on Escape
            return;
        }

        if (_model.Section == Section.Shortcuts && _settings.Shortcuts.Any(s => s.Recording))
        {
            return; // let ShortcutsPage cancel active recording instead of navigating back
        }

        if (_model.Section == Section.Applications)
        {
            if (_model.Applications.IsAdding)
            {
                _model.Applications.IsAdding = false;
                e.Handled = true;
                return;
            }

            if (_model.Applications.IsSelecting)
            {
                _model.Applications.IsSelecting = false;
                e.Handled = true;
                return;
            }

            if (_model.Applications.Search.Length > 0)
            {
                _model.Applications.Search = "";
                e.Handled = true;
                return;
            }
        }

        if (_model.IsSubPage)
        {
            _model.BackCommand.Execute(null);
            e.Handled = true;
        }
    }

    private bool _maximizePressed;

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseCommand(object sender, ExecutedRoutedEventArgs e) => Close();

    // Windows 11 offers its snap layouts only over something that says it is the maximize button.
    private IntPtr OnMessage(IntPtr window, int message, IntPtr word, IntPtr value, ref bool handled)
    {
        switch (message)
        {
            case HitTest when IsOverMaximize(value):
                Maximize.Tag = "Hot";
                handled = true;
                return OnMaximizeButton;
            case HitTest or NonClientLeave:
                Maximize.Tag = null;
                if (message == NonClientLeave)
                {
                    _maximizePressed = false;
                }

                break;
            case NonClientDown when word == OnMaximizeButton:
                _maximizePressed = true;
                handled = true;
                break;
            case NonClientUp when word == OnMaximizeButton:
                handled = true;
                if (_maximizePressed)
                {
                    _maximizePressed = false;
                    OnMaximize(this, new RoutedEventArgs());
                }

                break;
        }

        return IntPtr.Zero;
    }

    private bool IsOverMaximize(IntPtr position)
    {
        if (!Maximize.IsVisible || PresentationSource.FromVisual(Maximize) is null)
        {
            return false;
        }

        var packed = position.ToInt64();
        var point = Maximize.PointFromScreen(new System.Windows.Point((short)packed, (short)(packed >> 16)));
        return point is { X: >= 0, Y: >= 0 } && point.X < Maximize.ActualWidth && point.Y < Maximize.ActualHeight;
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetSystemMetrics(int index);
}

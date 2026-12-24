using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Wpf.Ui.Controls;
using EvoMute.App;
using EvoMute.Infrastructure;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views;

public partial class MainWindow : FluentWindow
{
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
        model.Watch();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 16);
        _settings.PropertyChanged += OnSettingsChanged;
        _meter.Tick += (_, _) => Poll();
        IsVisibleChanged += (_, _) => RunMeter();
        StateChanged += (_, _) => RunMeter();
        ShowGlyph();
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
        else if (e.PropertyName == nameof(SettingsViewModel.Glyph))
        {
            ShowGlyph();
        }
    }

    private void ShowGlyph()
    {
        using var icon = TrayIcons.Create(_settings.Glyph, 64);
        StateIcon.Source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
    }

    private void OnCloseCommand(object sender, ExecutedRoutedEventArgs e) => Close();
}

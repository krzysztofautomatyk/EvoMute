using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;

namespace EvoMute.Desktop.Controls;

/// <summary>
/// The microphone level of the last seconds as bars, the newest on the right. Flat dots while nothing is measured: it never
/// shows a signal that is not there. Screen readers see a read-only value, like a progress bar.
/// </summary>
public sealed class Waveform : FrameworkElement
{
    /// <summary>As many and as wide as in the approved picture.</summary>
    public const int Bars = 51;

    private const double BarWidth = 7;
    private const double Flat = 5;

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(Waveform), new FrameworkPropertyMetadata(0.0));

    public static readonly DependencyProperty IsLiveProperty = DependencyProperty.Register(
        nameof(IsLive), typeof(bool), typeof(Waveform), new FrameworkPropertyMetadata(false, OnLiveChanged));

    public static readonly DependencyProperty TickProperty = DependencyProperty.Register(
        nameof(Tick), typeof(int), typeof(Waveform), new FrameworkPropertyMetadata(0, OnTick));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(Waveform),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>"Animation effects" of Windows; tests answer for themselves.</summary>
    internal static Func<bool> Moves { get; set; } = () => SystemParameters.ClientAreaAnimation;

    private readonly double[] _levels = new double[Bars];

    /// <summary>0..1.</summary>
    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>The microphone is being measured.</summary>
    public bool IsLive
    {
        get => (bool)GetValue(IsLiveProperty);
        set => SetValue(IsLiveProperty, value);
    }

    /// <summary>Changes once per measurement; two equal levels in a row are two bars.</summary>
    public int Tick
    {
        get => (int)GetValue(TickProperty);
        set => SetValue(TickProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    /// <summary>The bars from left to right, 0..1; for tests.</summary>
    internal IReadOnlyList<double> Levels => _levels;

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    protected override void OnRender(DrawingContext context)
    {
        if (Fill is not { } fill || ActualWidth < BarWidth)
        {
            return;
        }

        var pitch = (ActualWidth - BarWidth) / (Bars - 1);
        var width = Math.Min(BarWidth, pitch * 0.6);
        for (var i = 0; i < Bars; i++)
        {
            var level = IsLive ? _levels[i] : 0;
            var height = Flat + (level * Math.Max(0, ActualHeight - Flat));
            if (IsLive)
            {
                // Quiet moments step back, as in the approved picture.
                context.PushOpacity(0.55 + (0.45 * Math.Min(1, level * 2)));
            }

            context.DrawRoundedRectangle(
                fill, null, new Rect(i * pitch, (ActualHeight - height) / 2, width, height), width / 2, Math.Min(width, height) / 2);
            if (IsLive)
            {
                context.Pop();
            }
        }
    }

    private static void OnLiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var wave = (Waveform)d;
        Array.Clear(wave._levels);
        wave.InvalidateVisual();
    }

    private static void OnTick(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var wave = (Waveform)d;
        if (!wave.IsLive)
        {
            return;
        }

        if (Moves())
        {
            Array.Copy(wave._levels, 1, wave._levels, 0, Bars - 1);
            wave._levels[^1] = wave.Level;
        }
        else
        {
            // Animations are off in Windows: a meter that grows from the middle instead of a moving picture.
            for (var i = 0; i < Bars; i++)
            {
                var distance = Math.Abs(i - (Bars / 2)) / (Bars / 2.0);
                wave._levels[i] = distance <= wave.Level ? 0.5 : 0;
            }
        }

        wave.InvalidateVisual();
    }

    private sealed class Peer(Waveform owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        public bool IsReadOnly => true;

        public double LargeChange => double.NaN;

        public double SmallChange => double.NaN;

        public double Maximum => 100;

        public double Minimum => 0;

        public double Value => owner.IsLive ? Math.Round(owner.Level * 100) : 0;

        public void SetValue(double value) => throw new InvalidOperationException();

        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ProgressBar;

        protected override string GetClassNameCore() => nameof(Waveform);

        protected override string GetItemStatusCore() => Value.ToString(CultureInfo.CurrentCulture) + "%";
    }
}

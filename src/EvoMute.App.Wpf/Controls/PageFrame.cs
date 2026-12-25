using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace EvoMute.Desktop.Controls;

/// <summary>A page: its title, a way back when it lies inside Settings, and a body that scrolls.</summary>
public sealed class PageFrame : HeaderedContentControl
{
    public static readonly DependencyProperty BackCommandProperty = DependencyProperty.Register(
        nameof(BackCommand), typeof(ICommand), typeof(PageFrame));

    public static readonly DependencyProperty ScrollsProperty = DependencyProperty.Register(
        nameof(Scrolls), typeof(bool), typeof(PageFrame), new PropertyMetadata(true));

    public PageFrame() => Focusable = false;

    public ICommand? BackCommand
    {
        get => (ICommand?)GetValue(BackCommandProperty);
        set => SetValue(BackCommandProperty, value);
    }

    /// <summary>False for a page that scrolls a part of itself.</summary>
    public bool Scrolls
    {
        get => (bool)GetValue(ScrollsProperty);
        set => SetValue(ScrollsProperty, value);
    }
}

/// <summary>Attached settings that the templates in Styles.xaml read.</summary>
public static class Look
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.RegisterAttached(
        "Icon", typeof(System.Windows.Media.Geometry), typeof(Look));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.RegisterAttached(
        "Label", typeof(string), typeof(Look));

    public static readonly DependencyProperty QuietWheelProperty = DependencyProperty.RegisterAttached(
        "QuietWheel", typeof(bool), typeof(Look), new PropertyMetadata(false, OnQuietWheel));

    public static readonly DependencyProperty DoneProperty = DependencyProperty.RegisterAttached(
        "Done", typeof(bool), typeof(Look));

    public static bool GetDone(DependencyObject o) => (bool)o.GetValue(DoneProperty);

    public static void SetDone(DependencyObject o, bool value) => o.SetValue(DoneProperty, value);

    public static System.Windows.Media.Geometry? GetIcon(DependencyObject o) => (System.Windows.Media.Geometry?)o.GetValue(IconProperty);

    public static void SetIcon(DependencyObject o, System.Windows.Media.Geometry? value) => o.SetValue(IconProperty, value);

    public static string? GetLabel(DependencyObject o) => (string?)o.GetValue(LabelProperty);

    public static void SetLabel(DependencyObject o, string? value) => o.SetValue(LabelProperty, value);

    public static bool GetQuietWheel(DependencyObject o) => (bool)o.GetValue(QuietWheelProperty);

    public static void SetQuietWheel(DependencyObject o, bool value) => o.SetValue(QuietWheelProperty, value);

    // The wheel over a closed list would change the device or the mode while the user only scrolls the page.
    // A list that has nothing to scroll would swallow the wheel as well.
    private static void OnQuietWheel(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement box && e.NewValue is true)
        {
            box.PreviewMouseWheel += (_, wheel) =>
            {
                if (box is System.Windows.Controls.ComboBox { IsDropDownOpen: true } or ScrollViewer { ScrollableHeight: > 0 }
                    || VisualParent(box) is not { } parent)
                {
                    return;
                }

                wheel.Handled = true;
                parent.RaiseEvent(new MouseWheelEventArgs(wheel.MouseDevice, wheel.Timestamp, wheel.Delta)
                {
                    RoutedEvent = UIElement.MouseWheelEvent,
                    Source = box,
                });
            };
        }
    }

    private static UIElement? VisualParent(DependencyObject element) =>
        System.Windows.Media.VisualTreeHelper.GetParent(element) as UIElement;
}

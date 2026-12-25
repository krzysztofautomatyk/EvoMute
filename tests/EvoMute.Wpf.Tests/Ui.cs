using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EvoMute.Core;
using EvoMute.Desktop.ViewModels;
using EvoMute.Desktop.Views;

namespace EvoMute.Desktop.Tests;

/// <summary>
/// The real main window on a thread of its own, outside the screen. The look of Windows (theme, accent, contrast) is
/// given by the test, so that the result does not depend on the settings of the computer.
/// </summary>
internal static class Ui
{
    private static readonly Lazy<Dispatcher> Thread = new(Start);

    public static readonly System.Windows.Media.Color SystemAccent = System.Windows.Media.Color.FromRgb(0, 0x78, 0xD4);

    public static void Run(Action action)
    {
        Exception? failed = null;
        Thread.Value.Invoke(() =>
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                failed = e;
            }
        });
        if (failed is not null)
        {
            ExceptionDispatchInfo.Throw(failed);
        }
    }

    /// <summary>Shows the window with a model, lets the test look at it and closes it.</summary>
    public static void Show(Harness h, Action<MainWindow, MainViewModel> look, double width = 1076, double height = 920, bool highContrast = false) =>
        Run(() =>
        {
            Appearance.Apply(h.Settings.Current, highContrast, systemIsDark: true, SystemAccent);
            using var model = h.OpenMain();
            Localizer.Instance.Refresh();
            var window = new MainWindow(model)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -20000,
                Top = 0,
                Width = width,
                Height = height,
                ShowActivated = false,
                ShowInTaskbar = false,
            };
            // As the program does it: the look is applied to a window that exists already.
            Appearance.Apply(h.Settings.Current, highContrast, systemIsDark: true, SystemAccent);
            try
            {
                window.Show();
                window.StopPolling();
                Settle();
                look(window, model);
            }
            finally
            {
                window.Close();
            }
        });

    /// <summary>Layout, bindings and rendering are done.</summary>
    public static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    public static BitmapSource Render(Window window, double scale = 1)
    {
        Settle();
        var root = (FrameworkElement)window.Content;
        var picture = new RenderTargetBitmap(
            (int)Math.Round(window.ActualWidth * scale), (int)Math.Round(window.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var context = back.RenderOpen())
        {
            context.DrawRectangle(window.Background, null, new Rect(0, 0, window.ActualWidth, window.ActualHeight));
        }

        picture.Render(back);
        picture.Render(root);
        picture.Freeze();
        return picture;
    }

    public static void Save(BitmapSource picture, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    public static IEnumerable<T> Find<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T wanted)
            {
                yield return wanted;
            }

            foreach (var deeper in Find<T>(child))
            {
                yield return deeper;
            }
        }
    }

    /// <summary>Where an element is in the window.</summary>
    public static Rect Place(FrameworkElement element, Window window) => element
        .TransformToAncestor((Visual)window.Content)
        .TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Controls.Waveform.Moves = () => true;
            Appearance.Load(app);
            Appearance.Apply(new AppSettings { Theme = AppTheme.Dark }, false, true, SystemAccent);
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "Window tests" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }
}

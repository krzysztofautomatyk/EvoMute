using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Desktop.ViewModels;
using EvoMute.Desktop.Views;

namespace EvoMute.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) => AppHost.Run(args, new WpfInterface());

    private sealed class WpfInterface : IUserInterface
    {
        public void Warn(string message) =>
            System.Windows.MessageBox.Show(message, "EvoMute", MessageBoxButton.OK, MessageBoxImage.Warning);

        public void Register(IServiceCollection services) => services
            .AddSingleton<IDialogs, WindowsDialogs>()
            .AddSingleton<IUiDispatcher>(_ => new DispatcherUi(Dispatcher.CurrentDispatcher))
            .AddSingleton<IGlobalHotkey, WindowsHotkey>()
            .AddSingleton<AppActions>()
            .AddSingleton<TrayViewModel>();

        public void Run(IServiceProvider services, SingleInstance instance, bool showSettings)
        {
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("EvoMute");
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ThemesDictionary());
            app.Resources.MergedDictionaries.Add(new ControlsDictionary());
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/EvoMute.Wpf;component/Themes/Styles.xaml"),
            });
            app.DispatcherUnhandledException += (_, e) =>
            {
                logger.LogError(e.Exception, "Unhandled UI exception");
                e.Handled = true;
            };

            var coordinator = services.GetRequiredService<ApplicationCoordinator>();
            var tray = services.GetRequiredService<TrayViewModel>();
            var ui = services.GetRequiredService<IUiDispatcher>();
            using var windows = new SettingsWindows(services, tray, ui);
            using var icon = new TrayView(tray);
            using var events = new SystemEventsBridge(services.GetRequiredService<IEvoMuteController>());

            tray.SettingsRequested += () => windows.Show();
            tray.ApplicationsRequested += () => windows.Show(Section.Applications);
            tray.ProfilesRequested += () => windows.Show(Section.Profiles);
            tray.ExitRequested += () =>
            {
                windows.Close();
                icon.Hide();
                coordinator.Dispose(); // restores audio before the message loop ends
                app.Shutdown();
            };
            instance.Listen(() => ui.Post(() => windows.Show()), () => ui.Post(icon.Exit));

            tray.Refresh();
            coordinator.Start();
            if (showSettings)
            {
                windows.Show();
            }

            app.Run();
        }
    }
}

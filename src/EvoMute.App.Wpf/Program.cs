using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Updates;
using EvoMute.Desktop.ViewModels;
using EvoMute.Desktop.Views;

namespace EvoMute.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Updating.RunInstallerHooks();
        var ui = new WpfInterface();
        return UpdateStartup.Guard(StartAction.Verify, () => AppHost.Run(args, ui), e =>
        {
            if (!ui.Verifying)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e); // an ordinary crash
            }

            Updating.RestartAfterFailedStart(args, e);
        });
    }

    private sealed class WpfInterface : IUserInterface
    {
        private StartAction _start;

        /// <summary>A new version that has not proved yet that it works.</summary>
        public bool Verifying => _start != StartAction.Normal;

        // Before anything that a broken version could fail on: services, migration, settings, devices, themes.
        public bool Starting()
        {
            _start = Updating.CheckStart();
            return _start == StartAction.RollBack && Updating.TryRollBack();
        }

        public void Warn(string message) =>
            System.Windows.MessageBox.Show(message, "EvoMute", MessageBoxButton.OK, MessageBoxImage.Warning);

        public void Register(IServiceCollection services) => services
            .AddSingleton<IDialogs, WindowsDialogs>()
            .AddSingleton<IUiDispatcher>(_ => new DispatcherUi(Dispatcher.CurrentDispatcher))
            .AddSingleton<IGlobalHotkey, WindowsHotkey>()
            .AddUpdates()
            .AddSingleton<AppActions>()
            .AddSingleton<TrayViewModel>();

        public void Run(IServiceProvider services, SingleInstance instance, bool showSettings)
        {
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("EvoMute");

            // The tray needs a message loop and nothing else of Windows Presentation Foundation. The application object
            // and its themes are loaded by the first window (SettingsWindows): most starts never open one.
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.UnhandledException += (_, e) =>
            {
                logger.LogError(e.Exception, "Unhandled UI exception");
                if (Verifying || e.Exception is OutOfMemoryException or AccessViolationException)
                {
                    return; // let UpdateStartup.Guard roll back a broken version or exit on fatal memory faults
                }

                e.Handled = true;
            };
            EventHandler<UnobservedTaskExceptionEventArgs> onUnobserved = (_, e) =>
            {
                logger.LogError(e.Exception, "Unobserved task exception");
                e.SetObserved();
            };
            TaskScheduler.UnobservedTaskException += onUnobserved;

            var updateStore = services.GetRequiredService<UpdateStore>();
            var updates = services.GetRequiredService<UpdateCoordinator>();
#if EVOMUTE_CRASH_TEST
            // Only in packages built to try the way back: scripts/pack-velopack.ps1 -Define EVOMUTE_CRASH_TEST.
            if (Environment.ProcessId > 0) // a condition, or the code after it would not compile
            {
                throw new InvalidOperationException("Deliberately broken version");
            }
#endif
            var coordinator = services.GetRequiredService<ApplicationCoordinator>();
            var tray = services.GetRequiredService<TrayViewModel>();
            var ui = services.GetRequiredService<IUiDispatcher>();
            using var windows = new SettingsWindows(services, tray, ui);
            using var icon = new TrayView(tray);
            using var events = new SystemEventsBridge(services.GetRequiredService<IEvoMuteController>());

            tray.SettingsRequested += () => windows.Show();
            tray.ApplicationsRequested += () => windows.Show(Section.Applications);
            tray.ProfilesRequested += () => windows.Show(Section.Profiles);
            tray.UpdatesRequested += () => windows.Show(Section.Updates);
            updates.Changed += state => ui.Post(() => tray.ShowUpdate(updates.ShouldNotify ? state.Version?.ToString() : null));
            tray.ExitRequested += () =>
            {
                windows.Close();
                icon.Hide();
                coordinator.Dispose(); // restores audio before the message loop ends
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
            };
            instance.Listen(() => ui.Post(() => windows.Show()), () => ui.Post(icon.Exit));
            services.GetRequiredService<UpdateHost>().Shutdown = icon.Exit;

            tray.Refresh();
            coordinator.Start();
            if (showSettings)
            {
                windows.Show();
            }

            // Asks nothing of the network unless the mode says so and a check is due.
            var seconds = 0;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            tray.ExitRequested += () => timer.Stop();
            timer.Tick += async (_, _) =>
            {
                try
                {
                    seconds += 15;
                    if (_start == StartAction.Verify && seconds >= 15 && coordinator.Status.State != EvoMuteState.Error)
                    {
                        _start = StartAction.Normal;
                        UpdateStartup.ConfirmHealthy(updateStore, DateTimeOffset.UtcNow);
                        logger.LogInformation("Version {Version} passed the check after updating", updates.CurrentVersion);
                    }

                    await updates.TickAsync();
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Update tick failed");
                }
            };
            timer.Start();

            try
            {
                Dispatcher.Run();
            }
            finally
            {
                timer.Stop();
                TaskScheduler.UnobservedTaskException -= onUnobserved;
            }

            if (Verifying && coordinator.Status.State != EvoMuteState.Error)
            {
                UpdateStartup.ExitedCleanly(updateStore);
            }
        }
    }
}

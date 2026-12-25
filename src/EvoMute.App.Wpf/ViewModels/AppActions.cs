using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using EvoMute.App;
using EvoMute.Core;
using EvoMute.Infrastructure;

namespace EvoMute.Desktop.ViewModels;

/// <summary>Commands that the tray menu and the settings window share.</summary>
public sealed class AppActions(
    IDialogs dialogs,
    IEvoMuteController controller,
    IAudioDeviceManager devices,
    ILogger<AppActions> logger)
{
    public void OpenLogs() => OpenFolder(AppPaths.Logs);

    public void OpenMicrophonePrivacy()
    {
        try
        {
            using var process = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo("ms-settings:privacy-microphone") { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            dialogs.Error(e.Message);
        }
    }

    /// <summary>Opens the page in the browser of the user; EvoMute itself loads nothing.</summary>
    public void OpenProjectPage(ProjectPage page)
    {
        try
        {
            dialogs.OpenLink(ProjectPages.AddressOf(page, Strings.CurrentCode));
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            logger.LogError(e, "The browser could not be opened");
            dialogs.Error(e.Message);
        }
    }

    public void ShowAbout() => dialogs.Info(Strings.Format("AboutText", ProductInfo.Version));

    public void AddLanguage()
    {
        dialogs.Info(Strings.Get("AddLanguageInfo"));
        try
        {
            Strings.WriteTemplate();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            dialogs.Error(e.Message);
            return;
        }

        OpenFolder(Strings.UserFolder);
    }

    public void SaveDiagnostics()
    {
        if (!dialogs.Confirm(Strings.Get("DiagnosticsInfo"))
            || dialogs.ChooseSaveFile($"EvoMute-{DateTime.Now:yyyyMMdd-HHmm}.zip") is not { } path)
        {
            return;
        }

        try
        {
            DiagnosticReport.Save(path, controller.Status, devices);
            dialogs.RevealFile(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or System.ComponentModel.Win32Exception)
        {
            logger.LogError(e, "Diagnostic report could not be saved");
            dialogs.Error(Strings.Format("DiagnosticsFailed", e.Message));
        }
    }

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            dialogs.OpenFolder(path);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Folder could not be opened");
            dialogs.Error(e.Message);
        }
    }
}

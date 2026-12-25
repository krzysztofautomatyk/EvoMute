using EvoMute.Core;
namespace EvoMute.Desktop.ViewModels;

/// <summary>Everything a view model needs from a window system, so that tests run without one.</summary>
public interface IDialogs
{
    void Info(string text);

    void Error(string text);

    /// <param name="action">What the button that agrees says; "OK" without it.</param>
    bool Confirm(string text, string? action = null);

    /// <summary>Returns null when the user cancels.</summary>
    string? ChooseSaveFile(string fileName, string filter = "ZIP|*.zip");

    /// <summary>Returns null when the user cancels.</summary>
    string? ChooseOpenFile(string filter);

    /// <summary>Returns the path of a program file, or null when the user cancels.</summary>
    string? ChooseProgram();

    void OpenFolder(string path);

    /// <summary>Opens an address in the browser.</summary>
    void OpenLink(string address);

    void RevealFile(string path);
}

/// <summary>Runs an action on the user interface thread.</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

/// <summary>Runs the latest action once after a short quiet time.</summary>
public interface IDebouncer
{
    void Schedule(Action action);

    void Cancel();
}

/// <summary>The system-wide shortcuts.</summary>
public interface IGlobalHotkey
{
    event Action<ShortcutAction>? Pressed;

    /// <summary>Replaces what is registered with the shortcuts of the settings.</summary>
    IReadOnlyDictionary<ShortcutAction, ShortcutState> Apply(AppSettings settings);

    void Release();
}

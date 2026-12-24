using EvoMute.App;
using EvoMute.Core;
using System.Drawing;
using System.Windows.Forms;
using EvoMute.Infrastructure;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views;

/// <summary>
/// Theme of the tray menu, which comes from Windows Forms and is there long before a window. High Contrast of Windows goes
/// before the chosen theme, as in <see cref="Appearance"/>.
/// </summary>
internal static class TrayAppearance
{
    public static void Apply(AppSettings settings) => System.Windows.Forms.Application.SetColorMode(
        SystemInformation.HighContrast || settings.Theme == AppTheme.System ? SystemColorMode.System
        : settings.Theme == AppTheme.Dark ? SystemColorMode.Dark
        : SystemColorMode.Classic);
}

/// <summary>Draws what <see cref="TrayViewModel"/> says.</summary>
internal sealed class TrayView : IDisposable
{
    private readonly TrayViewModel _model;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu = new();
    private readonly Dictionary<TrayGlyph, Icon> _icons;

    public TrayView(TrayViewModel model)
    {
        _model = model;
        _icons = Enum.GetValues<TrayGlyph>().ToDictionary(g => g, g => TrayIcons.Create(g, SystemInformation.SmallIconSize.Width));
        _menu.Opening += (_, e) =>
        {
            Build();
            e.Cancel = false;
        };
        _tray = new NotifyIcon { ContextMenuStrip = _menu, Visible = true };
        _tray.DoubleClick += (_, _) => model.ShowSettings();
        _tray.BalloonTipClicked += (_, _) => model.NotificationClicked();
        model.Changed += Update;
        model.Notify += Notify;
    }

    /// <summary>Runs the "Exit" entry, so that there is one way out.</summary>
    public void Exit() => _model.BuildMenu()[^1].Run!();

    public void Hide() => _tray.Visible = false;

    public void Dispose()
    {
        _model.Changed -= Update;
        _model.Notify -= Notify;
        _tray.Dispose();
        _menu.Dispose();
        foreach (var icon in _icons.Values)
        {
            icon.Dispose();
        }
    }

    private void Update()
    {
        _tray.Icon = _icons[_model.Glyph];
        _tray.Text = _model.Tooltip;
    }

    private void Notify(string text) => _tray.ShowBalloonTip(
        5000, "EvoMute", text, _model.NotificationIsWarning ? ToolTipIcon.Warning : ToolTipIcon.Info);

    private void Build()
    {
        while (_menu.Items.Count > 0)
        {
            _menu.Items[0].Dispose();
        }

        foreach (var entry in _model.BuildMenu())
        {
            _menu.Items.Add(Item(entry));
        }
    }

    private ToolStripItem Item(MenuEntry entry)
    {
        if (entry.IsSeparator)
        {
            return new ToolStripSeparator();
        }

        // "&" would mark a keyboard shortcut; device names may contain it.
        var item = new ToolStripMenuItem(entry.Text.Replace("&", "&&"), null, (_, _) => entry.Run?.Invoke())
        {
            Checked = entry.Checked,
            Enabled = entry.Enabled,
        };
        if (entry.IsDefault)
        {
            item.Font = new Font(_menu.Font, FontStyle.Bold);
        }

        foreach (var child in entry.Children ?? [])
        {
            item.DropDownItems.Add(Item(child));
        }

        return item;
    }
}

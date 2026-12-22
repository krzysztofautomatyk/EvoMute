using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views;

public partial class ProfilesWindow : FluentWindow
{
    public ProfilesWindow(ProfilesViewModel model)
    {
        SystemThemeWatcher.Watch(this);
        InitializeComponent();
        DataContext = model;
    }
}

using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views;

public partial class ApplicationsWindow : FluentWindow
{
    public ApplicationsWindow(ApplicationsViewModel model)
    {
        SystemThemeWatcher.Watch(this);
        InitializeComponent();
        DataContext = model;
    }
}

using System.Windows;
using System.Windows.Threading;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views.Pages;

public partial class ApplicationsPage : System.Windows.Controls.UserControl
{
    public ApplicationsPage() => InitializeComponent();

    private void OnAddRule(object sender, RoutedEventArgs e)
    {
        if (DataContext is ApplicationsViewModel model)
        {
            model.IsAdding = !model.IsAdding;
        }
    }

    // The box appears because the user wants to type.
    private void OnNewNameShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => NewName.Focus());
        }
    }
}

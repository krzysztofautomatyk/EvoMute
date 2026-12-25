using System.Windows;
using System.Windows.Threading;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views.Pages;

public partial class ApplicationsPage : System.Windows.Controls.UserControl
{
    /// <summary>Below this height the list would be squeezed between the lines above and below; then the whole page scrolls.</summary>
    private const double RoomForList = 660;

    public ApplicationsPage()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Frame.Scrolls = e.NewSize.Height < RoomForList;
    }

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

using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace EvoMute.Desktop.Views.Pages;

public partial class ProfilesPage : System.Windows.Controls.UserControl
{
    public ProfilesPage() => InitializeComponent();

    private void OnProgramsKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is System.Windows.Controls.TextBox box)
        {
            BindingOperations.GetBindingExpression(box, System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
        }
    }
}

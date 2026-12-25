using System.Media;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using EvoMute.App;

namespace EvoMute.Desktop.Views;

public enum DialogKind
{
    Info,
    Error,
    Question,
}

/// <summary>A message or a question in the look of the main window. Without one, Windows shows its own message box.</summary>
public partial class DialogWindow : Window
{
    public DialogWindow(string text, DialogKind kind, string? action = null)
    {
        InitializeComponent();
        var scale = Math.Max(0.5, TextScale.Factor);
        Root.LayoutTransform = new ScaleTransform(scale, scale);
        Width = Math.Min(Width * scale, Math.Max(320, SystemParameters.WorkArea.Width - 32));
        MaxHeight = Math.Min(MaxHeight * scale, Math.Max(240, SystemParameters.WorkArea.Height - 32));
        Message.Text = text;
        Yes.Content = action ?? Strings.Get("Dialog.Ok");
        Yes.IsCancel = kind != DialogKind.Question; // Esc closes a message too
        No.Visibility = kind == DialogKind.Question ? Visibility.Visible : Visibility.Collapsed;
        Mark.Data = (Geometry)FindResource(kind switch
        {
            DialogKind.Error => "Icon.ErrorCircle",
            DialogKind.Question => "Icon.Warning",
            _ => "Icon.Info",
        });
        Mark.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, kind switch
        {
            DialogKind.Error => "Evo.Error",
            DialogKind.Question => "Evo.Warning",
            _ => "Evo.AccentIcon",
        });

        // A screen reader reads the name of a window that opens, so the message is part of it.
        AutomationProperties.SetName(this, "EvoMute: " + text);
        AutomationProperties.SetIsDialog(this, true);
        Loaded += (_, _) =>
        {
            // The answer that changes nothing has the focus when something would be lost.
            (kind == DialogKind.Question ? No : Yes).Focus();
            if (kind != DialogKind.Info)
            {
                SystemSounds.Exclamation.Play();
            }
        };
    }

    public static bool Ask(Window owner, string text, DialogKind kind, string? action = null) =>
        new DialogWindow(text, kind, action) { Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner }.ShowDialog() == true;

    private void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;
}

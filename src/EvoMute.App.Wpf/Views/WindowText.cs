using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace EvoMute.Desktop;

internal static class TypedText
{
    /// <summary>A box writes its value when it loses the focus, which it does not when the window closes.</summary>
    public static void Commit(object? focused) =>
        (focused as System.Windows.Controls.TextBox)?.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
}

/// <summary>Tells screen readers that a live region has a new text.</summary>
public static class Announce
{
    public static readonly DependencyProperty ChangesProperty = DependencyProperty.RegisterAttached(
        "Changes", typeof(bool), typeof(Announce), new PropertyMetadata(false, OnChangesSet));

    public static bool GetChanges(DependencyObject element) => (bool)element.GetValue(ChangesProperty);

    public static void SetChanges(DependencyObject element, bool value) => element.SetValue(ChangesProperty, value);

    private static void OnChangesSet(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBlock text || e.NewValue is not true)
        {
            return;
        }

        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock)).AddValueChanged(text, (_, _) =>
        {
            if (text.Text.Length > 0)
            {
                UIElementAutomationPeer.FromElement(text)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        });
    }
}

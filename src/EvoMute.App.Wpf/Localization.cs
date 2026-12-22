using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Markup;
using EvoMute.App;

namespace EvoMute.Desktop;

/// <summary>Texts for XAML that follow a change of the language while the window is open.</summary>
public sealed class Localizer : INotifyPropertyChanged
{
    public static Localizer Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => Strings.Get(key);

    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));
}

/// <summary><c>{l:Text Devices}</c> shows the text with that key.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TextExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new System.Windows.Data.Binding($"[{key}]") { Source = Localizer.Instance, Mode = BindingMode.OneWay }
            .ProvideValue(serviceProvider);
}

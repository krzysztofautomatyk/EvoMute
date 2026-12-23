using System.Windows.Controls;
using System.Windows.Data;

namespace EvoMute.Desktop.Tests;

public sealed class TypedTextTests
{
    private sealed class Source
    {
        public string Name { get; set; } = "old";
    }

    // Esc closes the window while the focus stays in the box, so the box never loses it.
    [Fact]
    public void What_was_typed_is_saved_when_the_window_closes_around_the_box()
    {
        var source = new Source();
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                var box = new System.Windows.Controls.TextBox();
                box.SetBinding(System.Windows.Controls.TextBox.TextProperty, new System.Windows.Data.Binding(nameof(Source.Name)) { Source = source });
                box.Text = "typed";
                TypedText.Commit(box);
            }
            catch (Exception e)
            {
                failed = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failed);
        Assert.Equal("typed", source.Name);
    }
}

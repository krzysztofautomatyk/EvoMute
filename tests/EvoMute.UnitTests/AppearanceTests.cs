using EvoMute.Core;

namespace EvoMute.UnitTests;

public sealed class AppearanceTests
{
    [Fact]
    public void The_theme_follows_the_system_and_has_no_own_accent_by_default()
    {
        var settings = new AppSettings().Normalize();

        Assert.Equal((AppTheme.System, ""), (settings.Theme, settings.AccentColor));
    }

    [Theory]
    [InlineData("#0a7BFF", "#0A7BFF")]
    [InlineData(" #000000 ", "#000000")]
    [InlineData(" System ", AppSettings.SystemAccent)]
    [InlineData("red", "")]
    [InlineData("#12345", "")]
    [InlineData("#GGGGGG", "")]
    [InlineData(null, "")]
    public void Only_a_colour_in_hex_is_kept(string? written, string kept)
    {
        Assert.Equal(kept, (new AppSettings { AccentColor = written! }).Normalize().AccentColor);
    }

    [Fact]
    public void A_profile_switch_keeps_the_appearance()
    {
        var settings = new AppSettings { Theme = AppTheme.Dark, AccentColor = "#0A7BFF" }.Normalize().SwitchProfile("Work");

        Assert.Equal((AppTheme.Dark, "#0A7BFF"), (settings.Theme, settings.AccentColor));
    }
}

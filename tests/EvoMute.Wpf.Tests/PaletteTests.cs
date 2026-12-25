using System.Windows.Media;
using EvoMute.Desktop.Views;
using Color = System.Windows.Media.Color;

namespace EvoMute.Desktop.Tests;

/// <summary>WCAG 2.2 AA for every pair of colours that the styles put together.</summary>
public sealed class PaletteTests
{
    // Text on what lies behind it.
    private static readonly (string Text, string Back)[] Texts =
    [
        ("Text", "Bg"), ("Text", "Surface"), ("Text", "SurfaceHover"), ("Text", "Hero"), ("Text", "Popup"), ("Text", "SecondaryHover"),
        ("Muted", "Bg"), ("Muted", "Surface"), ("Muted", "SurfaceHover"), ("Muted", "Hero"),
        ("SecondaryText", "Secondary"), ("SecondaryText", "SecondaryHover"),
        ("OnPrimary", "Primary"), ("OnPrimary", "PrimaryHover"),
        ("ActiveText", "Active"), ("AccentIcon", "Bg"), ("AccentIcon", "Surface"),
        ("Green", "Hero"), ("Green", "Surface"), ("Warning", "Surface"), ("Error", "Surface"), ("Error", "Bg"),
    ];

    // Icons, borders of inputs and the knob of a switch.
    private static readonly (string Mark, string Back)[] Marks =
    [
        ("Stroke", "Surface"), ("Stroke", "Bg"), ("KnobOff", "SwitchOff"), ("OnPrimary", "Switch"), ("ActiveIcon", "Active"), ("AccentIcon", "Popup"),
    ];

    public static TheoryData<bool, string?> Looks { get; } = new()
    {
        { true, null }, { false, null }, // violet
        { true, "#0078D4" }, { false, "#0078D4" }, { true, "#107C10" }, { false, "#107C10" },
        { true, "#8764B8" }, { false, "#8764B8" }, { true, "#C94F12" }, { false, "#C94F12" },
        { true, "#FFFF00" }, { false, "#FFFF00" }, { true, "#000000" }, { false, "#FFFFFF" }, // accents of Windows can be anything
        { true, "#767676" }, { false, "#767676" },
    };

    [Theory]
    [MemberData(nameof(Looks))]
    public void Everything_can_be_read(bool dark, string? accent)
    {
        var colors = Palette.Of(dark, accent is null ? null : (Color)System.Windows.Media.ColorConverter.ConvertFromString(accent));

        var weak = Texts.Select(p => (p.Text, p.Back, Least: Palette.TextContrast))
            .Concat(Marks.Select(p => (p.Mark, p.Back, Least: 3.0)))
            .Select(p => (Pair: $"{p.Item1} on {p.Back}", Contrast: Palette.Contrast(colors[p.Item1], colors[p.Back]), p.Least))
            .Where(p => p.Contrast < p.Least)
            .Select(p => $"{p.Pair}: {p.Contrast:0.00}");

        Assert.Empty(weak);
    }

    [Fact]
    public void All_themes_have_the_same_names()
    {
        var names = Palette.Of(true).Keys.Order().ToList();

        Assert.Equal(names, Palette.Of(false).Keys.Order());
        Assert.Equal(names, Palette.HighContrast().Keys.Order());
    }

    // Both were the text colour once: an empty meter looked full.
    [Fact]
    public void A_meter_and_a_selection_can_be_seen_in_every_theme()
    {
        foreach (var colors in new[] { Palette.Of(true), Palette.Of(false), Palette.HighContrast() })
        {
            Assert.True(Palette.Contrast(colors["MeterFill"], colors["MeterTrack"]) >= 3);
            Assert.True(Palette.Contrast(colors["Selected"], colors["Bg"]) >= 3);
        }
    }

    [Fact]
    public void The_views_name_no_colour_of_their_own()
    {
        var views = AccessibilityTests.Files("*.xaml").Where(f => !f.EndsWith("Styles.xaml", StringComparison.Ordinal));

        Assert.DoesNotContain(views, f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), "\"#[0-9A-Fa-f]{6,8}\""));
    }

    [Fact]
    public void Every_colour_the_views_ask_for_exists()
    {
        var names = Palette.Of(true).Keys.Append("CardBorder").ToHashSet();
        var asked = AccessibilityTests.Files("*.xaml")
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"\{DynamicResource Evo\.(\w+)\}").Select(m => m.Groups[1].Value));

        Assert.DoesNotContain(asked, n => !names.Contains(n));
    }
}

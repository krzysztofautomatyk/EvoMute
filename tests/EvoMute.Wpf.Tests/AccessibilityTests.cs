using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Desktop.Tests;

/// <summary>What can be checked without a window. It is not a check of real screen reader use.</summary>
public sealed partial class AccessibilityTests
{
    // Not [CallerFilePath]: builds map source paths, so the folder is searched from where the tests run.
    internal static string Source()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "EvoMute.slnx")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder.FullName, "src");
    }

    internal static IEnumerable<string> Files(string pattern) => Directory
        .EnumerateFiles(Path.Combine(Source(), "EvoMute.App.Wpf"), pattern, SearchOption.AllDirectories)
        .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

    private static Dictionary<string, string> Language(string code) => JsonSerializer.Deserialize<Dictionary<string, string>>(
        File.ReadAllText(Path.Combine(Source(), "EvoMute.Infrastructure", "Languages", code + ".json")))!;

    [Fact]
    public void Every_control_without_a_text_of_its_own_has_an_accessible_name()
    {
        string[] unnamed = ["TextBox", "ComboBox", "Slider", "ProgressBar", "ListBox", "TabControl", "TabItem"];
        var missing = Files("*.xaml").SelectMany(file => XDocument.Load(file).Descendants()
            .Where(e => unnamed.Contains(e.Name.LocalName) && e.Attribute("AutomationProperties.Name") is null
                && e.Parent?.Name.LocalName != "ResourceDictionary")
            .Select(e => $"{Path.GetFileName(file)}: {e.Name.LocalName}"));

        Assert.Empty(missing);
    }

    [Fact]
    public void Every_live_region_is_announced_when_its_text_changes()
    {
        // WPF does not raise the event by itself; LiveSetting alone says nothing.
        var silent = Files("*.xaml").SelectMany(file => XDocument.Load(file).Descendants()
            .Where(e => e.Attribute("AutomationProperties.LiveSetting") is not null
                && !e.Attributes().Any(a => a.Name.LocalName == "Announce.Changes" && a.Value == "True"))
            .Select(e => $"{Path.GetFileName(file)}: {e.Name.LocalName}"));

        Assert.Empty(silent);
    }

    [Fact]
    public void The_side_bar_shows_its_page_to_screen_readers()
    {
        // WPF finds the content of the selected tab for automation by this name only.
        Assert.Contains("x:Name=\"PART_SelectedContentHost\"", File.ReadAllText(Files("Styles.xaml").Single()));
    }

    [Fact]
    public void Every_text_the_windows_ask_for_exists()
    {
        var english = Language("en");
        var missing = Files("*.xaml").Concat(Files("*.cs"))
            .SelectMany(f => Keys().Matches(File.ReadAllText(f)).Select(m => m.Groups["key"].Value))
            .Where(k => !k.EndsWith('.') && !english.ContainsKey(k))
            .Distinct();

        Assert.Empty(missing);
    }

    [Fact]
    public void Both_languages_fill_in_the_same_values()
    {
        var polish = Language("pl");
        var different = Language("en").Where(e => polish.ContainsKey(e.Key)
            && !Placeholders().Matches(e.Value).Select(m => m.Value).Order()
                .SequenceEqual(Placeholders().Matches(polish[e.Key]).Select(m => m.Value).Order()))
            .Select(e => e.Key);

        Assert.Empty(different);
    }

    [Fact]
    public void Rows_tell_a_screen_reader_what_they_are_about()
    {
        using var h = new Harness(new AppSettings { ExcludedApplications = ["obs"] });
        using var applications = h.OpenApplications();
        var row = applications.Rows.Single(r => r.Name == "obs");

        Assert.Equal("obs: While you speak", row.PolicyName);
        Assert.Equal("obs: Remove rule", row.RemoveName);
        using var profiles = new ViewModels.ProfilesViewModel(h.Settings, h.Dialogs);
        Assert.Equal("Default, active, used at start", profiles.Rows[0].ToString());
        Assert.Equal("Gaming", profiles.Rows[1].ToString());
    }

    [GeneratedRegex("""(?:\{l:Text |Strings\.(?:Get|Format)\(")(?<key>[A-Za-z0-9_.]+)""")]
    private static partial Regex Keys();

    [GeneratedRegex(@"\{\d[^}]*\}")]
    private static partial Regex Placeholders();
}

using EvoMute.Core;
using EvoMute.Desktop.ViewModels;
using EvoMute.Desktop.Views;

namespace EvoMute.Desktop.Tests;

/// <summary>Draws the pages. With EVOMUTE_RENDER set to a folder they are also saved there, to look at them.</summary>
public sealed class RenderTests
{
    private static readonly string? Folder = Environment.GetEnvironmentVariable("EVOMUTE_RENDER");

    public static TheoryData<AppTheme, string> Looks { get; } = new()
    {
        { AppTheme.Dark, "pl" }, { AppTheme.Light, "pl" }, { AppTheme.Dark, "en" }, { AppTheme.Light, "en" },
    };

    [Theory]
    [MemberData(nameof(Looks))]
    public void Every_page_and_state_is_drawn(AppTheme theme, string language)
    {
        void Keep(MainWindow window, string name)
        {
            var picture = Ui.Render(window);
            AssertNonBlank(picture, name);
            if (Folder is not null)
            {
                Ui.Save(picture, Path.Combine(Folder, $"{theme}-{language}", name + ".png"));
            }
        }

        using var h = Scenes.Create(theme, language);
        foreach (var state in Scenes.States)
        {
            Scenes.Enter(h, state);
            Ui.Show(h, (window, model) =>
            {
                if (state is "master" or "muted")
                {
                    Scenes.Speak(h, model);
                }

                Keep(window, "state-" + state);
            });
        }

        Scenes.Enter(h, "master");
        Ui.Show(h, (window, model) =>
        {
            foreach (var section in Enum.GetValues<Section>())
            {
                model.Show(section);
                Keep(window, $"{(int)section + 1:00}-{section}");
            }

            model.Show(Section.Automation);
            model.Settings.Trigger = MuteTrigger.HeadsetCallMode;
            Keep(window, "04b-Automation-headset");
            model.Settings.Trigger = MuteTrigger.Speech;
            model.Settings.StartOnboardingCommand.Execute(null);
            for (var step = 1; step <= 4; step++)
            {
                Keep(window, $"onboarding-{step}");
                model.Settings.OnboardingNextCommand.Execute(null);
            }
        });
    }

    /// <summary>A small screen at 200 %, a contrast theme, and an accent of the user with everything opened.</summary>
    [Fact]
    public void Unusual_conditions_are_drawn()
    {
        void Pages(string name, AppSettings look, double width, double height, double scale, bool highContrast)
        {
            using var h = Scenes.Create(look.Theme, "pl", s => s with
            {
                AccentColor = look.AccentColor,
                ShowAdvanced = true,
                MuteMode = MuteMode.AudioDucking,
                MutedVolumePercent = 20,
                Rules = [new() { Application = "chrome", Policy = RulePolicy.Duck }, new() { Application = "ms-teams", Policy = RulePolicy.Exclude }],
            });
            Ui.Show(h, (window, model) =>
            {
                foreach (var section in Enum.GetValues<Section>())
                {
                    model.Show(section);
                    model.Applications.IsSelecting = model.Applications.IsAdding = section == Section.Applications;
                    foreach (var row in model.Applications.Rows)
                    {
                        row.IsExpanded = true;
                    }

                    var picture = Ui.Render(window, scale);
                    AssertNonBlank(picture, $"{name}-{section}");
                    if (Folder is not null)
                    {
                        Ui.Save(picture, Path.Combine(Folder, name, $"{(int)section + 1:00}-{section}.png"));
                    }
                }
            }, width, height, highContrast);
        }

        Pages("small-200", new AppSettings { Theme = AppTheme.Dark }, 940, 510, 2, false);
        Pages("narrow", new AppSettings { Theme = AppTheme.Light }, 640, 700, 1, false);
        Pages("contrast", new AppSettings { Theme = AppTheme.Dark }, 1076, 920, 1, true);
        Pages("orange", new AppSettings { Theme = AppTheme.Dark, AccentColor = "#C94F12" }, 1076, 920, 1, false);
    }

    private static void AssertNonBlank(System.Windows.Media.Imaging.BitmapSource picture, string name)
    {
        Assert.True(picture.PixelWidth > 0 && picture.PixelHeight > 0, $"{name}: empty dimensions");
        var plain = new System.Windows.Media.Imaging.FormatConvertedBitmap(picture, System.Windows.Media.PixelFormats.Bgr32, null, 0);
        var stride = plain.PixelWidth * 4;
        var bytes = new byte[plain.PixelHeight * stride];
        plain.CopyPixels(bytes, stride, 0);
        var firstB = bytes[0];
        var firstG = bytes[1];
        var firstR = bytes[2];
        var varied = false;
        for (var i = 4; i < bytes.Length; i += 64)
        {
            if (bytes[i] != firstB || bytes[i + 1] != firstG || bytes[i + 2] != firstR)
            {
                varied = true;
                break;
            }
        }

        Assert.True(varied, $"{name}: rendered image is solid blank");
    }
}

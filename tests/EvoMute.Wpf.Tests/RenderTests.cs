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
            Assert.True(picture.PixelWidth > 0);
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
}

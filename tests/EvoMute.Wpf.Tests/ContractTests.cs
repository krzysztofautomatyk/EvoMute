using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using EvoMute.Core;
using EvoMute.Desktop.Controls;
using EvoMute.Desktop.ViewModels;
using EvoMute.Desktop.Views;
using EvoMute.Desktop.Views.Pages;

namespace EvoMute.Desktop.Tests;

/// <summary>The real window against VISUAL-CONTRACT.md, MASTER.webp and the pictures approved earlier.</summary>
public sealed class ContractTests
{
    // The border of the picture starts at 13, 10; ours is the edge of the window.
    private const double Left = 13;
    private const double Top = 10;

    [Fact]
    public void The_overview_has_the_measures_of_the_approved_picture()
    {
        using var h = Scenes.Create(AppTheme.Dark, "pl");
        Ui.Show(h, (window, _) =>
        {
            var page = Ui.Find<OverviewPage>(window).Single();
            var cards = Ui.Find<Border>(page).Where(b => b.CornerRadius.TopLeft == 18).Select(b => Ui.Place(b, window)).ToList();
            var entries = Ui.Find<TabItem>(window).Select(t => Ui.Place(t, window)).ToList();
            Rect Button(string name) => Ui.Place((FrameworkElement)page.FindName(name), window);

            void Same(string what, Rect place, double x, double y, double width, double height)
            {
                var expected = new Rect(x - Left, y - Top, width, height);
                Assert.True(
                    Math.Abs(place.X - expected.X) <= 2 && Math.Abs(place.Y - expected.Y) <= 2
                    && Math.Abs(place.Width - expected.Width) <= 2 && Math.Abs(place.Height - expected.Height) <= 2,
                    $"{what}: {place}, expected {expected}");
            }

            Assert.Equal(6, entries.Count);
            for (var i = 0; i < entries.Count; i++)
            {
                Same("entry " + i, entries[i], 31, 130 + (76 * i), 260, 58);
            }

            Same("hero", cards[0], 308, 186, 763, 301);
            Same("microphone", cards[1], 308, 504, 376, 155);
            Same("sound", cards[2], 695, 504, 376, 155);
            Same("mode", cards[3], 308, 675, 763, 118);
            Same("test", Button("ActionButton"), 308, 810, 376, 50);
            Same("pause", Button("PauseButton"), 695, 810, 376, 50);
            var wave = Button("Wave");
            Assert.InRange(wave.X + Left, 323, 327);
            Assert.InRange(wave.Y + Top + (wave.Height / 2), 352, 356);
        });
    }

    // The theme manager of WPF-UI replaced the background of open windows with a colour of its own.
    [Fact]
    public void A_change_of_the_theme_keeps_the_background_of_the_palette()
    {
        using var h = Scenes.Create(AppTheme.Dark, "en");
        Ui.Show(h, (window, _) =>
        {
            foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
            {
                Appearance.Apply(new AppSettings { Theme = theme }, false, true, Ui.SystemAccent);
                Ui.Settle();
                Assert.Same(window.FindResource("Evo.Bg"), window.Background);
            }
        });
    }

    [Fact]
    public void Nothing_measured_means_no_picture_of_a_signal()
    {
        using var h = Scenes.Create(AppTheme.Dark, "en", s => s with { Trigger = MuteTrigger.HeadsetCallMode });
        h.Controller.Report(s => s with { State = EvoMuteState.Standby, Level = 0.5f });
        Ui.Show(h, (window, model) =>
        {
            var wave = Ui.Find<Waveform>(window).Single();
            for (var i = 0; i < 5; i++)
            {
                model.Overview.Refresh();
                Ui.Settle();
            }

            Assert.False(wave.IsLive);
            Assert.All(wave.Levels, level => Assert.Equal(0, level));

            model.Settings.Trigger = MuteTrigger.Speech;
            h.Controller.Report(s => s with { State = EvoMuteState.Listening });
            model.Overview.Refresh();
            Ui.Settle();
            Assert.True(wave.IsLive);
            Assert.Contains(wave.Levels, level => level > 0);
        });
    }

    /// <summary>
    /// 1920 x 1080 at 200 % leaves 960 x 520 units, at 150 % 1280 x 690. Nothing may be wider than the window, whatever is
    /// below the edge must be reachable by scrolling, and the picture must be drawn at the scale.
    /// </summary>
    [Theory]
    [InlineData(1.0, 1076, 920)]
    [InlineData(1.25, 1076, 824)]
    [InlineData(1.5, 1076, 680)]
    [InlineData(2.0, 940, 510)]
    [InlineData(2.0, 640, 420)]
    public void Every_page_fits_at_every_scale(double scale, double width, double height)
    {
        foreach (var language in new[] { "pl", "en" })
        {
            using var h = Scenes.Create(AppTheme.Dark, language, s => s with { ShowAdvanced = true });
            Ui.Show(h, (window, model) =>
            {
                foreach (var section in Enum.GetValues<Section>())
                {
                    model.Show(section);
                    Ui.Settle();
                    Assert.Equal(width < 900, model.IsCompact);
                    var frame = Ui.Find<PageFrame>(window).Single(f => f.IsVisible);
                    var bounds = Ui.Place(frame, window);
                    foreach (var control in Ui.Find<System.Windows.Controls.Control>(frame).Where(c => c.IsVisible && c.Focusable && c.IsEnabled))
                    {
                        var place = Ui.Place(control, window);
                        Assert.True(place.Right <= bounds.Right + 1 && place.Left >= bounds.Left - 9,
                            $"{section} {language}: {control} at {place} leaves {bounds}");
                    }

                    var last = Ui.Place(Ui.Find<TabItem>(window).Last(), window);
                    Assert.True(last.Bottom <= height, $"Settings is out of sight at {last}");
                    var picture = Ui.Render(window, scale);
                    Assert.Equal((int)Math.Round(width * scale), picture.PixelWidth);
                }
            }, width, height);
        }
    }

    [Theory]
    [InlineData("pl")]
    [InlineData("en")]
    public void No_label_of_the_side_bar_or_a_button_is_cut(string language)
    {
        using var h = Scenes.Create(AppTheme.Dark, language);
        Ui.Show(h, (window, model) =>
        {
            foreach (var section in Enum.GetValues<Section>())
            {
                model.Show(section);
                Ui.Settle();
                foreach (var text in Ui.Find<TextBlock>(window).Where(t => t.IsVisible && t.TextWrapping == TextWrapping.NoWrap && t.Text.Length > 0))
                {
                    var free = new TextBlock
                    {
                        Text = text.Text,
                        FontFamily = text.FontFamily,
                        FontSize = text.FontSize,
                        FontWeight = text.FontWeight,
                        UseLayoutRounding = true,
                    };
                    free.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                    Assert.True(free.DesiredSize.Width <= text.ActualWidth + 1.5, $"{section} {language}: \"{text.Text}\" is cut");
                }
            }
        });
    }

    [Fact]
    public void Screen_readers_find_a_name_for_everything_that_takes_the_focus()
    {
        using var h = Scenes.Create(AppTheme.Dark, "en", s => s with
        {
            ShowAdvanced = true,
            Rules = [new() { Application = "chrome", Policy = RulePolicy.Duck }],
        });
        Ui.Show(h, (window, model) =>
        {
            void Check(string where)
            {
                Ui.Settle();
                foreach (var control in Ui.Find<System.Windows.Controls.Control>(window).Where(c => c.IsVisible && c.Focusable && c.IsTabStop))
                {
                    var name = UIElementAutomationPeer.CreatePeerForElement(control)?.GetName();
                    Assert.True(!string.IsNullOrWhiteSpace(name) && !name.Contains("EvoMute.Desktop", StringComparison.Ordinal),
                        $"{where}: {control.GetType().Name} has the name \"{name}\"");
                }
            }

            foreach (var section in Enum.GetValues<Section>())
            {
                model.Show(section);
                foreach (var row in Ui.Find<Expander>(window))
                {
                    row.IsExpanded = true;
                }

                model.Applications.IsSelecting = model.Applications.IsAdding = section == Section.Applications;
                foreach (var row in model.Applications.Rows)
                {
                    row.IsExpanded = true;
                }

                Check(section.ToString());
            }

            model.Settings.StartOnboardingCommand.Execute(null);
            for (var step = 1; step <= 4; step++)
            {
                Check("step " + step);
                model.Settings.OnboardingNextCommand.Execute(null);
            }
        });
    }

    [Fact]
    public void The_picture_of_the_level_is_a_value_for_screen_readers()
    {
        using var h = Scenes.Create(AppTheme.Dark, "en");
        h.Controller.Report(s => s with { Level = 1 });
        Ui.Show(h, (window, _) =>
        {
            var peer = UIElementAutomationPeer.CreatePeerForElement(Ui.Find<Waveform>(window).Single());

            Assert.Equal(("Microphone level", AutomationControlType.ProgressBar), (peer.GetName(), peer.GetAutomationControlType()));
            Assert.Equal(100, ((System.Windows.Automation.Provider.IRangeValueProvider)peer.GetPattern(PatternInterface.RangeValue)).Value);
        });
    }

    [Fact]
    public void A_contrast_theme_uses_only_its_own_colours()
    {
        using var h = Scenes.Create(AppTheme.Dark, "en", s => s with { AccentColor = "#C94F12" });
        Ui.Show(h, (window, model) =>
        {
            var allowed = Palette.HighContrast().Values.ToHashSet();
            Assert.Equal(Palette.HighContrast()["Bg"], ((System.Windows.Media.SolidColorBrush)window.Background).Color);
            foreach (var section in Enum.GetValues<Section>())
            {
                model.Show(section);
                Ui.Settle();
                foreach (var text in Ui.Find<TextBlock>(window).Where(t => t.IsVisible && t.Text.Any(c => c is > ' ' and < '\uE000')))
                {
                    var colour = ((System.Windows.Media.SolidColorBrush)text.Foreground).Color;
                    Assert.True(allowed.Contains(colour), $"{section}: \"{text.Text}\" is {colour}");
                }
            }
        }, highContrast: true);
    }

    [Fact]
    public void The_focus_follows_into_a_page_of_settings_and_back()
    {
        using var h = Scenes.Create(AppTheme.Dark, "en");
        Ui.Show(h, (window, model) =>
        {
            string Focused() => System.Windows.Automation.AutomationProperties.GetAutomationId(
                (DependencyObject)System.Windows.Input.FocusManager.GetFocusedElement(window));

            model.Show(Section.Settings);
            Ui.Settle();
            model.OpenCommand.Execute(Section.Updates);
            Ui.Settle();
            Assert.Equal("Back", Focused());
            model.BackCommand.Execute(null);
            Ui.Settle();
            Assert.Equal("Page.Updates", Focused());
        });
    }

    [Fact]
    public void Without_animations_the_level_stands_still_in_the_middle()
    {
        using var h = Scenes.Create(AppTheme.Dark, "en");
        h.Controller.Report(s => s with { Level = 0.03f }); // about half of the scale
        Ui.Show(h, (window, model) =>
        {
            Waveform.Moves = () => false;
            try
            {
                model.Overview.Refresh();
                Ui.Settle();
                var first = Ui.Find<Waveform>(window).Single().Levels.ToList();
                model.Overview.Refresh();
                Ui.Settle();

                Assert.Equal(first, Ui.Find<Waveform>(window).Single().Levels);
                Assert.Equal((0, 0.5, 0), (first[0], first[Waveform.Bars / 2], first[^1]));
            }
            finally
            {
                Waveform.Moves = () => true;
            }
        });
    }

    [Fact]
    public void Esc_ends_the_recording_of_a_shortcut_and_changes_nothing()
    {
        using var h = Scenes.Create(AppTheme.Dark, "en");
        Ui.Show(h, (window, model) =>
        {
            model.Show(Section.Shortcuts);
            Ui.Settle();
            var box = Ui.Find<System.Windows.Controls.TextBox>(window).First(b => b.IsVisible && b.Tag is ShortcutAction.Toggle);
            var row = (ShortcutRow)box.DataContext;
            bool Press(System.Windows.Input.Key key)
            {
                var e = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, key)
                {
                    RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent,
                };
                box.RaiseEvent(e);
                return e.Handled;
            }

            row.Recording = true;
            Assert.True(Press(System.Windows.Input.Key.Escape)); // the window stays open
            Assert.False(row.Recording);
            Press(System.Windows.Input.Key.Back);
            Assert.Equal("Ctrl+Alt+M", row.Keys);

            Press(System.Windows.Input.Key.Enter);
            Assert.True(row.Recording);
            Press(System.Windows.Input.Key.Back);
            Assert.Equal("", row.Keys);
        });
    }

    [Fact]
    public void Dialogs_put_the_focus_on_the_answer_that_changes_nothing()
    {
        Ui.Run(() =>
        {
            EvoMute.App.Strings.Use("en");
            Localizer.Instance.Refresh();
            var dialog = new DialogWindow("Delete?", DialogKind.Question, "Delete") { Left = -20000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false };
            dialog.Show();
            Ui.Settle();
            Assert.True(((System.Windows.Controls.Button)dialog.FindName("No")).IsFocused);
            Assert.Equal("Delete", ((System.Windows.Controls.Button)dialog.FindName("Yes")).Content);
            Assert.True(Ui.Render(dialog).PixelWidth > 0);
            dialog.Close();
        });
    }

    /// <summary>
    /// Compares with the pictures in Baselines. After a wanted change run the tests with EVOMUTE_ACCEPT=1, look at the new
    /// pictures and commit them. Glyphs differ between versions of Windows, so other computers skip this.
    /// </summary>
    [Theory]
    [InlineData(AppTheme.Dark)]
    [InlineData(AppTheme.Light)]
    public void The_pages_look_as_approved(AppTheme theme)
    {
        Assert.SkipUnless(
            System.Windows.Media.Fonts.SystemFontFamilies.Any(f => f.Source.StartsWith("Segoe UI Variable", StringComparison.Ordinal)),
            "The font of Windows 11 is not installed");
        var accept = Environment.GetEnvironmentVariable("EVOMUTE_ACCEPT") == "1";
        var folder = Path.Combine(AccessibilityTests.Source(), "..", "tests", "EvoMute.Wpf.Tests", "Baselines");
        var different = new List<string>();

        void Compare(MainWindow window, string name)
        {
            var file = Path.Combine(folder, $"{theme}-{name}.png");
            var picture = Ui.Render(window);
            if (accept)
            {
                Ui.Save(picture, file);
                return;
            }

            var share = Difference(picture, file);
            if (share > 0.0004)
            {
                Ui.Save(picture, Path.Combine(AppContext.BaseDirectory, "different", $"{theme}-{name}.png"));
                different.Add($"{name}: {share:P2}");
            }
        }

        using var h = Scenes.Create(theme, "pl");
        foreach (var state in Scenes.States)
        {
            Scenes.Enter(h, state);
            Ui.Show(h, (window, model) =>
            {
                if (state is "master" or "muted")
                {
                    Scenes.Speak(h, model);
                }

                Compare(window, "state-" + state);
            });
        }

        Scenes.Enter(h, "master");
        Ui.Show(h, (window, model) =>
        {
            foreach (var section in Enum.GetValues<Section>().Where(s => s is not (Section.Overview or Section.About)))
            {
                model.Show(section);
                Compare(window, section.ToString());
            }
        });

        Assert.Empty(different);
    }

    /// <summary>The share of pixels that differ visibly.</summary>
    private static double Difference(BitmapSource picture, string file)
    {
        if (!File.Exists(file))
        {
            return 1;
        }

        var approved = BitmapFrame.Create(new Uri(Path.GetFullPath(file)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        if (approved.PixelWidth != picture.PixelWidth || approved.PixelHeight != picture.PixelHeight)
        {
            return 1;
        }

        static byte[] Bytes(BitmapSource source)
        {
            var plain = new FormatConvertedBitmap(source, System.Windows.Media.PixelFormats.Bgr32, null, 0);
            var bytes = new byte[plain.PixelWidth * plain.PixelHeight * 4];
            plain.CopyPixels(bytes, plain.PixelWidth * 4, 0);
            return bytes;
        }

        var (a, b) = (Bytes(approved), Bytes(picture));
        var count = 0;
        for (var i = 0; i < a.Length; i += 4)
        {
            if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 48)
            {
                count++;
            }
        }

        return count / (a.Length / 4.0);
    }
}

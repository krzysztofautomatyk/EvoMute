using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.Core;

namespace EvoMute.UnitTests;

/// <summary>Application rules applied to sessions.</summary>
public sealed class RuleVolumeTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("evomute").FullName;
    private readonly FakeOutputs _outputs = new();
    private readonly FakeEndpoint _headphones;
    private readonly FakeSession _game;
    private readonly FakeSession _music;
    private readonly FakeSession _browser;
    private readonly VolumeController _controller;

    public RuleVolumeTests()
    {
        _headphones = _outputs.Add("headphones", 0.56f);
        _game = _headphones.AddSession("game");
        _music = _headphones.AddSession("Spotify");
        _browser = _headphones.AddSession("chrome");
        _browser.Volume = 0.8f;
        _controller = Create();
    }

    private string JournalPath => Path.Combine(_directory, "recovery.json");

    public void Dispose() => Directory.Delete(_directory, true);

    private VolumeController Create() => new(
        _outputs, new RecoveryJournal(JournalPath, NullLogger<RecoveryJournal>.Instance), NullLogger<VolumeController>.Instance);

    private static ApplicationRule Rule(string name, RulePolicy policy, int percent = 20) =>
        new() { Application = name, Policy = policy, VolumePercent = percent };

    private static MuteOptions Options(params ApplicationRule[] rules) =>
        new(AppSettings.DefaultDevice, MuteMode.CompleteSilence, 0, rules);

    private static MuteOptions DuckBrowser { get; } = Options(Rule("game", RulePolicy.Exclude), Rule("chrome", RulePolicy.Duck, 30));

    [Fact]
    public void An_excluded_game_keeps_its_audio_while_the_rest_is_muted()
    {
        _controller.Mute(Options(Rule("game", RulePolicy.Exclude)));

        Assert.False(_headphones.Muted);
        Assert.Equal((false, 1f), (_game.Muted, _game.Volume));
        Assert.True(_music.Muted);
        Assert.True(_browser.Muted);

        _controller.RestoreNow();
        Assert.False(_music.Muted);
        Assert.False(_browser.Muted);
        Assert.Equal(0.8f, _browser.Volume);
    }

    [Theory]
    [InlineData(RulePolicy.Duck, 30, 0.3f)]
    [InlineData(RulePolicy.Custom, 50, 0.4f)]
    public void A_lowered_session_gets_its_own_volume_back(RulePolicy policy, int percent, float lowered)
    {
        _controller.Mute(Options(Rule("chrome", policy, percent)));

        Assert.Equal(lowered, _browser.Volume, 0.001f);
        Assert.False(_browser.Muted);
        Assert.True(_music.Muted);

        _controller.RestoreNow();
        Assert.Equal(0.8f, _browser.Volume);
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void A_new_session_that_inherited_the_lowered_level_is_restored_before_it_was_looked_at()
    {
        _controller.Mute(DuckBrowser);
        var second = _headphones.AddSession("chrome");
        second.Volume = _browser.Volume;

        _controller.RestoreNow();

        Assert.Equal(0.8f, second.Volume, 0.001f);
        _controller.Mute(DuckBrowser);
        _controller.RestoreNow();
        Assert.Equal(0.8f, second.Volume, 0.001f);
    }

    [Fact]
    public void A_new_session_that_inherited_the_mute_is_unmuted_before_it_was_looked_at()
    {
        _controller.Mute(Options(Rule("game", RulePolicy.Exclude)));
        var second = _headphones.AddSession("Spotify");
        second.Muted = true;

        _controller.RestoreNow();

        Assert.False(second.Muted);
    }

    [Fact]
    public void A_sibling_session_the_user_muted_stays_muted()
    {
        var second = _headphones.AddSession("Spotify");
        second.Muted = true;
        _controller.Mute(Options(Rule("game", RulePolicy.Exclude)));

        _controller.RestoreNow();

        Assert.True(second.Muted);
        Assert.False(_music.Muted);
    }

    [Fact]
    public void A_retry_does_not_overwrite_a_level_the_user_chose_in_the_meantime()
    {
        _browser.BeforeVolume = () => throw new COMException();
        _controller.Mute(DuckBrowser);
        _browser.BeforeVolume = null;
        _browser.Volume = 0.5f;

        _controller.Refresh();
        Assert.Equal(0.5f, _browser.Volume);

        _controller.RestoreNow();
        Assert.Equal(0.5f, _browser.Volume);
    }

    [Fact]
    public void A_refused_lowering_is_tried_again()
    {
        _browser.BeforeVolume = () => throw new COMException();
        _controller.Mute(DuckBrowser);
        _browser.BeforeVolume = null;

        _controller.Refresh();

        Assert.Equal(0.3f, _browser.Volume, 0.001f);
    }

    [Fact]
    public void A_session_that_could_not_be_read_is_handled_later_and_does_not_hold_back_the_others()
    {
        _music.BeforeRead = () => throw new COMException();
        _controller.Mute(Options(Rule("game", RulePolicy.Exclude)));
        _music.BeforeRead = null;
        Assert.True(_browser.Muted);

        _controller.Refresh();

        Assert.True(_music.Muted);
        _controller.RestoreNow();
        Assert.False(_music.Muted);
    }

    [Fact]
    public void A_late_read_back_is_not_taken_for_the_users_change()
    {
        _browser.DelayVolume = true;
        _controller.Mute(DuckBrowser);
        _browser.Arrive();

        _controller.Refresh();
        _controller.RestoreNow();

        Assert.Equal(0.8f, _browser.Volume, 0.001f);
    }

    [Fact]
    public void The_global_lowering_applies_per_session_next_to_an_exclusion()
    {
        _controller.Mute(Options(Rule("game", RulePolicy.Exclude)) with { Mode = MuteMode.AudioDucking, DuckPercent = 25 });

        Assert.Equal((1f, 0.25f, 0.25f, 0.56f), (_game.Volume, _music.Volume, _browser.Volume, _headphones.Volume));
    }

    [Fact]
    public void Rules_that_the_output_mute_satisfies_keep_using_it()
    {
        _controller.Mute(Options(Rule("chrome", RulePolicy.Mute), Rule("other", RulePolicy.Suspend)));

        Assert.True(_headphones.Muted);
        Assert.False(_browser.Muted);
    }

    [Fact]
    public void The_journal_is_written_before_a_session_volume_changes()
    {
        var existed = false;
        _browser.BeforeVolume = () => existed = File.Exists(JournalPath);
        _controller.Mute(DuckBrowser);
        Assert.True(existed);
    }

    [Fact]
    public void No_session_is_lowered_when_the_journal_cannot_be_written()
    {
        Directory.CreateDirectory(JournalPath);
        Assert.ThrowsAny<Exception>(() => _controller.Mute(DuckBrowser));
        Assert.Equal(0.8f, _browser.Volume);
        Assert.False(_music.Muted);
        Assert.False(_controller.HasPending);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_volume_the_user_sets_while_speaking_stays(bool noticedWhileSpeaking)
    {
        _controller.Mute(DuckBrowser);
        _browser.Volume = 0.6f;
        if (noticedWhileSpeaking)
        {
            _controller.Refresh();
            _controller.Refresh();
        }

        _controller.RestoreNow();

        Assert.Equal(0.6f, _browser.Volume);
    }

    [Fact]
    public void A_session_the_user_muted_is_not_touched()
    {
        _browser.Muted = true;
        _controller.Mute(DuckBrowser);
        Assert.Equal(0.8f, _browser.Volume);
        _controller.RestoreNow();
        Assert.True(_browser.Muted);
    }

    [Fact]
    public void A_mute_set_while_lowered_stays_and_the_volume_returns()
    {
        _controller.Mute(DuckBrowser);
        _browser.Muted = true;
        _controller.RestoreNow();
        Assert.Equal((true, 0.8f), (_browser.Muted, _browser.Volume));
    }

    [Fact]
    public void A_session_that_is_already_quieter_is_left_alone()
    {
        _browser.Volume = 0.1f;
        _controller.Mute(DuckBrowser);
        Assert.Equal(0.1f, _browser.Volume);
    }

    [Fact]
    public void A_restarted_process_recovers_the_volume()
    {
        _controller.Mute(DuckBrowser);

        Create().Recover();

        Assert.Equal(0.8f, _browser.Volume);
        Assert.False(_music.Muted);
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void A_refused_change_is_tried_again()
    {
        var refusals = 1;
        _browser.BeforeVolume = () =>
        {
            if (refusals-- > 0)
            {
                throw new COMException("busy");
            }
        };
        _controller.Mute(DuckBrowser);
        Assert.Equal(0.8f, _browser.Volume);

        _controller.Refresh();

        Assert.Equal(0.3f, _browser.Volume, 0.001f);
        _controller.RestoreNow();
        Assert.Equal(0.8f, _browser.Volume);
    }

    [Fact]
    public void An_application_restarted_while_speaking_gets_its_original_volume_back()
    {
        _controller.Mute(DuckBrowser);
        _headphones.Sessions.Remove(_browser);
        var restarted = _headphones.AddSession("chrome");
        restarted.Volume = 0.3f; // Windows remembers the level per application

        _controller.Refresh();
        _controller.RestoreNow();

        Assert.Equal(0.8f, restarted.Volume);
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void An_application_closed_while_lowered_is_restored_when_it_returns()
    {
        _controller.Mute(DuckBrowser);
        _headphones.Sessions.Remove(_browser);
        _controller.RestoreNow();
        Assert.True(File.Exists(JournalPath));

        var returned = _headphones.AddSession("chrome");
        returned.Volume = 0.3f;
        _controller.RestoreNow();

        Assert.Equal(0.8f, returned.Volume);
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void Speech_again_before_a_return_keeps_the_original_volume()
    {
        _controller.Mute(DuckBrowser);
        _headphones.Sessions.Remove(_browser);
        _controller.RestoreNow();
        var returned = _headphones.AddSession("chrome");
        returned.Volume = 0.3f;

        _controller.Mute(DuckBrowser);
        _controller.RestoreNow();

        Assert.Equal(0.8f, returned.Volume);
    }
}

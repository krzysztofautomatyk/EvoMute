using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.Core;
using EvoMute.Desktop.ViewModels;
using EvoMute.Updates;

namespace EvoMute.Desktop.Tests;

public sealed class UpdatesViewModelTests : IDisposable
{
    private readonly Harness _h = new();
    private readonly Backend _backend = new();
    private readonly Host _host = new();

    public void Dispose() => _h.Dispose();

    private UpdateCoordinator Coordinator() => new(
        _backend,
        _host,
        new UpdateStore(Path.Combine(_h.Folder, "update.json"), NullLogger.Instance),
        () => new(_h.Settings.Current.UpdateMode, _h.Settings.Current.UpdateChannel),
        NullLogger.Instance);

    private UpdatesViewModel Open(UpdateCoordinator updates) => new(updates, _h.Settings, _h.Dialogs, new ImmediateUi());

    [Fact]
    public async Task A_found_version_is_shown_downloaded_and_installed()
    {
        using var model = Open(Coordinator());
        Assert.Equal(("2.0.0", false, false), (model.Installed, model.CanDownload, model.HasUpdate));

        await model.CheckCommand.ExecuteAsync(null);
        Assert.Equal(("Version 2.1.0 is available.", "2.1.0", "what is new", true, false),
            (model.StatusText, model.Available, model.Notes, model.CanDownload, model.CanInstall));
        Assert.Equal("2 MB", model.SizeText);

        await model.DownloadCommand.ExecuteAsync(null);
        Assert.True(model.CanInstall);
        await model.InstallCommand.ExecuteAsync(null);
        Assert.True(_host.Exited);
    }

    [Fact]
    public async Task Postponing_and_skipping_hide_the_reminder()
    {
        using var model = Open(Coordinator());
        await model.CheckCommand.ExecuteAsync(null);
        Assert.True(model.HasUpdate);

        model.RemindLaterCommand.Execute(null);
        Assert.False(model.HasUpdate);
        Assert.True(model.CanDownload);

        model.SkipCommand.Execute(null);
        Assert.False(model.HasUpdate);
    }

    [Fact]
    public async Task Choosing_beta_looks_again_and_disabling_stops_looking()
    {
        using var model = Open(Coordinator());

        model.Channel = UpdateChannel.Beta;
        Assert.Equal(UpdateChannel.Beta, _h.Settings.Current.UpdateChannel);
        Assert.Equal(UpdateChannel.Beta, _backend.Asked);

        model.Mode = UpdateMode.Disabled;
        Assert.False(model.CanCheck);
        Assert.Equal("Updates are turned off.", model.StatusText);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Going_back_is_asked_about_first()
    {
        _backend.Previous = SemVersion.Parse("1.9.0");
        using var model = Open(Coordinator());
        Assert.True(model.CanRollBack);

        _h.Dialogs.Answer = false;
        await model.RollBackCommand.ExecuteAsync(null);
        Assert.False(_host.Exited);

        _h.Dialogs.Answer = true;
        await model.RollBackCommand.ExecuteAsync(null);
        Assert.True(_host.Exited);
    }

    [Fact]
    public async Task A_copy_that_cannot_update_says_why_when_asked()
    {
        _backend.IsSupported = false;
        using var model = Open(Coordinator());
        Assert.Equal("This copy cannot update itself.", model.StatusText);

        Assert.True(model.CanCheck);
        await model.CheckCommand.ExecuteAsync(null);

        var shown = Assert.Single(_h.Dialogs.Shown);
        Assert.StartsWith("info:This copy cannot update itself.", shown);
        Assert.Contains("2.0.0", shown);
    }

    [Theory]
    [InlineData("2.1.0", "info:Version 2.1.0 is available. You have 2.0.0. Press \"Download\".")]
    [InlineData("2.0.0", "info:You have the newest version, 2.0.0.")]
    [InlineData(null, "error:No connection to the update server.")]
    public async Task Every_check_by_hand_ends_with_a_message(string? offered, string message)
    {
        _backend.Offered = offered;
        using var model = Open(Coordinator());

        await model.CheckCommand.ExecuteAsync(null);

        Assert.Equal(message, Assert.Single(_h.Dialogs.Shown));
    }

    internal sealed class Backend : IUpdateBackend
    {
        public bool IsSupported { get; set; } = true;
        public SemVersion CurrentVersion => SemVersion.Parse("2.0.0");
        public SemVersion? Previous { get; set; }
        public SemVersion? PreviousVersion => Previous;
        public UpdateChannel Asked { get; private set; }
        public string? Offered { get; set; } = "2.1.0";

        public Task<UpdateRelease?> CheckAsync(UpdateChannel channel, CancellationToken cancel)
        {
            Asked = channel;
            return Offered is { } version
                ? Task.FromResult<UpdateRelease?>(new(SemVersion.Parse(version), 2 * 1024 * 1024, "what is new"))
                : throw new UpdateException(UpdateError.Offline);
        }

        public Task DownloadAsync(UpdateRelease release, Action<int> progress, CancellationToken cancel) => Task.CompletedTask;

        public Task VerifyAsync(UpdateRelease release, CancellationToken cancel) => Task.CompletedTask;

        public void KeepCurrentForRollback()
        {
        }

        public void ApplyAfterExit(UpdateRelease release)
        {
        }

        public void RollBackAfterExit()
        {
        }
    }

    internal sealed class Host : IUpdateHost
    {
        public bool Exited { get; private set; }
        public bool IsIdle => true;

        public Task<bool> PrepareAsync() => Task.FromResult(true);

        public void Cancel()
        {
        }

        public void Exit() => Exited = true;
    }
}

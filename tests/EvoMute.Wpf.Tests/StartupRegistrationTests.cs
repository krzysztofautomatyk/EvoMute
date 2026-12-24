using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using EvoMute.App;
using EvoMute.Core;
using EvoMute.Infrastructure;

namespace EvoMute.Desktop.Tests;

public sealed class StartupRegistrationTests : IDisposable
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>A forgotten test copy would otherwise run next to the real program after every sign-in.</summary>
    [Fact]
    public void A_test_copy_never_starts_with_Windows()
    {
        Assert.NotEqual("EvoMute", AppPaths.InstanceName); // TestData sets it; the real entry must stay out of this
        var startup = new StartupManager(NullLogger<StartupManager>.Instance);
        startup.Apply(enabled: true); // left behind by an older version
        Assert.NotNull(Entry());

        new StartupRegistration(startup).Apply(enabled: true);

        Assert.Null(Entry());
    }

    public void Dispose() => new StartupManager(NullLogger<StartupManager>.Instance).Apply(enabled: false);

    private static object? Entry()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(AppPaths.InstanceName);
    }
}

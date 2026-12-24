using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.Core;

namespace EvoMute.UnitTests;

public sealed class LegacyMigrationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("evomute-migration").FullName;

    private string Old => Path.Combine(_root, "VoiceMute");

    private string New => Path.Combine(_root, "EvoMute");

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void Settings_headsets_languages_and_the_journal_are_taken_over()
    {
        Write(Old, "settings.json", "{}");
        Write(Old, "headsets.txt", "headset");
        Write(Old, Path.Combine("languages", "de.json"), "{}");
        Write(Old, "recovery.json", "journal");

        Assert.True(Migrate());

        Assert.Equal("{}", Read(New, "settings.json"));
        Assert.Equal("headset", Read(New, "headsets.txt"));
        Assert.Equal("{}", Read(New, Path.Combine("languages", "de.json")));
        Assert.Equal("journal", Read(New, "recovery.json"));
        Assert.True(File.Exists(Path.Combine(Old, "settings.json")));
        Assert.False(File.Exists(Path.Combine(Old, "recovery.json"))); // one program undoes a change, not two
    }

    [Fact]
    public void It_happens_once()
    {
        Write(Old, "recovery.json", "journal");
        Assert.True(Migrate());
        File.Delete(Path.Combine(New, "recovery.json"));
        Write(Old, "recovery.json", "newer");

        Assert.False(Migrate());
        Assert.False(File.Exists(Path.Combine(New, "recovery.json")));
    }

    [Fact]
    public void Existing_settings_are_not_replaced()
    {
        Write(Old, "settings.json", "old");
        Write(New, "settings.json", "new");

        Assert.False(Migrate());
        Assert.Equal("new", Read(New, "settings.json"));
    }

    [Fact]
    public void A_failed_copy_is_tried_again()
    {
        Write(Old, "settings.json", "{}");
        using (File.Open(Path.Combine(Old, "settings.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(Migrate());
        }

        Assert.True(Migrate());
    }

    [Fact]
    public void A_failed_takeover_stays_pending_until_it_succeeds()
    {
        Write(Old, "settings.json", "{}");
        Assert.True(Pending());
        using (File.Open(Path.Combine(Old, "settings.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(Migrate());
        }

        Assert.True(Pending()); // settings written now would end the attempts
        Assert.True(Migrate());
        Assert.False(Pending());
    }

    [Fact]
    public void Nothing_is_pending_without_an_earlier_installation_or_beside_own_settings()
    {
        Assert.False(Pending());
        Assert.False(LegacyMigration.IsPending(null, New)); // a test copy

        Write(Old, "settings.json", "old");
        Write(New, "settings.json", "new");
        Assert.False(Pending());
    }

    [Fact]
    public void Nothing_happens_without_an_earlier_installation()
    {
        Assert.False(Migrate());
        Assert.False(Directory.Exists(New));
    }

    private bool Pending() => LegacyMigration.IsPending(Old, New);

    private bool Migrate() => LegacyMigration.Run(Old, New, NullLogger.Instance);

    private static void Write(string directory, string name, string text)
    {
        var path = Path.Combine(directory, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string Read(string directory, string name) => File.ReadAllText(Path.Combine(directory, name));
}

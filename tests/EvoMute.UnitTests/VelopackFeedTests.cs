using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using EvoMute.Core;
using EvoMute.Updates;
using EvoMute.Updates.VelopackAdapter;
using Velopack.Locators;

namespace EvoMute.UnitTests;

/// <summary>The adapter with the real Velopack library and a feed in a folder; nothing is installed.</summary>
public sealed class VelopackFeedTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("evomute-feed-").FullName;
    private readonly string _channel = VelopackBackend.ChannelName(RuntimeInformation.ProcessArchitecture, UpdateChannel.Stable);

    public void Dispose() => Directory.Delete(_root, true);

    private string Feed => Path.Combine(_root, "feed");

    private string Packages => Directory.CreateDirectory(Path.Combine(_root, "packages")).FullName;

    private VelopackBackend Create(string publicKey = "") => new(
        new UpdateLocations("", Feed, publicKey),
        Path.Combine(_root, "rollback"),
        new TestVelopackLocator("EvoMuteTest", "2.0.0", Packages));

    private string Publish(string version, string id = "EvoMuteTest", string? channel = null, ECDsa? signer = null, string? notes = null)
    {
        Directory.CreateDirectory(Feed);
        var name = $"{id}-{version}-full.nupkg";
        var path = Path.Combine(Feed, name);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(zip.CreateEntry("content.txt").Open());
            writer.Write("content of " + version);
            writer.Dispose();
            using var manifest = new StreamWriter(zip.CreateEntry(id + ".nuspec").Open());
            manifest.Write($"<package><metadata><id>{id}</id><version>{version}</version></metadata></package>");
        }

        var bytes = File.ReadAllBytes(path);
        if (signer is not null)
        {
            notes = ReleaseSignature.Sign(signer, notes, ReleaseSignature.Message(
                id, version, Convert.ToHexString(SHA256.HashData(bytes)), bytes.LongLength, channel ?? _channel));
        }

        File.WriteAllText(Path.Combine(Feed, $"releases.{channel ?? _channel}.json"), JsonSerializer.Serialize(new
        {
            Assets = new[]
            {
                new
                {
                    PackageId = id, Version = version, Type = "Full", FileName = name,
                    SHA1 = Convert.ToHexString(SHA1.HashData(bytes)), SHA256 = Convert.ToHexString(SHA256.HashData(bytes)),
                    Size = bytes.LongLength, NotesMarkdown = notes,
                },
            },
        }));
        return path;
    }

    [Fact]
    public async Task A_release_of_the_feed_is_found_downloaded_and_verified()
    {
        Publish("2.0.1");
        var backend = Create();

        var release = await backend.CheckAsync(UpdateChannel.Stable, TestContext.Current.CancellationToken);
        Assert.Equal("2.0.1", release!.Version.ToString());
        await backend.DownloadAsync(release, _ => { }, TestContext.Current.CancellationToken);
        await backend.VerifyAsync(release, TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(Packages, "EvoMuteTest-2.0.1-full.nupkg")));
    }

    [Fact]
    public async Task A_damaged_package_is_refused()
    {
        var path = Publish("2.0.1");
        var bytes = File.ReadAllBytes(path);
        bytes[40] ^= 1;
        File.WriteAllBytes(path, bytes);
        var backend = Create();
        var release = await backend.CheckAsync(UpdateChannel.Stable, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InvalidDataException>(
            () => backend.DownloadAsync(release!, _ => { }, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_file_changed_after_the_download_is_refused_and_fetched_again()
    {
        Publish("2.0.1");
        var backend = Create();
        var release = await backend.CheckAsync(UpdateChannel.Stable, TestContext.Current.CancellationToken);
        var local = Path.Combine(Packages, "EvoMuteTest-2.0.1-full.nupkg");
        File.WriteAllText(local, "left by someone else"); // Velopack takes a file that is already there

        await backend.DownloadAsync(release!, _ => { }, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidDataException>(() => backend.VerifyAsync(release!, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(local));

        await backend.DownloadAsync(release!, _ => { }, TestContext.Current.CancellationToken);
        await backend.VerifyAsync(release!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_missing_feed_another_processor_and_another_program_give_nothing_to_install()
    {
        var cancel = TestContext.Current.CancellationToken;
        Assert.Null(await Create().CheckAsync(UpdateChannel.Stable, cancel));

        var other = VelopackBackend.ChannelName(
            RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? Architecture.X64 : Architecture.Arm64, UpdateChannel.Stable);
        Publish("2.0.1", channel: other);
        Assert.Null(await Create().CheckAsync(UpdateChannel.Stable, cancel));

        Publish("2.0.1", id: "SomethingElse");
        var error = await Assert.ThrowsAsync<UpdateException>(() => Create().CheckAsync(UpdateChannel.Stable, cancel));
        Assert.Equal(UpdateError.Corrupt, error.Error);
    }

    [Fact]
    public void The_installed_package_is_kept_as_the_way_back()
    {
        var installed = Publish("2.0.0");
        File.Copy(installed, Path.Combine(Packages, "EvoMuteTest-2.0.0-full.nupkg"));

        Create().KeepCurrentForRollback();

        var newer = new VelopackBackend(
            new UpdateLocations("", Feed), Path.Combine(_root, "rollback"), new TestVelopackLocator("EvoMuteTest", "2.0.1", Packages));
        Assert.Equal("2.0.0", newer.PreviousVersion?.ToString());

        // Fetching the next version keeps the current one and the one before it.
        File.Copy(Publish("2.0.1"), Path.Combine(Packages, "EvoMuteTest-2.0.1-full.nupkg"));
        newer.KeepCurrentForRollback();
        Assert.Equal("2.0.0", newer.PreviousVersion?.ToString());
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_root, "rollback")).Length);
    }

    [Fact]
    public async Task With_a_key_only_a_release_signed_with_it_is_taken()
    {
        var cancel = TestContext.Current.CancellationToken;
        using var owner = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var key = Convert.ToBase64String(owner.ExportSubjectPublicKeyInfo());

        Publish("2.0.1", notes: "Fixes.");
        var unsigned = await Assert.ThrowsAsync<UpdateException>(() => Create(key).CheckAsync(UpdateChannel.Stable, cancel));
        Assert.Equal(UpdateError.Untrusted, unsigned.Error);

        File.Delete(Path.Combine(Feed, "EvoMuteTest-2.0.1-full.nupkg"));
        Publish("2.0.1", signer: stranger, notes: "Fixes.");
        var foreign = await Assert.ThrowsAsync<UpdateException>(() => Create(key).CheckAsync(UpdateChannel.Stable, cancel));
        Assert.Equal(UpdateError.Untrusted, foreign.Error);

        File.Delete(Path.Combine(Feed, "EvoMuteTest-2.0.1-full.nupkg"));
        Publish("2.0.1", signer: owner, notes: "Fixes.");
        var backend = Create(key);
        var release = await backend.CheckAsync(UpdateChannel.Stable, cancel);
        Assert.Equal("Fixes.", release!.Notes);
        await backend.DownloadAsync(release, _ => { }, cancel);
        await backend.VerifyAsync(release, cancel);
    }

    [Fact]
    public void A_signature_holds_only_for_the_package_it_was_made_for()
    {
        using var owner = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var key = Convert.ToBase64String(owner.ExportSubjectPublicKeyInfo());
        byte[] For(string version, string hash, string channel) => ReleaseSignature.Message("EvoMuteApp", version, hash, 10, channel);
        var notes = ReleaseSignature.Sign(owner, "Text", For("2.0.1", "AB", "win-x64-stable"));

        Assert.True(ReleaseSignature.Verify(key, notes, For("2.0.1", "ab", "win-x64-stable"))); // the case of the hash does not count
        Assert.False(ReleaseSignature.Verify(key, notes, For("2.0.2", "AB", "win-x64-stable")));
        Assert.False(ReleaseSignature.Verify(key, notes, For("2.0.1", "AC", "win-x64-stable")));
        Assert.False(ReleaseSignature.Verify(key, notes, For("2.0.1", "AB", "win-arm64-stable")));
        Assert.False(ReleaseSignature.Verify("not a key", notes, For("2.0.1", "AB", "win-x64-stable")));
        Assert.Equal("Text", ReleaseSignature.Strip(notes));
    }

    [Fact]
    public async Task An_older_release_is_not_offered()
    {
        Publish("1.9.0");

        Assert.Null(await Create().CheckAsync(UpdateChannel.Stable, TestContext.Current.CancellationToken));
    }
}

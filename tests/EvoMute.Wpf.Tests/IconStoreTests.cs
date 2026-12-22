using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Tests;

public sealed class IconStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("evomute-icons-").FullName;
    private readonly Dictionary<string, byte[]> _programs = new(StringComparer.OrdinalIgnoreCase) { ["game"] = [1, 1] };
    private int _extractions;

    public void Dispose() => Directory.Delete(_folder, true);

    // "Images" are any bytes not starting with 0, which stands for a file that is no picture.
    private IconStore Create(int maxEntries = 100) => new(
        _folder,
        name =>
        {
            _extractions++;
            return _programs.GetValueOrDefault(name);
        },
        bytes => bytes is [0, ..] ? null : bytes,
        maxEntries);

    [Fact]
    public void An_icon_is_taken_from_the_program_once_and_kept_for_when_it_is_not_running()
    {
        var store = Create();
        Assert.Equal([1, 1], store.Get("game"));
        Assert.Equal([1, 1], store.Get("Game"));
        Assert.Null(store.Get("unknown"));
        Assert.Null(store.Get("unknown"));
        Assert.Equal(2, _extractions);

        _programs.Clear();
        Assert.Equal([1, 1], Create().Get("game"));
    }

    [Fact]
    public void An_own_icon_replaces_it_until_reset()
    {
        var file = Path.Combine(_folder, "mine.png");
        File.WriteAllBytes(file, [2, 2]);
        var store = Create();

        Assert.True(store.SetCustom("game", file));
        Assert.Equal([2, 2], Create().Get("game"));
        Assert.True(store.HasCustom("game"));

        store.Reset("game");
        Assert.False(store.HasCustom("game"));
        Assert.Equal([1, 1], store.Get("game"));
    }

    [Fact]
    public void A_file_that_is_no_picture_or_too_large_is_refused()
    {
        var text = Path.Combine(_folder, "text.png");
        File.WriteAllBytes(text, [0]);
        var large = Path.Combine(_folder, "large.png");
        File.WriteAllBytes(large, Enumerable.Repeat((byte)3, 1024 * 1024 + 1).ToArray());
        var store = Create();

        Assert.False(store.SetCustom("game", text));
        Assert.False(store.SetCustom("game", large));
        Assert.False(store.SetCustom("game", Path.Combine(_folder, "missing.png")));
        Assert.False(store.HasCustom("game"));
    }

    [Fact]
    public void The_cache_does_not_grow_without_end()
    {
        var store = Create(maxEntries: 3);
        for (var i = 0; i < 8; i++)
        {
            _programs["app" + i] = [(byte)(i + 1)];
            store.Get("app" + i);
        }

        Assert.Equal(3, Directory.GetFiles(Path.Combine(_folder, "cache")).Length);
    }
}

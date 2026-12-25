using System.Security.Cryptography;
using System.Text;

namespace EvoMute.Desktop.ViewModels;

/// <summary>
/// Icons of other programs: the user's own picture, else the one taken from the running program and cached. Everything
/// stays on this computer.
/// </summary>
/// <param name="extract">The icon of a running program as PNG, or null.</param>
/// <param name="toPng">A small PNG of a picture file, or null when the bytes are no picture.</param>
/// <param name="describe">The name the maker gave a running program, or null.</param>
public sealed class IconStore(
    string folder, Func<string, byte[]?> extract, Func<byte[], byte[]?> toPng, int maxEntries = 100, Func<string, string?>? describe = null)
{
    private const int MaxTitle = 80;
    private const int MaxSourceBytes = 1024 * 1024;

    private readonly Dictionary<string, byte[]?> _memory = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, string?> _titles = new(StringComparer.OrdinalIgnoreCase);

    private string CacheFolder => Path.Combine(folder, "cache");

    public byte[]? Get(string application)
    {
        if (_memory.TryGetValue(application, out var known))
        {
            return known;
        }

        var icon = Read(CustomPath(application)) ?? Read(CachePath(application));
        if (icon is null && extract(application) is { } found)
        {
            icon = found;
            Store(CachePath(application), found);
            Trim();
        }

        return _memory[application] = icon;
    }

    /// <summary>Kept like the icon, for when the program does not run.</summary>
    public string? TitleOf(string application)
    {
        if (_titles.TryGetValue(application, out var known))
        {
            return known;
        }

        var path = CachePath(application) + ".txt";
        var title = Clean(Read(path) is { } bytes ? Encoding.UTF8.GetString(bytes) : null);
        if (title is null && Clean(describe?.Invoke(application)) is { } found)
        {
            title = found;
            Store(path, Encoding.UTF8.GetBytes(found));
        }

        return _titles[application] = title;

        static string? Clean(string? text) => text?.Trim() is { Length: > 0 and <= MaxTitle } name ? name : null;
    }

    public bool HasCustom(string application) => File.Exists(CustomPath(application));

    /// <returns>False when the file is missing, too large or no picture.</returns>
    public bool SetCustom(string application, string file)
    {
        try
        {
            if (new FileInfo(file) is not { Exists: true, Length: <= MaxSourceBytes }
                || toPng(File.ReadAllBytes(file)) is not { } png
                || !Store(CustomPath(application), png))
            {
                return false;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        _memory.Remove(application);
        return true;
    }

    public void Reset(string application)
    {
        try
        {
            File.Delete(CustomPath(application));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The own picture stays; the next reset tries again.
        }

        _memory.Remove(application);
    }

    // A name may be a pattern such as "*game*", so it cannot be a file name itself.
    private static string FileName(string application) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(application.ToUpperInvariant())))[..32] + ".png";

    private string CustomPath(string application) => Path.Combine(folder, "custom", FileName(application));

    private string CachePath(string application) => Path.Combine(CacheFolder, FileName(application));

    private static byte[]? Read(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool Store(string path, byte[] content)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, content);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false; // an icon that cannot be cached is extracted again
        }
    }

    private void Trim()
    {
        try
        {
            foreach (var file in new DirectoryInfo(CacheFolder).GetFiles("*.png").OrderByDescending(f => f.LastWriteTimeUtc).Skip(maxEntries))
            {
                file.Delete();
                File.Delete(file.FullName + ".txt");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Trimmed with the next new icon.
        }
    }
}

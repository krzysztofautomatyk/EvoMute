using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Media.Imaging;

namespace EvoMute.Desktop;

/// <summary>Icons read from the programs on this computer; none are shipped or downloaded.</summary>
internal static class ProgramIcons
{
    private const int Size = 64;

    /// <returns>The icon of a running program of that name, or null.</returns>
    public static byte[]? Extract(string application)
    {
        var processes = Process.GetProcessesByName(application);
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    if (process.MainModule?.FileName is { } path
                        && System.Drawing.Icon.ExtractAssociatedIcon(path) is { } icon)
                    {
                        using (icon)
                        using (var bitmap = icon.ToBitmap())
                        using (var stream = new MemoryStream())
                        {
                            bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                            return stream.ToArray();
                        }
                    }
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or ArgumentException)
                {
                    // Elevated or just ended; another process of the name may do.
                }
            }

            return null;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    /// <returns>The description in the file of a running program of that name, or null.</returns>
    public static string? Describe(string application)
    {
        var processes = Process.GetProcessesByName(application);
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    if (process.MainModule?.FileVersionInfo.FileDescription is { Length: > 0 } text)
                    {
                        return text;
                    }
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
                {
                    // As for the icon.
                }
            }

            return null;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private const int MaxDimension = 4096;
    private const long MaxPixels = 16_777_216;

    /// <returns>A small PNG of the picture, or null when the bytes are no picture.</returns>
    public static byte[]? ToPng(byte[] picture)
    {
        try
        {
            using var headerStream = new MemoryStream(picture);
            var header = BitmapDecoder.Create(headerStream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (header.Frames.Count == 0
                || header.Frames.Any(f => f.PixelWidth <= 0 || f.PixelHeight <= 0
                    || f.PixelWidth > MaxDimension || f.PixelHeight > MaxDimension
                    || (long)f.PixelWidth * f.PixelHeight > MaxPixels))
            {
                return null;
            }

            using var input = new MemoryStream(picture);
            var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            // An ICO holds several sizes: the largest that is not above ours, else the smallest.
            var frame = decoder.Frames.OrderBy(f => f.PixelWidth > Size).ThenByDescending(f => f.PixelWidth <= Size ? f.PixelWidth : -f.PixelWidth).First();
            BitmapSource source = frame.PixelWidth > Size || frame.PixelHeight > Size
                ? new TransformedBitmap(frame, new System.Windows.Media.ScaleTransform(
                    (double)Size / Math.Max(frame.PixelWidth, frame.PixelHeight),
                    (double)Size / Math.Max(frame.PixelWidth, frame.PixelHeight)))
                : frame;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return stream.ToArray();
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or IOException
            or OverflowException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}

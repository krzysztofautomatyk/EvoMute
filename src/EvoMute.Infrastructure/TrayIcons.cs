using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using EvoMute.Core;

namespace EvoMute.App;

public enum TrayGlyph
{
    Standby,
    Listening,
    Speaking,
    Muted,
    Ducking,
    Paused,
    Disabled,
    Recovery,
    Problem,
}

/// <summary>State icons that differ in outline as well as in colour, so that colour is never the only sign.</summary>
public static class TrayIcons
{
    public static TrayGlyph GlyphOf(CoordinatorStatus status) => status.State switch
    {
        EvoMuteState.Error or EvoMuteState.DeviceUnavailable => TrayGlyph.Problem,
        _ when status.RestorePending => TrayGlyph.Recovery,
        EvoMuteState.Disabled => status.Paused || status.SuspendedBy is not null ? TrayGlyph.Paused : TrayGlyph.Disabled,
        EvoMuteState.Standby => TrayGlyph.Standby,
        EvoMuteState.Listening => TrayGlyph.Listening,
        EvoMuteState.SpeechDetected => TrayGlyph.Speaking,
        _ => status.Mode == MuteMode.AudioDucking ? TrayGlyph.Ducking : TrayGlyph.Muted,
    };

    public static Color ColorOf(TrayGlyph glyph) => glyph switch
    {
        TrayGlyph.Standby or TrayGlyph.Listening or TrayGlyph.Speaking => Color.FromArgb(22, 148, 84),
        TrayGlyph.Muted or TrayGlyph.Ducking => Color.FromArgb(230, 126, 20),
        TrayGlyph.Paused => Color.FromArgb(37, 99, 235),
        TrayGlyph.Disabled => Color.FromArgb(128, 134, 140),
        TrayGlyph.Recovery => Color.FromArgb(124, 58, 237),
        _ => Color.FromArgb(212, 48, 48),
    };

    public static Icon Create(TrayGlyph glyph, int size)
    {
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            Draw(g, glyph, size);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    public static void Draw(Graphics g, TrayGlyph glyph, float size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(size / 32, size / 32);
        var color = ColorOf(glyph);
        using var fill = new SolidBrush(color);
        using var white = new Pen(Color.White, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var ring = new Pen(color, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        switch (glyph)
        {
            case TrayGlyph.Standby: // ring with a dot
                g.DrawEllipse(ring, 3, 3, 26, 26);
                g.FillEllipse(fill, 11, 11, 10, 10);
                break;
            case TrayGlyph.Listening: // disc with sound bars
                g.FillEllipse(fill, 0, 0, 32, 32);
                g.DrawLine(white, 9, 14, 9, 18);
                g.DrawLine(white, 16, 8, 16, 24);
                g.DrawLine(white, 23, 13, 23, 19);
                break;
            case TrayGlyph.Speaking: // large dot between two waves
                g.FillEllipse(fill, 9, 9, 14, 14);
                g.DrawArc(ring, 2, 2, 28, 28, 135, 90);
                g.DrawArc(ring, 2, 2, 28, 28, -45, 90);
                break;
            case TrayGlyph.Muted: // square with a cross
                g.FillRectangle(fill, 1, 1, 30, 30);
                g.DrawLine(white, 9, 9, 23, 23);
                g.DrawLine(white, 23, 9, 9, 23);
                break;
            case TrayGlyph.Ducking: // shield pointing down with an arrow
                g.FillPolygon(fill, [new PointF(1, 1), new PointF(31, 1), new PointF(31, 17), new PointF(16, 32), new PointF(1, 17)]);
                g.DrawLine(white, 16, 6, 16, 21);
                g.DrawLines(white, [new PointF(9, 15), new PointF(16, 22), new PointF(23, 15)]);
                break;
            case TrayGlyph.Paused: // two bars
                g.FillRectangle(fill, 5, 3, 8, 26);
                g.FillRectangle(fill, 19, 3, 8, 26);
                break;
            case TrayGlyph.Disabled: // hollow ring with a bar
                g.DrawEllipse(ring, 3, 3, 26, 26);
                g.DrawLine(ring, 10, 16, 22, 16);
                break;
            case TrayGlyph.Recovery: // circling arrow
                g.DrawArc(ring, 4, 4, 24, 24, 0, 280);
                g.FillPolygon(fill, [new PointF(17, 0), new PointF(29, 5), new PointF(18, 13)]);
                break;
            default: // triangle with an exclamation mark
                g.FillPolygon(fill, [new PointF(16, 0), new PointF(32, 31), new PointF(0, 31)]);
                g.DrawLine(white, 16, 12, 16, 19);
                g.FillEllipse(Brushes.White, 13.7f, 23.5f, 4.6f, 4.6f);
                break;
        }

        g.ResetTransform();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}

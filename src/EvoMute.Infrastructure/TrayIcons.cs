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

/// <summary>
/// State icons: the tile of the logo with the colour of the state, and a different shape for each, so that colour is never
/// the only sign.
/// </summary>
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

    // The state colours of the design pack; all are at least 4.5:1 on the tile.
    public static Color ColorOf(TrayGlyph glyph) => glyph switch
    {
        TrayGlyph.Standby or TrayGlyph.Speaking => Color.FromArgb(0x65, 0xD5, 0xAC),
        TrayGlyph.Listening => Color.FromArgb(0xB7, 0xA2, 0xFF),
        TrayGlyph.Muted or TrayGlyph.Ducking => Color.FromArgb(0xF1, 0xC3, 0x6D),
        TrayGlyph.Paused or TrayGlyph.Disabled => Color.FromArgb(0xB9, 0xBB, 0xC5),
        TrayGlyph.Recovery => Color.FromArgb(0x72, 0xA8, 0xFF),
        _ => Color.FromArgb(0xFF, 0x85, 0x8D),
    };

    private static readonly Color Tile = Color.FromArgb(0x23, 0x24, 0x2A);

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
        using var tile = new SolidBrush(Tile);
        using var shape = new GraphicsPath();
        foreach (var (x, y, from) in new[] { (0f, 0f, 180f), (16f, 0f, 270f), (16f, 16f, 0f), (0f, 16f, 90f) })
        {
            shape.AddArc(x, y, 16, 16, from, 90);
        }

        shape.CloseFigure();
        g.FillPath(tile, shape);

        using var fill = new SolidBrush(color);
        using var pen = new Pen(color, 3.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        void Bars(params float[] halves)
        {
            var step = 20f / (halves.Length - 1);
            for (var i = 0; i < halves.Length; i++)
            {
                g.DrawLine(pen, 6 + (i * step), 16 - halves[i], 6 + (i * step), 16 + halves[i]);
            }
        }

        switch (glyph)
        {
            case TrayGlyph.Standby: // the wave of the logo at rest
                Bars(2, 7, 2, 7);
                break;
            case TrayGlyph.Listening: // the full wave
                Bars(3, 10, 6, 3);
                break;
            case TrayGlyph.Speaking: // the wave at its loudest
                Bars(9, 9, 9, 9);
                break;
            case TrayGlyph.Muted: // a cross
                g.DrawLine(pen, 9, 9, 23, 23);
                g.DrawLine(pen, 23, 9, 9, 23);
                break;
            case TrayGlyph.Ducking: // an arrow down
                g.DrawLine(pen, 16, 7, 16, 23);
                g.DrawLines(pen, [new PointF(9, 17), new PointF(16, 24), new PointF(23, 17)]);
                break;
            case TrayGlyph.Paused: // two bars
                g.FillRectangle(fill, 8, 8, 6, 16);
                g.FillRectangle(fill, 18, 8, 6, 16);
                break;
            case TrayGlyph.Disabled: // one flat line
                g.DrawLine(pen, 8, 16, 24, 16);
                break;
            case TrayGlyph.Recovery: // a circling arrow
                g.DrawArc(pen, 8, 8, 16, 16, 20, 270);
                g.FillPolygon(fill, [new PointF(16, 2), new PointF(26, 8), new PointF(16, 14)]);
                break;
            default: // an exclamation mark
                g.DrawLine(pen, 16, 7, 16, 17);
                g.FillEllipse(fill, 13.6f, 22, 4.8f, 4.8f);
                break;
        }

        g.ResetTransform();
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}

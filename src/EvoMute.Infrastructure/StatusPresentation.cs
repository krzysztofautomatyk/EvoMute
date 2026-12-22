using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Infrastructure;

public enum TrayGlyph
{
    Listening,
    Muted,
    Disabled,
    Problem,
    Standby,
}

/// <summary>How a coordinator status is shown to the user.</summary>
public static class StatusPresentation
{
    public static string Text(CoordinatorStatus status) => status is { State: EvoMuteState.Disabled, SuspendedBy: { } application }
        ? Strings.Format("State.Suspended", application)
        : status is { State: EvoMuteState.Disabled, Paused: true } ? Strings.Get("State.Paused")
        : Strings.Get(status.Reason == MuteReason.Manual ? "State.ManualMuted"
            : status.Reason == MuteReason.HeadsetCallMode ? "State.CallMuted"
            : status is { State: EvoMuteState.Standby, InCall: true } ? "State.InCall"
            : status is { State: EvoMuteState.Standby, Trigger: MuteTrigger.HeadsetCallMode } ? "State.CallStandby"
            : status is { State: EvoMuteState.Muted, Mode: MuteMode.AudioDucking } ? "State.Lowered"
            : "State." + status.State);

    public static TrayGlyph Glyph(EvoMuteState state) => state switch
    {
        EvoMuteState.Disabled => TrayGlyph.Disabled,
        EvoMuteState.Standby => TrayGlyph.Standby,
        EvoMuteState.Listening or EvoMuteState.SpeechDetected => TrayGlyph.Listening,
        EvoMuteState.Muted or EvoMuteState.ReleasePending or EvoMuteState.Restoring => TrayGlyph.Muted,
        _ => TrayGlyph.Problem,
    };
}

/// <summary>Icons that differ in outline as well as in colour.</summary>
public static class TrayIcons
{
    public static Color ColorOf(TrayGlyph glyph) => glyph switch
    {
        TrayGlyph.Listening or TrayGlyph.Standby => Color.FromArgb(22, 148, 84),
        TrayGlyph.Muted => Color.FromArgb(230, 126, 20),
        TrayGlyph.Disabled => Color.FromArgb(128, 134, 140),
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
        using var fill = new SolidBrush(ColorOf(glyph));
        using var white = new Pen(Color.White, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        switch (glyph)
        {
            case TrayGlyph.Listening: // disc with sound bars
                g.FillEllipse(fill, 0, 0, 32, 32);
                g.DrawLine(white, 9, 14, 9, 18);
                g.DrawLine(white, 16, 8, 16, 24);
                g.DrawLine(white, 23, 13, 23, 19);
                break;
            case TrayGlyph.Muted: // square with a cross
                g.FillRectangle(fill, 1, 1, 30, 30);
                g.DrawLine(white, 9, 9, 23, 23);
                g.DrawLine(white, 23, 9, 9, 23);
                break;
            case TrayGlyph.Standby: // ring with a dot
                using (var ring = new Pen(ColorOf(glyph), 4))
                {
                    g.DrawEllipse(ring, 3, 3, 26, 26);
                    g.FillEllipse(fill, 11, 11, 10, 10);
                }

                break;
            case TrayGlyph.Disabled: // hollow ring with a bar
                using (var ring = new Pen(ColorOf(glyph), 5))
                {
                    g.DrawEllipse(ring, 3, 3, 26, 26);
                    g.DrawLine(ring, 10, 16, 22, 16);
                }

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

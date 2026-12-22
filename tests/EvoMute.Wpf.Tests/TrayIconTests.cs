using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Desktop.Tests;

public sealed class TrayIconTests
{
    private static CoordinatorStatus Status(EvoMuteState state) => new FakeController().Status with { State = state };

    [Theory]
    [InlineData(EvoMuteState.Standby, TrayGlyph.Standby)]
    [InlineData(EvoMuteState.Listening, TrayGlyph.Listening)]
    [InlineData(EvoMuteState.SpeechDetected, TrayGlyph.Speaking)]
    [InlineData(EvoMuteState.Muted, TrayGlyph.Muted)]
    [InlineData(EvoMuteState.ReleasePending, TrayGlyph.Muted)]
    [InlineData(EvoMuteState.Disabled, TrayGlyph.Disabled)]
    [InlineData(EvoMuteState.Error, TrayGlyph.Problem)]
    [InlineData(EvoMuteState.DeviceUnavailable, TrayGlyph.Problem)]
    public void Every_state_has_its_icon(EvoMuteState state, TrayGlyph glyph)
    {
        Assert.Equal(glyph, TrayIcons.GlyphOf(Status(state)));
    }

    [Fact]
    public void Lowering_pause_suspension_and_recovery_have_their_own_icons()
    {
        Assert.Equal(TrayGlyph.Ducking, TrayIcons.GlyphOf(Status(EvoMuteState.Muted) with { Mode = MuteMode.AudioDucking }));
        Assert.Equal(TrayGlyph.Paused, TrayIcons.GlyphOf(Status(EvoMuteState.Disabled) with { Paused = true }));
        Assert.Equal(TrayGlyph.Paused, TrayIcons.GlyphOf(Status(EvoMuteState.Disabled) with { SuspendedBy = "game" }));
        Assert.Equal(TrayGlyph.Recovery, TrayIcons.GlyphOf(Status(EvoMuteState.Listening) with { RestorePending = true }));
        Assert.Equal(TrayGlyph.Recovery, TrayIcons.GlyphOf(Status(EvoMuteState.Disabled) with { Paused = true, RestorePending = true }));
    }

    [Fact]
    public void No_two_icons_have_the_same_outline()
    {
        var outlines = Enum.GetValues<TrayGlyph>().Select(glyph =>
        {
            using var bitmap = new System.Drawing.Bitmap(32, 32);
            using (var g = System.Drawing.Graphics.FromImage(bitmap))
            {
                TrayIcons.Draw(g, glyph, 32);
            }

            // Only what is covered, not in which colour.
            return string.Concat(Enumerable.Range(0, 32 * 32).Select(i =>
            {
                var pixel = bitmap.GetPixel(i % 32, i / 32);
                return pixel.A < 128 ? '.' : pixel is { R: > 230, G: > 230, B: > 230 } ? 'w' : '#';
            }));
        }).ToList();

        Assert.Equal(outlines.Count, outlines.Distinct().Count());
    }
}

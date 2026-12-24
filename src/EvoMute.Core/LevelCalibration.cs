namespace EvoMute.Core;

/// <summary>A minimum level from a few seconds of the user's own speech, so that quieter voices farther away stay out.</summary>
public static class LevelCalibration
{
    /// <summary>About one second of speech.</summary>
    public const int FewestFrames = 30;

    /// <summary>Below the quieter parts of the user's own words, so that none of them is cut.</summary>
    private const int Margin = 10;

    /// <param name="speechDb">The level of every frame the detector took for speech.</param>
    /// <returns>The minimum level in dB in steps of 5, or null when there was too little speech.</returns>
    public static int? Suggest(IReadOnlyList<float> speechDb)
    {
        if (speechDb.Count < FewestFrames)
        {
            return null;
        }

        var quieter = speechDb.Order().ElementAt(speechDb.Count / 5);
        return Math.Clamp((int)Math.Floor((quieter - Margin) / 5) * 5, -60, -20);
    }
}

using System.Text.RegularExpressions;

namespace EvoMute.Core;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>How the windows look; the same in every profile.</summary>
public sealed partial record AppSettings
{
    public AppTheme Theme { get; init; }

    /// <summary>"#RRGGBB"; empty follows the accent colour of Windows.</summary>
    public string AccentColor { get; init; } = "";

    private static string CleanColor(string? color) =>
        color?.Trim() is { } text && HexColor().IsMatch(text) ? text.ToUpperInvariant() : "";

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();
}

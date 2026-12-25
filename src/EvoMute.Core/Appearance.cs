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

    /// <summary>The value of <see cref="AccentColor"/> that follows the accent colour of Windows.</summary>
    public const string SystemAccent = "system";

    /// <summary>"#RRGGBB", <see cref="SystemAccent"/>, or empty for the violet of EvoMute.</summary>
    public string AccentColor { get; init; } = "";

    private static string CleanColor(string? color) =>
        color?.Trim() is not { } text ? ""
        : text.Equals(SystemAccent, StringComparison.OrdinalIgnoreCase) ? SystemAccent
        : HexColor().IsMatch(text) ? text.ToUpperInvariant()
        : "";

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();
}

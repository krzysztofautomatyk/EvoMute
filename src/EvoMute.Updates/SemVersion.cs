using System.Globalization;
using System.Text.RegularExpressions;

namespace EvoMute.Updates;

/// <summary>A version of Semantic Versioning 2.0.0; build metadata is dropped.</summary>
public readonly partial record struct SemVersion(int Major, int Minor, int Patch, string Prerelease) : IComparable<SemVersion>
{
    public bool IsPrerelease => !string.IsNullOrEmpty(Prerelease);

    public static SemVersion Parse(string text) =>
        TryParse(text, out var version) ? version : throw new FormatException($"Not a semantic version: {text}");

    public static bool TryParse(string? text, out SemVersion version)
    {
        var match = Pattern().Match(text ?? "");
        if (match.Success
            && int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var major)
            && int.TryParse(match.Groups[2].Value, CultureInfo.InvariantCulture, out var minor)
            && int.TryParse(match.Groups[3].Value, CultureInfo.InvariantCulture, out var patch))
        {
            version = new SemVersion(major, minor, patch, match.Groups[4].Value);
            return true;
        }

        version = default;
        return false;
    }

    public int CompareTo(SemVersion other)
    {
        var core = (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));
        if (core != 0)
        {
            return core;
        }

        // A release is newer than any of its prereleases.
        if (!IsPrerelease || !other.IsPrerelease)
        {
            return other.IsPrerelease.CompareTo(IsPrerelease);
        }

        var mine = Prerelease.Split('.');
        var theirs = other.Prerelease.Split('.');
        for (var i = 0; i < Math.Min(mine.Length, theirs.Length); i++)
        {
            var mineIsNumber = long.TryParse(mine[i], NumberStyles.None, CultureInfo.InvariantCulture, out var a);
            var theirsIsNumber = long.TryParse(theirs[i], NumberStyles.None, CultureInfo.InvariantCulture, out var b);
            var order = mineIsNumber && theirsIsNumber ? a.CompareTo(b)
                : mineIsNumber ? -1
                : theirsIsNumber ? 1
                : string.CompareOrdinal(mine[i], theirs[i]);
            if (order != 0)
            {
                return order;
            }
        }

        return mine.Length.CompareTo(theirs.Length);
    }

    public override string ToString() => $"{Major}.{Minor}.{Patch}" + (IsPrerelease ? "-" + Prerelease : "");

    [GeneratedRegex(@"^(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+[0-9A-Za-z.-]+)?$")]
    private static partial Regex Pattern();
}

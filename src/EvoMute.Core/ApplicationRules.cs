using System.Text.RegularExpressions;

namespace EvoMute.Core;

public enum RulePolicy
{
    /// <summary>The global settings apply. Useful to lift one application out of a wider pattern.</summary>
    Default,
    Mute,

    /// <summary>Lowered to a level of its own while the user speaks.</summary>
    Duck,

    /// <summary>Its audio is never changed.</summary>
    Exclude,

    /// <summary>Lowered relative to its own volume.</summary>
    Custom,

    /// <summary>While this application runs, EvoMute changes nothing at all.</summary>
    Suspend,
}

public sealed record ApplicationRule
{
    public const int MaxPriority = 100;

    /// <summary>A process name without ".exe"; "*" and "?" stand for any characters.</summary>
    public string Application { get; init; } = "";

    public bool Enabled { get; init; } = true;

    public RulePolicy Policy { get; init; }

    /// <summary>For <see cref="RulePolicy.Duck"/> the level, for <see cref="RulePolicy.Custom"/> the part of the own level.</summary>
    public int VolumePercent { get; init; } = 20;

    /// <summary>Decides between patterns that match the same application; higher wins.</summary>
    public int Priority { get; init; }
}

/// <summary>What to do with the session of one application while the user speaks.</summary>
public readonly record struct SessionChange(bool Mute, int Percent, bool Relative);

public static class ApplicationRules
{
    /// <summary>
    /// The one rule that applies, or null. Higher priority wins, then a name over a pattern, then the longer pattern,
    /// then the policy that does less to the audio. The order of the list never decides.
    /// </summary>
    public static ApplicationRule? Find(IReadOnlyList<ApplicationRule> rules, string application) => rules
        .Where(r => r.Enabled && Matches(r.Application, application))
        .OrderByDescending(r => r.Priority)
        .ThenByDescending(r => !IsPattern(r.Application))
        .ThenByDescending(r => r.Application.Length)
        .ThenBy(r => Invasiveness(r.Policy))
        .ThenBy(r => r.Application, StringComparer.OrdinalIgnoreCase)
        .ThenByDescending(r => r.VolumePercent)
        .FirstOrDefault();

    /// <summary>Null when the session has to be left alone.</summary>
    public static SessionChange? Change(IReadOnlyList<ApplicationRule> rules, string application, MuteMode mode, int duckPercent)
    {
        var rule = Find(rules, application);
        var change = rule?.Policy switch
        {
            RulePolicy.Exclude or RulePolicy.Suspend => (SessionChange?)null,
            RulePolicy.Mute => new SessionChange(true, 0, false),
            RulePolicy.Duck => new SessionChange(false, rule.VolumePercent, false),
            RulePolicy.Custom => new SessionChange(false, rule.VolumePercent, true),
            _ => mode == MuteMode.AudioDucking ? new SessionChange(false, duckPercent, false) : new SessionChange(true, 0, false),
        };

        // Volume 0 would lose the left/right balance on some drivers, so 0 % uses the mute flag.
        return change is { Percent: 0 } ? new SessionChange(true, 0, false) : change;
    }

    /// <summary>True when muting the whole output would not do what a rule asks for.</summary>
    public static bool NeedSessions(IReadOnlyList<ApplicationRule> rules, MuteMode mode) =>
        mode == MuteMode.ApplicationMuting
        || rules.Any(r => r.Enabled && r.Policy switch
        {
            RulePolicy.Exclude or RulePolicy.Duck or RulePolicy.Custom => true,
            RulePolicy.Mute => mode == MuteMode.AudioDucking,
            _ => false,
        });

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(200);

    public static bool Matches(string pattern, string application)
    {
        if (!IsPattern(pattern))
        {
            return pattern.Equals(application, StringComparison.OrdinalIgnoreCase);
        }

        try
        {
            return Regex.IsMatch(
                application,
                "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                MatchTimeout);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    /// <summary>Accepts what a user types or picks: a name, a file name or a full path.</summary>
    public static string CleanName(string? text)
    {
        var name = (text ?? "").Trim().Trim('"').Trim();
        name = name[(name.LastIndexOfAny(['\\', '/']) + 1)..];
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    /// <summary>One valid rule per name; the first one wins.</summary>
    public static ApplicationRule[] Clean(IReadOnlyList<ApplicationRule>? rules) =>
    [
        .. (rules ?? [])
            .Where(r => r is not null)
            .Select(r => r with
            {
                Application = CleanName(r.Application),
                Policy = Enum.IsDefined(r.Policy) ? r.Policy : RulePolicy.Default,
                VolumePercent = Math.Clamp(r.VolumePercent, 0, 100),
                Priority = Math.Clamp(r.Priority, -ApplicationRule.MaxPriority, ApplicationRule.MaxPriority),
            })
            .Where(r => r.Application.Length > 0)
            .DistinctBy(r => r.Application, StringComparer.OrdinalIgnoreCase),
    ];

    private static bool IsPattern(string name) => name.AsSpan().IndexOfAny('*', '?') >= 0;

    private static int Invasiveness(RulePolicy policy) => policy switch
    {
        RulePolicy.Suspend => 0,
        RulePolicy.Exclude => 1,
        RulePolicy.Custom => 2,
        RulePolicy.Duck => 3,
        RulePolicy.Default => 4,
        _ => 5,
    };
}

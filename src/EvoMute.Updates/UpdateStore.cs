using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace EvoMute.Updates;

public enum UpdateOutcome
{
    Installed,
    Failed,
    RolledBack,
}

/// <summary>An installation that was started and not yet confirmed by a healthy start.</summary>
public sealed record PendingUpdate(string From, string To, int Starts = 0, bool RollingBack = false);

public sealed record UpdateHistoryEntry(string From, string To, UpdateOutcome Outcome, DateTimeOffset? At);

public sealed record UpdateRecord
{
    public DateTimeOffset? LastChecked { get; init; }

    /// <summary>A version that is not announced again.</summary>
    public string? Skipped { get; init; }
    public DateTimeOffset? RemindAfter { get; init; }
    public PendingUpdate? Pending { get; init; }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<UpdateHistoryEntry> History { get; init; } = [];

    public UpdateRecord Add(UpdateHistoryEntry entry) => this with { History = [entry, .. History.Take(19)] };
}

/// <summary>The state of updating, kept with the settings so that no update can remove it.</summary>
public sealed class UpdateStore(string path, ILogger logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    // One instance serves the whole program; a read during a replacement would fail and look like an empty state.
    private readonly Lock _gate = new();

    public UpdateRecord Read()
    {
        using var _ = _gate.EnterScope();
        try
        {
            return File.Exists(path) && JsonSerializer.Deserialize<UpdateRecord>(File.ReadAllText(path), Json) is { } record
                ? record with { History = record.History ?? [] }
                : new UpdateRecord();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(e, "The update state could not be read");
            return new UpdateRecord();
        }
    }

    public void Write(UpdateRecord record)
    {
        using var _ = _gate.EnterScope();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(record, Json));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "The update state could not be written");
        }
    }
}

using Microsoft.Extensions.Logging;

namespace EvoMute.Core;

/// <summary>
/// Takes over the data of VoiceMute 1.x once. The old folder is left in place, except for the recovery journal,
/// which is moved so that only one program undoes the changes recorded in it.
/// </summary>
public static class LegacyMigration
{
    private const string Marker = "migrated-from-voicemute";
    private const string Journal = "recovery.json";

    /// <summary>
    /// Data of VoiceMute is waiting to be taken over. After <see cref="Run"/> this means that it failed; own settings
    /// written now would end the attempts.
    /// </summary>
    public static bool IsPending(string? legacyDirectory, string dataDirectory) =>
        Directory.Exists(legacyDirectory)
        && !File.Exists(Path.Combine(dataDirectory, Marker))
        && !File.Exists(Path.Combine(dataDirectory, "settings.json"));

    /// <returns>True when data was taken over now.</returns>
    public static bool Run(string legacyDirectory, string dataDirectory, ILogger logger)
    {
        var marker = Path.Combine(dataDirectory, Marker);
        if (!IsPending(legacyDirectory, dataDirectory))
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(Path.Combine(dataDirectory, "languages"));
            Copy("headsets.txt");
            var languages = Path.Combine(legacyDirectory, "languages");
            if (Directory.Exists(languages))
            {
                foreach (var file in Directory.EnumerateFiles(languages, "*.json"))
                {
                    Copy(Path.Combine("languages", Path.GetFileName(file)));
                }
            }

            var journal = Path.Combine(legacyDirectory, Journal);
            if (File.Exists(journal))
            {
                var destination = Path.Combine(dataDirectory, Journal);
                if (!File.Exists(destination))
                {
                    File.Move(journal, destination, overwrite: false);
                }
                else
                {
                    logger.LogWarning("A recovery journal already exists; moving the legacy journal to recovery.legacy.json");
                    File.Move(journal, Path.Combine(dataDirectory, "recovery.legacy.json"), overwrite: true);
                }
            }

            Copy("settings.json"); // last: its presence means the migration is complete
            AtomicFile.Write(marker, []);
            logger.LogInformation("Data of VoiceMute was taken over");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Data of VoiceMute could not be taken over; trying again at the next start");
            return false;
        }

        void Copy(string name)
        {
            var source = Path.Combine(legacyDirectory, name);
            if (File.Exists(source))
            {
                AtomicFile.Write(Path.Combine(dataDirectory, name), File.ReadAllBytes(source));
            }
        }
    }
}

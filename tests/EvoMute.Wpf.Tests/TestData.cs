using System.Runtime.CompilerServices;

namespace EvoMute.Desktop.Tests;

internal static class TestData
{
    /// <summary>Keeps reports and language files of a real installation out of the tests.</summary>
    [ModuleInitializer]
    internal static void Redirect() => Environment.SetEnvironmentVariable(
        "EVOMUTE_DATA_DIR", Directory.CreateTempSubdirectory("evomute-wpf-data-").FullName);
}

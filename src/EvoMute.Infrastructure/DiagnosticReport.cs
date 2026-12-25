using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using EvoMute.Core;

namespace EvoMute.App;

/// <summary>A zip file the user can hand to support. Created only on request and never sent.</summary>
internal static partial class DiagnosticReport
{
    public static void Save(string path, CoordinatorStatus status, IAudioDeviceManager devices)
    {
        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        Add("report.txt", Describe(status, devices));
        foreach (var file in new[] { AppPaths.Settings }.Concat(
            Directory.Exists(AppPaths.Logs) ? Directory.EnumerateFiles(AppPaths.Logs, "evomute*.log").Order() : []))
        {
            if (File.Exists(file))
            {
                Add(Path.GetFileName(file), File.ReadAllText(file));
            }
        }

        void Add(string name, string text)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), Encoding.UTF8);
            writer.Write(Redact(text, Environment.UserName, Environment.MachineName));
        }
    }

    public static string SystemSummary() =>
        $"EvoMute {Application.ProductVersion}, {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, "
        + $"{RuntimeInformation.FrameworkDescription}, language {System.Globalization.CultureInfo.CurrentUICulture.Name}";

    /// <summary>Removes the user and computer name wherever they occur and shortens device identifiers.</summary>
    public static string Redact(string text, string userName, string machineName)
    {
        text = ProfilePath().Replace(text, "$1<user>");
        // JSON writes letters such as "ł" as an escape, so both forms are looked for.
        static string Json(string name) => System.Text.Json.JsonEncodedText.Encode(name).ToString();
        foreach (var (name, label) in new[]
            { (userName, "<user>"), (Json(userName), "<user>"), (machineName, "<computer>"), (Json(machineName), "<computer>") })
        {
            if (name.Length > 2)
            {
                text = Regex.Replace(text, Regex.Escape(name), label, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
        }

        return LongId().Replace(text, "{..$1}");
    }

    private static string Describe(CoordinatorStatus status, IAudioDeviceManager devices)
    {
        using var process = Process.GetCurrentProcess();
        var text = new StringBuilder()
            .AppendLine(SystemSummary())
            .AppendLine($"Created {DateTimeOffset.Now:O}, running since {process.StartTime:O}")
            .AppendLine($"Private memory {process.PrivateMemorySize64 / 1048576} MB, processor time {process.TotalProcessorTime}")
            .AppendLine($"State {status.State}, problem {status.Problem}, reason {status.Reason}, trigger {status.Trigger}, recovery journal {File.Exists(AppPaths.Journal)}")
            .AppendLine($"Headset profile {devices.GetHeadsetProfile()}, recording: [{string.Join(", ", devices.GetMicrophoneUsers())}], call {status.InCall}")
            .AppendLine().AppendLine("Microphones");
        foreach (var device in devices.GetMicrophones())
        {
            text.AppendLine($"  {device}");
        }

        text.AppendLine("Outputs");
        foreach (var device in devices.GetOutputs())
        {
            text.AppendLine($"  {device}");
        }

        text.AppendLine("Recent mutes");
        foreach (var mute in status.RecentMutes)
        {
            text.AppendLine($"  {mute}");
        }

        return text.ToString();
    }

    [GeneratedRegex(@"([A-Za-z]:\\{1,2}Users\\{1,2})[^\\\r\n""]+", RegexOptions.IgnoreCase)]
    private static partial Regex ProfilePath();

    [GeneratedRegex(@"\{[0-9a-fA-F]{8}-[0-9a-fA-F-]{19}([0-9a-fA-F]{8})\}")]
    private static partial Regex LongId();
}

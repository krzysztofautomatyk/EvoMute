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
        var temp = $"{path}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                Add(zip, "report.txt", Describe(status, devices));
                var updateState = Path.Combine(AppPaths.DataDirectory, "update.json");
                foreach (var file in new[] { AppPaths.Settings, updateState }.Concat(
                    Directory.Exists(AppPaths.Logs) ? Directory.EnumerateFiles(AppPaths.Logs, "evomute*.log").Order() : []))
                {
                    if (TryReadShared(file) is { } content)
                    {
                        Add(zip, Path.GetFileName(file), content);
                    }
                }
            }

            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
            catch
            {
                // Best-effort temp cleanup.
            }

            throw;
        }

        static void Add(ZipArchive zip, string name, string text)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), Encoding.UTF8);
            writer.Write(Redact(text, Environment.UserName, Environment.MachineName));
        }

        static string? TryReadShared(string file)
        {
            try
            {
                if (!File.Exists(file))
                {
                    return null;
                }

                using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(input, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                return reader.ReadToEnd();
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    public static string SystemSummary() =>
        $"EvoMute {Application.ProductVersion}, {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, "
        + $"{RuntimeInformation.FrameworkDescription}, language {System.Globalization.CultureInfo.CurrentUICulture.Name}";

    /// <summary>Removes the user, domain and computer name wherever they occur and shortens device identifiers.</summary>
    public static string Redact(string text, string userName, string machineName)
    {
        text = ProfilePath().Replace(text, "$1<user>");
        // JSON writes letters such as "ł" as an escape, so both forms are looked for.
        static string Json(string name) => System.Text.Json.JsonEncodedText.Encode(name).ToString();
        var domain = Environment.UserDomainName;
        foreach (var (name, label) in new[]
            {
                (userName, "<user>"), (Json(userName), "<user>"),
                (machineName, "<computer>"), (Json(machineName), "<computer>"),
                (domain.Equals("WORKGROUP", StringComparison.OrdinalIgnoreCase) || domain.Equals(machineName, StringComparison.OrdinalIgnoreCase) ? "" : domain, "<domain>"),
            })
        {
            if (name.Length > 2)
            {
                text = Regex.Replace(text, Regex.Escape(name), label, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
            else if (name.Length > 0)
            {
                text = Regex.Replace(text, $@"([\\/]){Regex.Escape(name)}(?=[\\/""\s]|$)", $"$1{label}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
        }

        return LongId().Replace(text, "{..$1}");
    }

    private static string Describe(CoordinatorStatus status, IAudioDeviceManager devices)
    {
        var text = new StringBuilder()
            .AppendLine(SystemSummary());
        try
        {
            using var process = Process.GetCurrentProcess();
            text.AppendLine($"Created {DateTimeOffset.Now:O}, running since {process.StartTime:O}")
                .AppendLine($"Private memory {process.PrivateMemorySize64 / 1048576} MB, processor time {process.TotalProcessorTime}");
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            text.AppendLine($"Created {DateTimeOffset.Now:O}");
        }

        text.AppendLine($"State {status.State}, problem {status.Problem}, reason {status.Reason}, trigger {status.Trigger}, recovery journal {File.Exists(AppPaths.Journal)}");
        try
        {
            text.AppendLine($"Headset profile {devices.GetHeadsetProfile()}, recording: [{string.Join(", ", devices.GetMicrophoneUsers())}], call {status.InCall}");
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            text.AppendLine($"Headset profile unavailable ({e.GetType().Name}), call {status.InCall}");
        }

        text.AppendLine().AppendLine("Microphones");
        try
        {
            foreach (var device in devices.GetMicrophones())
            {
                text.AppendLine($"  {device}");
            }
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            text.AppendLine($"  (unavailable: {e.GetType().Name})");
        }

        text.AppendLine("Outputs");
        try
        {
            foreach (var device in devices.GetOutputs())
            {
                text.AppendLine($"  {device}");
            }
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            text.AppendLine($"  (unavailable: {e.GetType().Name})");
        }

        text.AppendLine("Recent mutes");
        foreach (var mute in status.RecentMutes)
        {
            text.AppendLine($"  {mute}");
        }

        return text.ToString();
    }

    [GeneratedRegex(@"([A-Za-z]:(?:\\{1,2}|/)Users(?:\\{1,2}|/))[^\\/\r\n""]+", RegexOptions.IgnoreCase)]
    private static partial Regex ProfilePath();

    [GeneratedRegex(@"\{[0-9a-fA-F]{8}-[0-9a-fA-F-]{19}([0-9a-fA-F]{8})\}")]
    private static partial Regex LongId();
}

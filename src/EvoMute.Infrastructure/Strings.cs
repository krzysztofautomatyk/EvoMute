using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using EvoMute.Core;

namespace EvoMute.App;

internal sealed record Language(string Code, string Name, IReadOnlyDictionary<string, string> Texts);

/// <summary>
/// User interface texts. English and Polish are built in; more languages are JSON files in the user's
/// languages folder. English fills every text that a file lacks or gets wrong.
/// </summary>
internal static partial class Strings
{
    public const string TemplateName = "template.json";

    private const long MaxLanguageBytes = 2 * 1024 * 1024;
    private static readonly Language English = ReadEmbedded("en");
    private static readonly Language[] BuiltIn = [English, ReadEmbedded("pl")];
    private static volatile Language _current = English;
    private static volatile IReadOnlyList<Language> _available = BuiltIn;

    public static IReadOnlyList<Language> Available => _available;

    public static string UserFolder => Path.Combine(AppPaths.DataDirectory, "languages");

    /// <summary>The code of the language in use, such as "pl".</summary>
    public static string CurrentCode => _current.Code;

    /// <summary>Culture matching the selected UI language (for decimal separators, dates, etc.).</summary>
    public static CultureInfo CurrentCulture
    {
        get
        {
            try
            {
                return _current.Code switch
                {
                    "pl" => CultureInfo.GetCultureInfo("pl-PL"),
                    "en" => CultureInfo.GetCultureInfo("en-US"),
                    var code => CultureInfo.GetCultureInfo(code),
                };
            }
            catch (CultureNotFoundException)
            {
                return CultureInfo.CurrentCulture;
            }
        }
    }

    public static IEnumerable<string> Keys => English.Texts.Keys;

    /// <summary>Reads the user's language files again and returns what was wrong with them.</summary>
    public static IReadOnlyList<string> Load(string folder)
    {
        var problems = new List<string>();
        var languages = BuiltIn.ToDictionary(l => l.Code, StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(folder))
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.json").Order())
            {
                if (Path.GetFileName(file).Equals(TemplateName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    if (new FileInfo(file).Length > MaxLanguageBytes)
                    {
                        problems.Add($"{Path.GetFileName(file)}: file exceeds 2 MB limit");
                        continue;
                    }

                    var language = Parse(File.ReadAllBytes(file), problems, Path.GetFileName(file));
                    languages[language.Code] = language;
                }
                catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
                {
                    problems.Add($"{Path.GetFileName(file)}: {e.Message}");
                }
            }
        }

        _available = [.. languages.Values.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase)];
        return problems;
    }

    /// <param name="code">A language code, or "auto" for the language of Windows.</param>
    public static void Use(string code)
    {
        var culture = CultureInfo.CurrentUICulture;
        _current = (code.Equals("auto", StringComparison.OrdinalIgnoreCase) ? null : Find(code))
            ?? Find(culture.Name) ?? Find(culture.TwoLetterISOLanguageName) ?? English;

        static Language? Find(string code) => Available.FirstOrDefault(l => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
    }

    public static string Get(string key) => _current.Texts.TryGetValue(key, out var text) ? text : English.Texts[key];

    public static string Format(string key, params object[] values) => string.Format(CurrentCulture, Get(key), values);

    public static void WriteTemplate()
    {
        using var source = Open("en");
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        AtomicFile.Write(Path.Combine(UserFolder, TemplateName), buffer.ToArray());
    }

    private static Stream Open(string code) =>
        typeof(Strings).Assembly.GetManifestResourceStream($"language.{code}.json")
        ?? throw new InvalidOperationException($"The built-in language {code} is missing.");

    private static Language ReadEmbedded(string code)
    {
        using var stream = Open(code);
        var texts = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        return new Language(texts["_code"], texts["_name"], texts.Where(t => !t.Key.StartsWith('_')).ToDictionary());
    }

    private static Language Parse(byte[] json, List<string> problems, string file)
    {
        var texts = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? throw new JsonException("The file is empty.");
        if (!texts.TryGetValue("_code", out var code) || !Code().IsMatch(code ?? "")
            || !texts.TryGetValue("_name", out var name) || string.IsNullOrWhiteSpace(name))
        {
            throw new JsonException("\"_code\" (such as \"de\") and \"_name\" are required.");
        }

        var valid = new Dictionary<string, string>();
        foreach (var (key, text) in texts.Where(t => !t.Key.StartsWith('_')))
        {
            if (!English.Texts.TryGetValue(key, out var original))
            {
                problems.Add($"{file}: unknown text \"{key}\"");
            }
            else if (string.IsNullOrWhiteSpace(text) || !Placeholders(text).SetEquals(Placeholders(original)))
            {
                problems.Add($"{file}: \"{key}\" is empty or its placeholders differ from English");
            }
            else
            {
                valid.Add(key, text);
            }
        }

        return new Language(code!, name, valid);
    }

    /// <summary>All braces count, so that a stray one cannot break formatting later.</summary>
    private static HashSet<string> Placeholders(string text) => [.. Brace().Matches(text).Select(m => m.Value)];

    [GeneratedRegex(@"\{\d\}|[{}]")]
    private static partial Regex Brace();

    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$")]
    private static partial Regex Code();
}

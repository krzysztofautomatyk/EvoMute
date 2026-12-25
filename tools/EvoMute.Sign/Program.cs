using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using EvoMute.Updates;

// new-key <private.pem>            writes an encrypted private key and prints the public key
// sign    <directory> <private.pem> adds a signature to every package of every feed in the directory
// verify  <directory> <public key>  fails unless every package of every feed carries a valid signature
try
{
    switch (args)
    {
        case ["new-key", var path]:
            NewKey(path);
            return 0;
        case ["sign", var directory, var path]:
            Sign(directory, path);
            return 0;
        case ["verify", var directory, var publicKey]:
            Verify(directory, publicKey);
            return 0;
        default:
            Console.Error.WriteLine("usage: new-key <private.pem> | sign <directory> <private.pem> | verify <directory> <public key>");
            return 2;
    }
}
catch (Exception e) when (e is IOException or CryptographicException or InvalidDataException or ArgumentException or JsonException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

static void NewKey(string path)
{
    if (File.Exists(path))
    {
        throw new ArgumentException($"{path} exists; a key is never overwritten");
    }

    var password = Password("Password for the new key");
    if (password.Length < 12)
    {
        throw new ArgumentException("Use a password of at least 12 characters");
    }

    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    var protection = new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000);
    File.WriteAllText(path, key.ExportEncryptedPkcs8PrivateKeyPem(password, protection));
    Console.WriteLine($"Private key: {Path.GetFullPath(path)} - keep it off the build computer, and keep a copy.");
    Console.WriteLine("Put this into EvoMuteUpdatePublicKey in Directory.Build.props:");
    Console.WriteLine(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
}

static void Sign(string directory, string keyPath)
{
    using var key = ECDsa.Create();
    key.ImportFromEncryptedPem(File.ReadAllText(keyPath), Password("Password of the key"));
    var sums = Path.Combine(directory, "SHA256SUMS.txt");
    foreach (var (feed, document, channel) in Feeds(directory))
    {
        foreach (var asset in document["Assets"]!.AsArray())
        {
            // Never sign a hash that nobody compared with the file.
            var fileName = (string)asset!["FileName"]!;
            if (string.IsNullOrWhiteSpace(fileName)
                || !fileName.Equals(Path.GetFileName(fileName), StringComparison.Ordinal)
                || fileName.Contains("..", StringComparison.Ordinal))
            {
                throw new InvalidDataException($"Unsafe file name in {Path.GetFileName(feed)}: {fileName}");
            }

            var root = Path.GetFullPath(directory);
            if (!root.EndsWith(Path.DirectorySeparatorChar))
            {
                root += Path.DirectorySeparatorChar;
            }

            var package = Path.GetFullPath(Path.Combine(root, fileName));
            if (!package.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"File escapes release directory: {fileName}");
            }

            var expectedSize = (long)asset["Size"]!;
            if (new FileInfo(package).Length != expectedSize)
            {
                throw new InvalidDataException($"{fileName} size does not match {Path.GetFileName(feed)}");
            }

            var hash = Hash(package);
            if (!hash.Equals((string)asset["SHA256"]!, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"{Path.GetFileName(package)} is not the file {Path.GetFileName(feed)} announces");
            }

            asset["NotesMarkdown"] = ReleaseSignature.Sign(key, (string?)asset["NotesMarkdown"], Message(asset, channel));
        }

        File.WriteAllText(feed, document.ToJsonString(), new UTF8Encoding(false));
        Console.WriteLine($"signed: {Path.GetFileName(feed)}");
        if (File.Exists(sums))
        {
            var name = Path.GetFileName(feed);
            File.WriteAllLines(sums, File.ReadAllLines(sums)
                .Select(line => line.EndsWith("  " + name, StringComparison.Ordinal) ? $"{Hash(feed).ToLowerInvariant()}  {name}" : line));
        }
    }
}

static void Verify(string directory, string publicKey)
{
    foreach (var (feed, document, channel) in Feeds(directory))
    {
        foreach (var asset in document["Assets"]!.AsArray())
        {
            if (!ReleaseSignature.Verify(publicKey, (string?)asset!["NotesMarkdown"], Message(asset, channel)))
            {
                throw new InvalidDataException($"{Path.GetFileName(feed)}: no valid signature for {(string)asset["FileName"]!}");
            }

            Console.WriteLine($"ok: {Path.GetFileName(feed)} -> {(string)asset["FileName"]!} is signed");
        }
    }
}

static IEnumerable<(string Path, JsonNode Document, string Channel)> Feeds(string directory)
{
    var feeds = Directory.GetFiles(directory, "releases.*.json");
    if (feeds.Length == 0)
    {
        throw new ArgumentException($"no release feed in {directory}");
    }

    return feeds.Select(path => (path, JsonNode.Parse(File.ReadAllText(path))!,
        System.IO.Path.GetFileNameWithoutExtension(path)["releases.".Length..]));
}

static byte[] Message(JsonNode asset, string channel) => ReleaseSignature.Message(
    (string)asset["PackageId"]!,
    SemVersion.Parse((string)asset["Version"]!).ToString(),
    (string)asset["SHA256"]!,
    (long)asset["Size"]!,
    channel);

static string Hash(string path)
{
    using var file = File.OpenRead(path);
    return Convert.ToHexString(SHA256.HashData(file));
}

static string Password(string prompt)
{
    if (Environment.GetEnvironmentVariable("EVOMUTE_KEY_PASSWORD") is { Length: > 0 } given)
    {
        return given;
    }

    Console.Write(prompt + ": ");
    var password = new StringBuilder();
    for (var key = Console.ReadKey(intercept: true); key.Key != ConsoleKey.Enter; key = Console.ReadKey(intercept: true))
    {
        if (key.Key == ConsoleKey.Backspace)
        {
            password.Length = Math.Max(0, password.Length - 1);
        }
        else if (key.KeyChar != '\0')
        {
            password.Append(key.KeyChar);
        }
    }

    Console.WriteLine();
    return password.ToString();
}

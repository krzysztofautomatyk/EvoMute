using System.Buffers.Binary;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using VoiceMute.Core;

namespace VoiceMute.Bench;

internal sealed record Clip(string Name, float[] Samples, int OnsetSample);

/// <summary>Builds test audio at run time. Synthetic noise uses a fixed seed, so it is reproducible.</summary>
internal static class Corpus
{
    private const int Rate = AudioFormat.SampleRate;

    private static readonly string[] Polish =
    [
        "Napisz proszę test jednostkowy dla tej klasy.", "Otwórz plik i popraw błąd w drugiej linii.",
        "Dzień dobry, chciałbym podyktować notatkę.", "Zrób podsumowanie ostatniego spotkania.",
        "Tak, zgadzam się.", "Uruchom aplikację jeszcze raz.", "Sprawdź, czy wszystko działa.",
        "Hej, jak wygląda dzisiejszy plan?", "Ustaw głośność na poprzedni poziom.", "Koniec dyktowania.",
    ];

    private static readonly string[] English =
    [
        "Please write a unit test for this class.", "Open the file and fix the second line.",
        "Hello, I would like to dictate a note.", "Summarize the last meeting.", "Yes, I agree.",
        "Run the application one more time.", "Check whether everything works.", "What is the plan for today?",
        "Set the volume to the previous level.", "End of dictation.",
    ];

    /// <summary>Local text-to-speech with one second of silence in front; the onset is measured on the clean signal.</summary>
    public static List<Clip> Speech()
    {
        var clips = new List<Clip>();
        using var synthesizer = new SpeechSynthesizer();
        foreach (var voice in synthesizer.GetInstalledVoices().Where(v => v.Enabled))
        {
            synthesizer.SelectVoice(voice.VoiceInfo.Name!);
            foreach (var text in voice.VoiceInfo.Culture?.TwoLetterISOLanguageName == "pl" ? Polish : English)
            {
                using var stream = new MemoryStream();
                synthesizer.SetOutputToAudioStream(stream, new SpeechAudioFormatInfo(Rate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
                synthesizer.Speak(text);
                synthesizer.SetOutputToNull();
                var speech = FromPcm16(stream.ToArray());
                var samples = new float[Rate + speech.Length + Rate];
                speech.CopyTo(samples, Rate);
                Scale(samples, 0.3f / samples.Max(Math.Abs));
                clips.Add(new Clip($"{voice.VoiceInfo.Name}: {text}", samples, FindOnset(samples)));
            }
        }

        return clips;
    }

    public static Clip Mix(Clip clip, float[] noise, double snrDb)
    {
        var speechRms = Rms(clip.Samples.AsSpan(clip.OnsetSample, clip.Samples.Length - clip.OnsetSample - Rate));
        var gain = speechRms / Rms(noise) / Math.Pow(10, snrDb / 20);
        return clip with { Samples = [.. clip.Samples.Select((s, i) => s + (float)(noise[i % noise.Length] * gain))] };
    }

    public static Clip Attenuate(Clip clip, float gain) => clip with { Samples = [.. clip.Samples.Select(s => s * gain)] };

    public static float[] Noise(int seconds, bool pink)
    {
        var random = new Random(1);
        var result = new float[seconds * Rate];
        double low = 0;
        for (var i = 0; i < result.Length; i++)
        {
            var white = random.NextDouble() * 2 - 1;
            low = 0.97 * low + 0.03 * white;
            result[i] = (float)(pink ? low * 0.6 : white * 0.05);
        }

        return result;
    }

    /// <summary>Short resonant clicks at an uneven typing pace.</summary>
    public static float[] Keyboard(int seconds)
    {
        var random = new Random(2);
        var result = new float[seconds * Rate];
        for (var at = 0; at < result.Length; at += Rate * random.Next(80, 260) / 1000)
        {
            double frequency = random.Next(1500, 4500);
            for (var i = 0; i < 400 && at + i < result.Length; i++)
            {
                var envelope = Math.Exp(-i / 60.0) * 0.25;
                result[at + i] += (float)(envelope * (Math.Sin(2 * Math.PI * frequency * i / Rate) * 0.5 + random.NextDouble() - 0.5));
            }
        }

        return result;
    }

    /// <summary>Broadband bursts of 250 ms every two seconds; only an approximation of a cough.</summary>
    public static float[] CoughLike(int seconds)
    {
        var random = new Random(3);
        var result = new float[seconds * Rate];
        for (var at = Rate; at < result.Length; at += 2 * Rate)
        {
            double low = 0;
            for (var i = 0; i < Rate / 4 && at + i < result.Length; i++)
            {
                low = 0.7 * low + 0.3 * (random.NextDouble() * 2 - 1);
                result[at + i] = (float)(low * 0.8 * Math.Exp(-i / 1200.0) * Math.Min(1, i / 80.0));
            }
        }

        return result;
    }

    /// <summary>Instrumental ring tones shipped with Windows; read locally and never redistributed.</summary>
    public static float[] InstrumentalMusic()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");
        return [.. Directory.GetFiles(folder, "*.wav")
            .Where(f => Path.GetFileName(f) is var n && (n.StartsWith("Alarm") || n.StartsWith("Ring0") || n.StartsWith("Ring1")))
            .Order().SelectMany(ReadWav)];
    }

    /// <summary>Reads 16-bit PCM and converts to 16 kHz mono by averaging.</summary>
    public static float[] ReadWav(string path)
    {
        var bytes = File.ReadAllBytes(path);
        int channels = 1, rate = Rate;
        for (var at = 12; at + 8 <= bytes.Length;)
        {
            var size = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at + 4));
            var id = System.Text.Encoding.ASCII.GetString(bytes, at, 4);
            at += 8;
            if (id == "fmt ")
            {
                channels = bytes[at + 2];
                rate = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at + 4));
                if (bytes[at + 14] != 16)
                {
                    return [];
                }
            }
            else if (id == "data")
            {
                var all = FromPcm16(bytes.AsSpan(at, Math.Min(size, bytes.Length - at)));
                var step = (double)rate / Rate * channels;
                var result = new float[(int)(all.Length / step)];
                for (var i = 0; i < result.Length; i++)
                {
                    var from = (int)(i * step);
                    var to = Math.Max(from + 1, Math.Min(all.Length, (int)((i + 1) * step)));
                    result[i] = all[from..to].Average();
                }

                return result;
            }

            at += size + (size & 1);
        }

        return [];
    }

    private static float[] FromPcm16(ReadOnlySpan<byte> bytes)
    {
        var result = new float[bytes.Length / 2];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes[(2 * i)..]) / 32768f;
        }

        return result;
    }

    /// <summary>First 10 ms block above -30 dB relative to the loudest block.</summary>
    private static int FindOnset(float[] samples)
    {
        const int Block = Rate / 100;
        var levels = samples.Chunk(Block).Select(c => Rms(c)).ToList();
        var limit = levels.Max() * 0.0316;
        return levels.FindIndex(l => l > limit) * Block;
    }

    public static double Rms(ReadOnlySpan<float> samples)
    {
        double sum = 0;
        foreach (var s in samples)
        {
            sum += s * s;
        }

        return Math.Sqrt(sum / samples.Length);
    }

    private static void Scale(float[] samples, float gain)
    {
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] *= gain;
        }
    }
}

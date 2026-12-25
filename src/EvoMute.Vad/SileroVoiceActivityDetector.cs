using Microsoft.ML.OnnxRuntime;
using EvoMute.Core;

namespace EvoMute.Vad;

/// <summary>Silero VAD v6.3, 16 kHz variant. Runs on the CPU from an embedded model; no file or network access.</summary>
public sealed class SileroVoiceActivityDetector : IVoiceActivityDetector
{
    /// <summary>The model expects the tail of the previous frame in front of each frame.</summary>
    private const int ContextSamples = 64;

    private readonly InferenceSession? _session;
    private readonly RunOptions _runOptions = new();
    private readonly float[] _input = new float[ContextSamples + AudioFormat.FrameSamples];
    private readonly float[] _state = new float[2 * 1 * 128];
    private readonly OrtValue? _inputValue;
    private readonly OrtValue? _stateValue;
    private readonly OrtValue? _rateValue;
    private readonly string[] _inputNames;
    private readonly OrtValue[] _inputs;
    private readonly string[] _outputNames;

    public SileroVoiceActivityDetector()
    {
        // The Windows build can emit local ETW trace events; opt out before anything runs.
        OrtEnv.Instance().DisableTelemetryEvents();

        try
        {
            using var options = new SessionOptions
            {
                IntraOpNumThreads = 1,
                InterOpNumThreads = 1,
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                EnableCpuMemArena = false,
                EnableMemoryPattern = false,
            };
            options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
            _session = new InferenceSession(LoadModel(), options);

            _inputValue = OrtValue.CreateTensorValueFromMemory(_input, [1, _input.Length]);
            _stateValue = OrtValue.CreateTensorValueFromMemory(_state, [2, 1, 128]);
            _rateValue = OrtValue.CreateTensorValueFromMemory(new long[] { AudioFormat.SampleRate }, []);
            var byName = new Dictionary<string, OrtValue> { ["input"] = _inputValue, ["state"] = _stateValue, ["sr"] = _rateValue };
            _inputNames = [.. _session.InputMetadata.Keys];
            _inputs = [.. _inputNames.Select(n => byName[n])];
            _outputNames = ["output", "stateN"];
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public float Process(ReadOnlySpan<float> frame)
    {
        if (frame.Length != AudioFormat.FrameSamples)
        {
            throw new ArgumentException($"Expected {AudioFormat.FrameSamples} samples.", nameof(frame));
        }

        var destination = _input.AsSpan(ContextSamples);
        for (var i = 0; i < frame.Length; i++)
        {
            var sample = frame[i];
            destination[i] = float.IsFinite(sample) ? sample : 0f;
        }

        using var results = _session!.Run(_runOptions, _inputNames, _inputs, _outputNames);
        var probability = results[0].GetTensorDataAsSpan<float>()[0];
        if (!float.IsFinite(probability))
        {
            Reset();
            return 0f;
        }

        results[1].GetTensorDataAsSpan<float>().CopyTo(_state);
        destination[^ContextSamples..].CopyTo(_input);
        return probability;
    }

    public void Reset()
    {
        Array.Clear(_state);
        Array.Clear(_input);
    }

    public void Dispose()
    {
        _inputValue?.Dispose();
        _stateValue?.Dispose();
        _rateValue?.Dispose();
        _runOptions.Dispose();
        _session?.Dispose();
    }

    private static byte[] LoadModel()
    {
        using var stream = typeof(SileroVoiceActivityDetector).Assembly.GetManifestResourceStream("silero_vad.onnx")
            ?? throw new InvalidOperationException("The embedded VAD model is missing.");
        var model = new byte[stream.Length];
        stream.ReadExactly(model);
        return model;
    }
}

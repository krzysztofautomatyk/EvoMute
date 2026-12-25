using System.Runtime.InteropServices;
using EvoMute.Core;

namespace EvoMute.Audio.Windows;

/// <summary>
/// Event-driven WASAPI shared-mode capture. Windows converts to 16 kHz mono, and other
/// applications keep using the same microphone. Samples exist only in memory.
/// </summary>
public sealed class AudioCaptureService : IAudioCapture
{
    private const long BufferDuration = 100 * 10_000; // 100 ms in 100 ns units

    private Stream? _stream;

    public event Action<float[]>? SamplesAvailable;

    public event Action<Exception>? Failed;

    public void Start(string deviceId)
    {
        Stop();
        try
        {
            _stream = new Stream(this, deviceId);
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidCastException)
        {
            throw new AudioDeviceException(
                $"Microphone could not be opened (0x{e.HResult:X8}).", e.HResult == NativeConstants.AccessDenied, e);
        }
    }

    public void Stop()
    {
        _stream?.Dispose();
        _stream = null;
    }

    public void Dispose() => Stop();

    private sealed class Stream : IDisposable
    {
        private readonly AudioCaptureService _owner;
        private readonly IAudioClient _client;
        private readonly IAudioCaptureClient _captureClient;
        private readonly AutoResetEvent _dataReady;
        private readonly Thread _thread;
        private volatile bool _stopping;
        private volatile bool _disposed;

        public Stream(AudioCaptureService owner, string deviceId)
        {
            _owner = owner;
            _client = Open(deviceId);
            try
            {
                _dataReady = new AutoResetEvent(false);
                _captureClient = Initialize(_client, _dataReady);
                _client.Start();
            }
            catch
            {
                Com.Release(_captureClient);
                Marshal.ReleaseComObject(_client);
                _dataReady?.Dispose();
                throw;
            }

            _thread = new Thread(Run) { IsBackground = true, Name = "EvoMute capture", Priority = ThreadPriority.Highest };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        private static IAudioClient Open(string deviceId)
        {
            var enumerator = Com.CreateEnumerator();
            IMMDevice? device = null;
            try
            {
                device = Com.GetActive(enumerator, deviceId)
                    ?? throw new AudioDeviceException("The microphone is not connected.");
                return Com.Activate<IAudioClient>(device);
            }
            finally
            {
                Com.Release(device);
                Marshal.ReleaseComObject(enumerator);
            }
        }

        private static IAudioCaptureClient Initialize(IAudioClient client, AutoResetEvent dataReady)
        {
            client.Initialize(
                shareMode: 0,
                NativeConstants.StreamFlagsEventCallback
                    | NativeConstants.StreamFlagsAutoConvertPcm
                    | NativeConstants.StreamFlagsSrcDefaultQuality,
                BufferDuration,
                0,
                WaveFormat.MonoFloat(AudioFormat.SampleRate),
                0);
            client.SetEventHandle(dataReady.SafeWaitHandle.DangerousGetHandle());
            return (IAudioCaptureClient)client.GetService(typeof(IAudioCaptureClient).GUID);
        }

        public void Dispose()
        {
            _disposed = true;
            _stopping = true;
            _dataReady.Set();
            if (!_thread.Join(TimeSpan.FromSeconds(2)))
            {
                return; // the driver hangs; releasing its objects now could crash, so they are left to it
            }

            try
            {
                _client.Stop();
            }
            catch (COMException)
            {
                // The device is already gone; there is nothing left to stop.
            }

            Marshal.ReleaseComObject(_captureClient);
            Marshal.ReleaseComObject(_client);
            _dataReady.Dispose();
        }

        private void Run()
        {
            try
            {
                while (!_stopping)
                {
                    // A lost device stops signalling, so the timeout forces a call that reports it.
                    _dataReady.WaitOne(1000);
                    while (!_stopping && _captureClient.GetNextPacketSize() > 0)
                    {
                        if (!ReadPacket())
                        {
                            break;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                if (!_stopping && !_disposed)
                {
                    _owner.Failed?.Invoke(e);
                }
            }
        }

        private unsafe bool ReadPacket()
        {
            var hr = _captureClient.GetBuffer(out var data, out var frames, out var flags, 0, 0);
            if (hr == NativeConstants.AudclntSBufferEmpty)
            {
                return false;
            }

            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }

            float[]? samples = null;
            try
            {
                if (frames == 0 || frames > int.MaxValue)
                {
                    return false;
                }

                samples = new float[frames];
                if ((flags & NativeConstants.BufferFlagsSilent) == 0 && data != IntPtr.Zero)
                {
                    new ReadOnlySpan<float>((void*)data, (int)frames).CopyTo(samples);
                }
            }
            finally
            {
                _captureClient.ReleaseBuffer(frames);
            }

            if (!_stopping && !_disposed && samples is { Length: > 0 })
            {
                _owner.SamplesAvailable?.Invoke(samples);
            }

            return true;
        }
    }
}

using System.Diagnostics;
using System.Runtime.InteropServices;
using EvoMute.Audio.Windows;
using EvoMute.Core;

namespace EvoMute.Bench;

using Com = EvoMute.Audio.Windows.Com; // the Windows SDK has a namespace of the same name

/// <summary>Opens the headset microphone for a while and prints every observable change around it, to find a sign of A2DP and HFP.</summary>
internal static class ProfileProbe
{
    [ComImport, Guid("CD63314F-3FBA-4A1B-812C-EF96358728E7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClock
    {
        ulong GetFrequency();

        [PreserveSig]
        int GetPosition(out ulong position, out ulong qpc);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioRenderClient
    {
        IntPtr GetBuffer(uint frames);

        void ReleaseBuffer(uint frames, uint flags);
    }

    private static readonly Stopwatch Watch = Stopwatch.StartNew();

    private static void Log(string text)
    {
        lock (Watch)
        {
            Console.WriteLine($"{Watch.Elapsed.TotalSeconds,7:F2}  {text}");
        }
    }

    public static void Run(bool playSilence, int openSeconds, int afterSeconds)
    {
        var enumerator = Com.CreateEnumerator();
        using var devices = new AudioDeviceManager();
        var microphone = devices.GetMicrophones().First(m => m.IsBluetooth);
        var output = devices.GetOutputs().First(m => m.IsBluetooth);
        var listener = new Listener();
        enumerator.RegisterEndpointNotificationCallback(listener);
        var stop = false;
        var threads = new List<Thread>
        {
            Watcher("output", () => Properties(enumerator, output.Id)),
            Watcher("mic", () => Properties(enumerator, microphone.Id)),
            Watcher("format", () => Formats(enumerator, output.Id)),
        };
        if (playSilence)
        {
            var player = new Thread(() => PlaySilence(enumerator, output.Id, () => Volatile.Read(ref stop)));
            player.Start();
            threads.Add(player);
        }

        Thread.Sleep(5000);
        using (var capture = new AudioCaptureService())
        {
            var first = true;
            capture.SamplesAvailable += s =>
            {
                if (first)
                {
                    first = false;
                    Log("*** first microphone samples");
                }
            };
            Log("*** opening microphone");
            capture.Start(microphone.Id);
            Log("*** opened");
            Thread.Sleep(openSeconds * 1000);
            Log("*** closing microphone");
        }

        Log("*** closed");
        Thread.Sleep(afterSeconds * 1000);
        Volatile.Write(ref stop, true);
        threads.ForEach(t => t.Join(2000));
        enumerator.UnregisterEndpointNotificationCallback(listener);

        Thread Watcher(string name, Func<Dictionary<string, string>> read)
        {
            var thread = new Thread(() =>
            {
                Dictionary<string, string>? last = null;
                while (!Volatile.Read(ref stop))
                {
                    try
                    {
                        var now = read();
                        foreach (var (key, value) in now)
                        {
                            if (last is null ? name == "format" : !last.TryGetValue(key, out var old) || old != value)
                            {
                                Log($"{name} {key} = {value}");
                            }
                        }

                        last = now;
                    }
                    catch (Exception e)
                    {
                        Log($"{name} failed {e.HResult:X8}");
                    }

                    Thread.Sleep(50);
                }
            });
            thread.Start();
            return thread;
        }
    }

    private static Dictionary<string, string> Formats(IMMDeviceEnumerator enumerator, string id)
    {
        var device = Com.GetActive(enumerator, id)!;
        var client = Com.Activate<IAudioClient>(device);
        var pointer = client.GetMixFormat();
        var format = Marshal.PtrToStructure<WaveFormat>(pointer);
        Marshal.FreeCoTaskMem(pointer);
        var meter = Com.Activate<IAudioMeterInformation>(device);
        var channels = meter.GetMeteringChannelCount();
        Marshal.ReleaseComObject(meter);
        client.GetDevicePeriod(out var period, out var minimum);
        Marshal.ReleaseComObject(client);
        Marshal.ReleaseComObject(device);
        return new() { ["mix"] = $"{format.SamplesPerSec} Hz {format.Channels} ch", ["period"] = $"{period}/{minimum}", ["meter channels"] = channels.ToString() };
    }

    private static Dictionary<string, string> Properties(IMMDeviceEnumerator enumerator, string id)
    {
        var result = new Dictionary<string, string>();
        enumerator.GetDevice(id, out var device);
        var store = device!.OpenPropertyStore(0);
        for (var i = 0; i < store.GetCount(); i++)
        {
            var key = store.GetAt(i);
            if (store.GetValue(key, out var value) < 0)
            {
                continue;
            }

            var text = value.AsString() ?? (value.Type == 65
                ? Convert.ToHexString(Blob(value))
                : value.Type == 72 ? "(guid)" : $"{value.Type}:{value.Value:X}");
            result[$"{key.FormatId}/{key.PropertyId}"] = text;
            _ = PropVariant.PropVariantClear(ref value);
        }

        result["state"] = device.GetState().ToString();
        Marshal.ReleaseComObject(store);
        Marshal.ReleaseComObject(device);
        return result;
    }

    private static byte[] Blob(PropVariant value)
    {
        var bytes = new byte[(int)(value.Value & 0xFFFF)];
        Marshal.Copy(value.Value2, bytes, 0, bytes.Length);
        return bytes;
    }

    /// <summary>A silent stream whose clock shows when the device stops and restarts.</summary>
    private static void PlaySilence(IMMDeviceEnumerator enumerator, string id, Func<bool> stopped)
    {
        try
        {
            var device = Com.GetActive(enumerator, id)!;
            var client = Com.Activate<IAudioClient>(device);
            var format = WaveFormat.MonoFloat(48000);
            client.Initialize(0, NativeConstants.StreamFlagsAutoConvertPcm | NativeConstants.StreamFlagsSrcDefaultQuality, 2_000_000, 0, format, 0);
            var size = client.GetBufferSize();
            var render = (IAudioRenderClient)client.GetService(typeof(IAudioRenderClient).GUID);
            var clock = (IAudioClock)client.GetService(typeof(IAudioClock).GUID);
            var frequency = clock.GetFrequency();
            client.Start();
            Log($"silence stream latency {client.GetStreamLatency() / 10000.0} ms");
            double lastPosition = 0, lastTime = Watch.Elapsed.TotalSeconds, lastLag = 0;
            while (!stopped())
            {
                var free = size - client.GetCurrentPadding();
                if (free > 0)
                {
                    render.GetBuffer(free);
                    render.ReleaseBuffer(free, 2);
                }

                clock.GetPosition(out var p, out _);
                var position = (double)p / frequency;
                var time = Watch.Elapsed.TotalSeconds;
                var advanced = (position - lastPosition) / (time - lastTime);
                if (time > 2 && (advanced < 0.5 || advanced > 1.7))
                {
                    Log($"clock speed {advanced:F2} over {(time - lastTime) * 1000:F0} ms");
                }

                var lag = time - position;
                if (Math.Abs(lag - lastLag) > 0.03)
                {
                    Log($"clock lag {lag * 1000:F0} ms");
                    lastLag = lag;
                }

                (lastPosition, lastTime) = (position, time);
                Thread.Sleep(100);
            }

            client.Stop();
        }
        catch (Exception e)
        {
            Log($"silence stream ended: {e.HResult:X8}");
        }
    }

    private sealed class Listener : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string id, int state) => Log($"EVENT state {id[^9..]} {state}");

        public void OnDeviceAdded(string id) => Log($"EVENT added {id[^9..]}");

        public void OnDeviceRemoved(string id) => Log($"EVENT removed {id[^9..]}");

        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string? id) => Log($"EVENT default {flow} {role} {id?[^9..]}");

        public void OnPropertyValueChanged(string id, PropertyKey key) => Log($"EVENT property {id[^9..]} {key.FormatId}/{key.PropertyId}");
    }
}

using System.Runtime.InteropServices;
using System.Text;
using EvoMute.Core;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("EvoMute.Bench")]

namespace EvoMute.Audio.Windows;

/// <summary>Lists microphones and outputs and reports hot-plug and default device changes.</summary>
public sealed class AudioDeviceManager : IAudioDeviceManager, IDisposable
{
    private readonly Lock _stereoGate = new();
    private readonly IMMDeviceEnumerator _enumerator = Com.CreateEnumerator();
    private readonly NotificationClient _client;
    private readonly HashSet<string> _seenStereo = [];
    private readonly string? _memoryFile;
    private bool _disposed;

    /// <param name="memoryFile">
    /// Remembers which headsets have been stereo, so that call mode is recognised even if the program starts during a call.
    /// </param>
    public AudioDeviceManager(string? memoryFile = null)
    {
        _memoryFile = memoryFile;
        try
        {
            if (memoryFile is not null && File.Exists(memoryFile))
            {
                _seenStereo.UnionWith(File.ReadAllLines(memoryFile));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It is learned again as soon as the headset plays music.
        }

        _client = new NotificationClient(() => DevicesChanged?.Invoke());
        _enumerator.RegisterEndpointNotificationCallback(_client);
    }

    public event Action? DevicesChanged;

    public IReadOnlyList<AudioDeviceInfo> GetMicrophones() => List(DataFlow.Capture);

    public IReadOnlyList<AudioDeviceInfo> GetOutputs() => List(DataFlow.Render);

    public AudioDeviceInfo? ResolveMicrophone(string configuredId)
    {
        var device = configuredId == AppSettings.DefaultDevice
            ? Com.GetDefault(_enumerator, DataFlow.Capture, Role.Console)
            : Com.GetActive(_enumerator, configuredId);
        if (device is null)
        {
            return null;
        }

        try
        {
            return Describe(device, defaultId: null);
        }
        finally
        {
            Marshal.ReleaseComObject(device);
        }
    }

    /// <remarks>
    /// Windows has no documented call for this. The meter of a Bluetooth output has one channel in HFP and two in A2DP,
    /// which was confirmed by measurement; see DECISIONS.md, D14.
    /// </remarks>
    public HeadsetProfile GetHeadsetProfile()
    {
        var result = HeadsetProfile.Unknown;
        IMMDeviceCollection? collection = null;
        try
        {
            collection = _enumerator.EnumAudioEndpoints(DataFlow.Render, NativeConstants.DeviceStateActive);
            var count = collection.GetCount();
            for (var i = 0; i < count && result != HeadsetProfile.Call; i++)
            {
                try
                {
                    var profile = ReadProfile(collection.Item(i));
                    result = profile == HeadsetProfile.Unknown ? result : profile;
                }
                catch (COMException)
                {
                    // One disappearing device must not hide the remaining headsets.
                }
            }
        }
        catch (COMException)
        {
            // A device is just disappearing; the next check sees the new list.
        }
        finally
        {
            Com.Release(collection);
        }

        return result;
    }

    private void Remember(string[] snapshot)
    {
        try
        {
            if (_memoryFile is not null)
            {
                AtomicFile.Write(_memoryFile, Encoding.UTF8.GetBytes(string.Join(Environment.NewLine, snapshot)));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Only the next start is affected.
        }
    }

    private HeadsetProfile ReadProfile(IMMDevice device)
    {
        IPropertyStore? store = null;
        IAudioMeterInformation? meter = null;
        try
        {
            store = device.OpenPropertyStore(0);
            if (!Com.IsBluetooth(store))
            {
                return HeadsetProfile.Unknown;
            }

            meter = Com.Activate<IAudioMeterInformation>(device);
            var id = device.GetId();
            if (meter.GetMeteringChannelCount() > 1)
            {
                string[]? snapshot = null;
                lock (_stereoGate)
                {
                    if (_seenStereo.Add(id))
                    {
                        snapshot = [.. _seenStereo];
                    }
                }

                if (snapshot is not null)
                {
                    Remember(snapshot);
                }

                return HeadsetProfile.Music;
            }

            // An earpiece is always mono. Only a headset that was stereo before can be said to be in call mode.
            lock (_stereoGate)
            {
                return _seenStereo.Contains(id) ? HeadsetProfile.Call : HeadsetProfile.Unknown;
            }
        }
        finally
        {
            Com.Release(meter);
            Com.Release(store);
            Com.Release(device);
        }
    }

    public IReadOnlyCollection<MicrophoneUser> GetMicrophoneUsers()
    {
        var users = new HashSet<MicrophoneUser>();
        IMMDeviceCollection? collection = null;
        try
        {
            collection = _enumerator.EnumAudioEndpoints(DataFlow.Capture, NativeConstants.DeviceStateActive);
            var count = collection.GetCount();
            for (var i = 0; i < count; i++)
            {
                try
                {
                    AddActiveUsers(collection.Item(i), users);
                }
                catch (COMException)
                {
                    // One disappearing device must not hide active calls on another microphone.
                }
            }
        }
        catch (COMException)
        {
            // A device is just disappearing; the next check sees the new list.
        }
        finally
        {
            Com.Release(collection);
        }

        return users;
    }

    /// <summary>Gives measuring tools an endpoint interface that the application itself does not need.</summary>
    internal static object ActivateForDiagnostics(string deviceId, Guid interfaceId)
    {
        var enumerator = Com.CreateEnumerator();
        IMMDevice? device = null;
        try
        {
            device = Com.GetActive(enumerator, deviceId)!;
            return device.Activate(interfaceId, NativeConstants.ClsCtxLocal, 0);
        }
        finally
        {
            Com.Release(device);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    private static string NameOf(int processId)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return $"process {processId}";
        }
    }

    private static bool IsBluetooth(IMMDevice device)
    {
        var store = device.OpenPropertyStore(0);
        try
        {
            return Com.IsBluetooth(store);
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    private static void AddActiveUsers(IMMDevice device, HashSet<MicrophoneUser> users)
    {
        const int Active = 1;
        IAudioSessionManager2? manager = null;
        IAudioSessionEnumerator? sessions = null;
        bool? bluetooth = null;
        string? deviceId = null;
        try
        {
            manager = Com.Activate<IAudioSessionManager2>(device);
            sessions = manager.GetSessionEnumerator();
            var count = sessions.GetCount();
            for (var i = 0; i < count; i++)
            {
                IAudioSessionControl2? session = null;
                try
                {
                    session = sessions.GetSession(i);
                    if (session.GetState() == Active
                        && session.GetProcessId(out var processId) >= 0
                        && processId != Environment.ProcessId)
                    {
                        bluetooth ??= IsBluetooth(device);
                        deviceId ??= device.GetId();
                        users.Add(new MicrophoneUser(NameOf(processId), bluetooth.Value, deviceId));
                    }
                }
                catch (COMException)
                {
                    // One disappearing session must not hide other recording applications.
                }
                finally
                {
                    Com.Release(session);
                }
            }
        }
        finally
        {
            Com.Release(sessions);
            Com.Release(manager);
            Com.Release(device);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _enumerator.UnregisterEndpointNotificationCallback(_client);
        }
        catch (COMException)
        {
            // Audio service may already be shutting down.
        }
        finally
        {
            Marshal.ReleaseComObject(_enumerator);
        }
    }

    private List<AudioDeviceInfo> List(DataFlow flow)
    {
        string? defaultId = null;
        if (Com.GetDefault(_enumerator, flow, Role.Console) is { } defaultDevice)
        {
            try
            {
                defaultId = defaultDevice.GetId();
            }
            finally
            {
                Marshal.ReleaseComObject(defaultDevice);
            }
        }

        var result = new List<AudioDeviceInfo>();
        var collection = _enumerator.EnumAudioEndpoints(flow, NativeConstants.DeviceStateActive);
        try
        {
            var count = collection.GetCount();
            for (var i = 0; i < count; i++)
            {
                IMMDevice? device = null;
                try
                {
                    device = collection.Item(i);
                    result.Add(Describe(device, defaultId));
                }
                catch (COMException)
                {
                    // Device disappeared mid-enumeration.
                }
                finally
                {
                    Com.Release(device);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(collection);
        }

        return result;
    }

    private static AudioDeviceInfo Describe(IMMDevice device, string? defaultId)
    {
        var id = device.GetId();
        var store = device.OpenPropertyStore(0);
        try
        {
            return new AudioDeviceInfo(
                id,
                Com.Read(store, PropertyKey.FriendlyName) ?? id,
                Com.IsBluetooth(store),
                id == defaultId,
                Com.IsLoudspeaker(store));
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    private sealed class NotificationClient(Action changed) : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string id, int state) => changed();

        public void OnDeviceAdded(string id) => changed();

        public void OnDeviceRemoved(string id) => changed();

        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string? id) => changed();

        public void OnPropertyValueChanged(string id, PropertyKey key)
        {
            // Names and formats do not affect which device is in use.
        }
    }
}

internal static class Com
{
    /// <summary>Marks our own volume changes for other listeners.</summary>
    public static readonly Guid EventContext = new("6f0d6a0e-3b7e-4f0e-9d0a-5b1c1f0c7a11");

    public static IMMDeviceEnumerator CreateEnumerator() => (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();

    public static IMMDevice? GetDefault(IMMDeviceEnumerator enumerator, DataFlow flow, Role role) =>
        enumerator.GetDefaultAudioEndpoint(flow, role, out var device) >= 0 ? device : null;

    public static IMMDevice? GetActive(IMMDeviceEnumerator enumerator, string id)
    {
        if (enumerator.GetDevice(id, out var device) < 0 || device is null)
        {
            return null;
        }

        try
        {
            if (device.GetState() == NativeConstants.DeviceStateActive)
            {
                return device;
            }
        }
        catch
        {
            Marshal.ReleaseComObject(device);
            throw;
        }

        Marshal.ReleaseComObject(device);
        return null;
    }

    public static bool IsBluetooth(IPropertyStore store) =>
        Read(store, PropertyKey.EnumeratorName)?.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) == true;

    public static bool IsLoudspeaker(IPropertyStore store)
    {
        const int VtUi4 = 19;
        const int Speakers = 1, Spdif = 8, Display = 9;
        if (store.GetValue(PropertyKey.FormFactor, out var value) < 0)
        {
            return false;
        }

        try
        {
            return value.Type == VtUi4 && (int)value.Value is Speakers or Spdif or Display;
        }
        finally
        {
            _ = PropVariant.PropVariantClear(ref value);
        }
    }

    public static string? Read(IPropertyStore store, PropertyKey key)
    {
        if (store.GetValue(key, out var value) < 0)
        {
            return null;
        }

        try
        {
            return value.AsString();
        }
        finally
        {
            _ = PropVariant.PropVariantClear(ref value);
        }
    }

    public static void Release(object? instance)
    {
        if (instance is not null)
        {
            Marshal.ReleaseComObject(instance);
        }
    }

    public static T Activate<T>(IMMDevice device) => (T)device.Activate(typeof(T).GUID, NativeConstants.ClsCtxLocal, 0);
}

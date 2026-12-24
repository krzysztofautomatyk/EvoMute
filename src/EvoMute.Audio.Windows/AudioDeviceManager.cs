using System.Runtime.InteropServices;
using EvoMute.Core;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("EvoMute.Bench")]

namespace EvoMute.Audio.Windows;

/// <summary>Lists microphones and outputs and reports hot-plug and default device changes.</summary>
public sealed class AudioDeviceManager : IAudioDeviceManager, IDisposable
{
    private readonly IMMDeviceEnumerator _enumerator = Com.CreateEnumerator();
    private readonly NotificationClient _client;
    private readonly HashSet<string> _seenStereo = [];
    private readonly string? _memoryFile;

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
        var collection = _enumerator.EnumAudioEndpoints(DataFlow.Render, NativeConstants.DeviceStateActive);
        try
        {
            for (var i = 0; i < collection.GetCount() && result != HeadsetProfile.Call; i++)
            {
                var profile = ReadProfile(collection.Item(i));
                result = profile == HeadsetProfile.Unknown ? result : profile;
            }
        }
        catch (COMException)
        {
            // A device is just disappearing; the next check sees the new list.
        }
        finally
        {
            Marshal.ReleaseComObject(collection);
        }

        return result;
    }

    private void Remember()
    {
        try
        {
            if (_memoryFile is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_memoryFile)!);
                File.WriteAllLines(_memoryFile, _seenStereo);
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
                if (_seenStereo.Add(id))
                {
                    Remember();
                }

                return HeadsetProfile.Music;
            }

            // An earpiece is always mono. Only a headset that was stereo before can be said to be in call mode.
            return _seenStereo.Contains(id) ? HeadsetProfile.Call : HeadsetProfile.Unknown;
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
        var collection = _enumerator.EnumAudioEndpoints(DataFlow.Capture, NativeConstants.DeviceStateActive);
        try
        {
            for (var i = 0; i < collection.GetCount(); i++)
            {
                AddActiveUsers(collection.Item(i), users);
            }
        }
        catch (COMException)
        {
            // A device is just disappearing; the next check sees the new list.
        }
        finally
        {
            Marshal.ReleaseComObject(collection);
        }

        return users;
    }

    /// <summary>Gives measuring tools an endpoint interface that the application itself does not need.</summary>
    internal static object ActivateForDiagnostics(string deviceId, Guid interfaceId) =>
        Com.GetActive(Com.CreateEnumerator(), deviceId)!.Activate(interfaceId, NativeConstants.ClsCtxAll, 0);

    private static string NameOf(int processId)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return $"process {processId}";
        }
    }

    private static bool IsBluetooth(IMMDevice device)
    {
        var store = device.OpenPropertyStore(0);
        var result = Com.IsBluetooth(store);
        Marshal.ReleaseComObject(store);
        return result;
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
            for (var i = 0; i < sessions.GetCount(); i++)
            {
                var session = sessions.GetSession(i);
                if (session.GetState() == Active
                    && session.GetProcessId(out var processId) >= 0
                    && processId != Environment.ProcessId)
                {
                    bluetooth ??= IsBluetooth(device);
                    deviceId ??= device.GetId();
                    users.Add(new MicrophoneUser(NameOf(processId), bluetooth.Value, deviceId));
                }

                Marshal.ReleaseComObject(session);
            }
        }
        finally
        {
            Com.Release(sessions);
            Com.Release(manager);
            Com.Release(device);
        }
    }

    public void Dispose() => _enumerator.UnregisterEndpointNotificationCallback(_client);

    private List<AudioDeviceInfo> List(DataFlow flow)
    {
        string? defaultId = null;
        if (Com.GetDefault(_enumerator, flow, Role.Console) is { } defaultDevice)
        {
            defaultId = defaultDevice.GetId();
            Marshal.ReleaseComObject(defaultDevice);
        }

        var result = new List<AudioDeviceInfo>();
        var collection = _enumerator.EnumAudioEndpoints(flow, NativeConstants.DeviceStateActive);
        for (var i = 0; i < collection.GetCount(); i++)
        {
            var device = collection.Item(i);
            result.Add(Describe(device, defaultId));
            Marshal.ReleaseComObject(device);
        }

        Marshal.ReleaseComObject(collection);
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

        if (device.GetState() == NativeConstants.DeviceStateActive)
        {
            return device;
        }

        Marshal.ReleaseComObject(device);
        return null;
    }

    public static bool IsBluetooth(IPropertyStore store) =>
        Read(store, PropertyKey.EnumeratorName)?.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) == true;

    public static bool IsLoudspeaker(IPropertyStore store)
    {
        const int Speakers = 1, Spdif = 8, Display = 9;
        if (store.GetValue(PropertyKey.FormFactor, out var value) < 0)
        {
            return false;
        }

        var form = (int)value.Value;
        _ = PropVariant.PropVariantClear(ref value);
        return form is Speakers or Spdif or Display;
    }

    public static string? Read(IPropertyStore store, PropertyKey key)
    {
        if (store.GetValue(key, out var value) < 0)
        {
            return null;
        }

        var text = value.AsString();
        _ = PropVariant.PropVariantClear(ref value);
        return text;
    }

    public static void Release(object? instance)
    {
        if (instance is not null)
        {
            Marshal.ReleaseComObject(instance);
        }
    }

    public static T Activate<T>(IMMDevice device) => (T)device.Activate(typeof(T).GUID, NativeConstants.ClsCtxAll, 0);
}

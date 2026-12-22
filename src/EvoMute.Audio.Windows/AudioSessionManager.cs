using System.Diagnostics;
using System.Runtime.InteropServices;
using EvoMute.Core;

namespace EvoMute.Audio.Windows;

/// <summary>Access to the volume of output endpoints and of the application sessions on them.</summary>
public sealed class AudioSessionManager : IAudioOutputs, IDisposable
{
    private readonly Lock _gate = new();
    private readonly IMMDeviceEnumerator _enumerator = Com.CreateEnumerator();
    private readonly Dictionary<string, IAudioSessionManager2> _managers = [];
    private readonly SessionNotification _notification;

    public AudioSessionManager() => _notification = new SessionNotification(() => SessionCreated?.Invoke());

    public event Action? SessionCreated;

    public IReadOnlyList<IAudioEndpoint> OpenTargets(string configuredId)
    {
        if (configuredId != AppSettings.DefaultDevice)
        {
            return OpenEndpoint(configuredId) is { } single ? [single] : [];
        }

        // Headsets often expose a separate "communications" output next to the music one.
        var result = new List<IAudioEndpoint>();
        foreach (var role in (ReadOnlySpan<Role>)[Role.Multimedia, Role.Console, Role.Communications])
        {
            if (Com.GetDefault(_enumerator, DataFlow.Render, role) is not { } device)
            {
                continue;
            }

            if (result.Exists(e => e.Id == device.GetId()))
            {
                Marshal.ReleaseComObject(device);
                continue;
            }

            result.Add(new Endpoint(device));
        }

        return result;
    }

    public IAudioEndpoint? OpenEndpoint(string id) =>
        Com.GetActive(_enumerator, id) is { } device ? new Endpoint(device) : null;

    public IReadOnlyList<IAudioSession> OpenSessions(string endpointId)
    {
        try
        {
            return ReadSessions(endpointId);
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            // The device was removed and returned since the last call, which leaves a dead manager behind.
            lock (_gate)
            {
                _managers.Remove(endpointId);
            }

            return ReadSessions(endpointId);
        }
    }

    private List<IAudioSession> ReadSessions(string endpointId)
    {
        lock (_gate)
        {
            if (Com.GetActive(_enumerator, endpointId) is not { } device)
            {
                _managers.Remove(endpointId); // a returning device needs a fresh registration
                return [];
            }

            if (!_managers.TryGetValue(endpointId, out var manager))
            {
                manager = Com.Activate<IAudioSessionManager2>(device);
                manager.RegisterSessionNotification(_notification);
                _managers.Add(endpointId, manager);
            }

            Marshal.ReleaseComObject(device);
            var sessions = new List<IAudioSession>();
            var enumerator = manager.GetSessionEnumerator();
            try
            {
                for (var i = 0; i < enumerator.GetCount(); i++)
                {
                    var control = enumerator.GetSession(i);
                    if (Session.TryCreate(control) is { } session)
                    {
                        sessions.Add(session);
                    }
                    else
                    {
                        Marshal.ReleaseComObject(control);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(enumerator);
            }

            return sessions;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var manager in _managers.Values)
            {
                try
                {
                    manager.UnregisterSessionNotification(_notification);
                }
                catch (COMException)
                {
                    // The device was removed together with its registration.
                }
            }

            _managers.Clear();
        }
    }

    private sealed class SessionNotification(Action created) : IAudioSessionNotification
    {
        public void OnSessionCreated(IntPtr session) => created();
    }

    private sealed class Endpoint : IAudioEndpoint
    {
        private readonly IAudioEndpointVolume _volume;

        public Endpoint(IMMDevice device)
        {
            Id = device.GetId();
            var store = device.OpenPropertyStore(0);
            CanFade = !Com.IsBluetooth(store);
            Marshal.ReleaseComObject(store);
            _volume = Com.Activate<IAudioEndpointVolume>(device);
            Marshal.ReleaseComObject(device);
        }

        public string Id { get; }

        public bool CanFade { get; }

        public float Volume
        {
            get => _volume.GetMasterVolumeLevelScalar();
            set => _volume.SetMasterVolumeLevelScalar(Math.Clamp(value, 0, 1), Com.EventContext);
        }

        public bool Muted
        {
            get => _volume.GetMute();
            set => Marshal.ThrowExceptionForHR(_volume.SetMute(value, Com.EventContext));
        }

        public void Dispose() => Marshal.ReleaseComObject(_volume);
    }

    private sealed class Session : IAudioSession
    {
        private readonly IAudioSessionControl2 _control;

        private Session(IAudioSessionControl2 control, string application)
        {
            _control = control;
            Application = application;
            InstanceId = control.GetSessionInstanceIdentifier();
            PersistentId = control.GetSessionIdentifier();
        }

        public string InstanceId { get; }

        public string PersistentId { get; }

        public string Application { get; }

        public bool Muted
        {
            get => ((ISimpleAudioVolume)_control).GetMute();
            set => Marshal.ThrowExceptionForHR(((ISimpleAudioVolume)_control).SetMute(value, Com.EventContext));
        }

        public float Volume
        {
            get => ((ISimpleAudioVolume)_control).GetMasterVolume();
            set => ((ISimpleAudioVolume)_control).SetMasterVolume(Math.Clamp(value, 0, 1), Com.EventContext);
        }

        /// <summary>Returns null for sessions whose process has already ended.</summary>
        public static Session? TryCreate(IAudioSessionControl2 control)
        {
            const int Expired = 2;
            if (control.GetState() == Expired)
            {
                return null;
            }

            if (control.IsSystemSoundsSession() == 0)
            {
                return new Session(control, KnownApplications.SystemSounds);
            }

            // Success codes above zero mean a session shared by several processes; the id is still valid.
            if (control.GetProcessId(out var processId) < 0)
            {
                return null;
            }

            try
            {
                using var process = Process.GetProcessById(processId);
                return new Session(control, process.ProcessName);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException)
            {
                return null;
            }
        }

        public void Dispose() => Marshal.ReleaseComObject(_control);
    }
}

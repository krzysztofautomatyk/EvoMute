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
    private bool _disposed;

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
        try
        {
            foreach (var role in (ReadOnlySpan<Role>)[Role.Multimedia, Role.Console, Role.Communications])
            {
                if (Com.GetDefault(_enumerator, DataFlow.Render, role) is not { } device)
                {
                    continue;
                }

                string id;
                try
                {
                    id = device.GetId();
                }
                catch
                {
                    Marshal.ReleaseComObject(device);
                    throw;
                }

                if (result.Exists(e => e.Id == id))
                {
                    Marshal.ReleaseComObject(device);
                    continue;
                }

                result.Add(new Endpoint(device));
            }

            return result;
        }
        catch
        {
            foreach (var endpoint in result)
            {
                endpoint.Dispose();
            }

            throw;
        }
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
            ReleaseManager(endpointId);
            return ReadSessions(endpointId);
        }
    }

    private IAudioSessionManager2? GetOrCreateManager(string endpointId)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return null;
            }

            if (_managers.TryGetValue(endpointId, out var existing))
            {
                return existing;
            }
        }

        var device = Com.GetActive(_enumerator, endpointId);
        if (device is null)
        {
            ReleaseManager(endpointId); // a returning device needs a fresh registration
            return null;
        }

        IAudioSessionManager2? created = null;
        try
        {
            created = Com.Activate<IAudioSessionManager2>(device);
            created.RegisterSessionNotification(_notification);
        }
        catch
        {
            Com.Release(created);
            throw;
        }
        finally
        {
            Marshal.ReleaseComObject(device);
        }

        IAudioSessionManager2? winner;
        bool won;
        lock (_gate)
        {
            won = !_disposed && _managers.TryAdd(endpointId, created);
            winner = won ? created : (_managers.TryGetValue(endpointId, out var existing) ? existing : null);
        }

        if (!won)
        {
            UnregisterAndRelease(created);
        }

        return winner;
    }

    private void ReleaseManager(string endpointId)
    {
        IAudioSessionManager2? manager;
        lock (_gate)
        {
            if (!_managers.Remove(endpointId, out manager))
            {
                return;
            }
        }

        UnregisterAndRelease(manager);
    }

    private void UnregisterAndRelease(IAudioSessionManager2 manager)
    {
        try
        {
            manager.UnregisterSessionNotification(_notification);
        }
        catch (COMException)
        {
            // The device was removed together with its registration.
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }
    }

    private List<IAudioSession> ReadSessions(string endpointId)
    {
        if (Com.GetActive(_enumerator, endpointId) is not { } device)
        {
            ReleaseManager(endpointId); // a returning device needs a fresh registration
            return [];
        }

        Marshal.ReleaseComObject(device);
        var manager = GetOrCreateManager(endpointId);
        if (manager is null)
        {
            return [];
        }

        var sessions = new List<IAudioSession>();
        IAudioSessionEnumerator? enumerator = null;
        try
        {
            enumerator = manager.GetSessionEnumerator();
            var count = enumerator.GetCount();
            for (var i = 0; i < count; i++)
            {
                IAudioSessionControl2? control = null;
                try
                {
                    control = enumerator.GetSession(i);
                    if (Session.TryCreate(control) is { } session)
                    {
                        sessions.Add(session);
                        control = null; // owned by Session
                    }
                }
                catch (Exception e) when (e is COMException or InvalidCastException)
                {
                    // One disappearing session must not abort the rest.
                }
                finally
                {
                    Com.Release(control);
                }
            }

            return sessions;
        }
        catch
        {
            foreach (var session in sessions)
            {
                session.Dispose();
            }

            throw;
        }
        finally
        {
            Com.Release(enumerator);
        }
    }

    public void Dispose()
    {
        List<IAudioSessionManager2> toRelease;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            toRelease = [.. _managers.Values];
            _managers.Clear();
        }

        foreach (var manager in toRelease)
        {
            UnregisterAndRelease(manager);
        }

        Marshal.ReleaseComObject(_enumerator);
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
            IPropertyStore? store = null;
            try
            {
                Id = device.GetId();
                store = device.OpenPropertyStore(0);
                CanFade = !Com.IsBluetooth(store);
                _volume = Com.Activate<IAudioEndpointVolume>(device);
            }
            finally
            {
                Com.Release(store);
                Marshal.ReleaseComObject(device);
            }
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
        private readonly ISimpleAudioVolume _volume;

        private Session(IAudioSessionControl2 control, string application)
        {
            _control = control;
            _volume = (ISimpleAudioVolume)control;
            Application = application;
            InstanceId = control.GetSessionInstanceIdentifier();
            PersistentId = control.GetSessionIdentifier();
        }

        public string InstanceId { get; }

        public string PersistentId { get; }

        public string Application { get; }

        public bool Muted
        {
            get => _volume.GetMute();
            set => Marshal.ThrowExceptionForHR(_volume.SetMute(value, Com.EventContext));
        }

        public float Volume
        {
            get => _volume.GetMasterVolume();
            set => _volume.SetMasterVolume(Math.Clamp(value, 0, 1), Com.EventContext);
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
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return null;
            }
        }

        public void Dispose() => Marshal.ReleaseComObject(_control);
    }
}

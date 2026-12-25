using System.Runtime.InteropServices;

namespace EvoMute.Audio.Windows;

// Declarations follow mmdeviceapi.h, audioclient.h, audiopolicy.h and endpointvolume.h.
// Method order is the vtable order and must not be changed. Unused trailing methods are omitted.

internal enum DataFlow { Render, Capture, All }

internal enum Role { Console, Multimedia, Communications }

internal static class NativeConstants
{
    public const int DeviceStateActive = 1;
    public const int ClsCtxLocal = 5; // CLSCTX_INPROC_SERVER | CLSCTX_LOCAL_SERVER
    public const int AccessDenied = unchecked((int)0x80070005);
    public const int AudclntSBufferEmpty = 0x08890001;
    public const uint StreamFlagsEventCallback = 0x00040000;
    public const uint StreamFlagsAutoConvertPcm = 0x80000000;
    public const uint StreamFlagsSrcDefaultQuality = 0x08000000;
    public const uint BufferFlagsDataDiscontinuity = 1;
    public const uint BufferFlagsSilent = 2;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey(Guid formatId, int propertyId)
{
    public Guid FormatId = formatId;
    public int PropertyId = propertyId;

    public static PropertyKey FriendlyName => new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);

    public static PropertyKey FormFactor => new(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);

    public static PropertyKey EnumeratorName => new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropVariant
{
    public ushort Type;
    public ushort Reserved1;
    public ushort Reserved2;
    public ushort Reserved3;
    public IntPtr Value;
    public IntPtr Value2;

    public readonly string? AsString() => Type == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(Value) : null;

    [DllImport("ole32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern int PropVariantClear(ref PropVariant value);
}

[StructLayout(LayoutKind.Sequential, Pack = 2)]
internal struct WaveFormat
{
    public ushort FormatTag;
    public ushort Channels;
    public uint SamplesPerSec;
    public uint AvgBytesPerSec;
    public ushort BlockAlign;
    public ushort BitsPerSample;
    public ushort ExtraSize;

    public static WaveFormat MonoFloat(int rate) => new()
    {
        FormatTag = 3, // WAVE_FORMAT_IEEE_FLOAT
        Channels = 1,
        SamplesPerSec = (uint)rate,
        AvgBytesPerSec = (uint)rate * 4,
        BlockAlign = 4,
        BitsPerSample = 32,
    };
}

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumeratorClass;

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    IMMDeviceCollection EnumAudioEndpoints(DataFlow flow, int stateMask);

    [PreserveSig]
    int GetDefaultAudioEndpoint(DataFlow flow, Role role, out IMMDevice? device);

    [PreserveSig]
    int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice? device);

    void RegisterEndpointNotificationCallback(IMMNotificationClient client);

    void UnregisterEndpointNotificationCallback(IMMNotificationClient client);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceCollection
{
    int GetCount();

    IMMDevice Item(int index);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object Activate(in Guid interfaceId, int context, IntPtr parameters);

    IPropertyStore OpenPropertyStore(int access);

    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetId();

    int GetState();
}

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore
{
    int GetCount();

    PropertyKey GetAt(int index);

    [PreserveSig]
    int GetValue(in PropertyKey key, out PropVariant value);
}

[ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMNotificationClient
{
    void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);

    void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);

    void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);

    void OnDefaultDeviceChanged(DataFlow flow, Role role, [MarshalAs(UnmanagedType.LPWStr)] string? id);

    void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
}

[ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioClient
{
    void Initialize(int shareMode, uint flags, long bufferDuration, long periodicity, in WaveFormat format, IntPtr sessionId);

    uint GetBufferSize();

    long GetStreamLatency();

    uint GetCurrentPadding();

    void IsFormatSupported(int shareMode, IntPtr format, IntPtr closest);

    IntPtr GetMixFormat();

    void GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);

    void Start();

    void Stop();

    void Reset();

    void SetEventHandle(IntPtr handle);

    [return: MarshalAs(UnmanagedType.IUnknown)]
    object GetService(in Guid interfaceId);
}

[ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioCaptureClient
{
    [PreserveSig]
    int GetBuffer(out IntPtr data, out uint frames, out uint flags, IntPtr devicePosition, IntPtr qpcPosition);

    void ReleaseBuffer(uint frames);

    uint GetNextPacketSize();
}

[ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioMeterInformation
{
    float GetPeakValue();

    int GetMeteringChannelCount();
}

[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolume
{
    void RegisterControlChangeNotify(IntPtr callback);

    void UnregisterControlChangeNotify(IntPtr callback);

    uint GetChannelCount();

    void SetMasterVolumeLevel(float decibels, in Guid context);

    void SetMasterVolumeLevelScalar(float level, in Guid context);

    float GetMasterVolumeLevel();

    float GetMasterVolumeLevelScalar();

    void SetChannelVolumeLevel(uint channel, float decibels, in Guid context);

    void SetChannelVolumeLevelScalar(uint channel, float level, in Guid context);

    float GetChannelVolumeLevel(uint channel);

    float GetChannelVolumeLevelScalar(uint channel);

    [PreserveSig]
    int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, in Guid context);

    [return: MarshalAs(UnmanagedType.Bool)]
    bool GetMute();
}

[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionManager2
{
    void GetAudioSessionControl(IntPtr sessionId, uint flags, out IntPtr control);

    void GetSimpleAudioVolume(IntPtr sessionId, uint flags, out IntPtr volume);

    IAudioSessionEnumerator GetSessionEnumerator();

    void RegisterSessionNotification(IAudioSessionNotification notification);

    void UnregisterSessionNotification(IAudioSessionNotification notification);
}

[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionEnumerator
{
    int GetCount();

    IAudioSessionControl2 GetSession(int index);
}

[ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionNotification
{
    void OnSessionCreated(IntPtr session);
}

[ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionControl2
{
    int GetState();

    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetDisplayName();

    void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, in Guid context);

    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetIconPath();

    void SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, in Guid context);

    Guid GetGroupingParam();

    void SetGroupingParam(in Guid group, in Guid context);

    void RegisterAudioSessionNotification(IntPtr events);

    void UnregisterAudioSessionNotification(IntPtr events);

    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetSessionIdentifier();

    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetSessionInstanceIdentifier();

    [PreserveSig]
    int GetProcessId(out int processId);

    /// <summary>S_OK for the system sounds session, S_FALSE otherwise.</summary>
    [PreserveSig]
    int IsSystemSoundsSession();
}

[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISimpleAudioVolume
{
    void SetMasterVolume(float level, in Guid context);

    float GetMasterVolume();

    [PreserveSig]
    int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, in Guid context);

    [return: MarshalAs(UnmanagedType.Bool)]
    bool GetMute();
}

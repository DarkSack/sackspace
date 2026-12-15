using System.Runtime.InteropServices;

namespace SackSpace.Interop;

/// <summary>
/// The default playback device's volume and mute, the list of outputs and switching between
/// them (Core Audio). Switching uses IPolicyConfig, which Windows does not document but its own
/// sound settings use; if it fails, the widget says so and nothing else changes.
/// </summary>
public static class CoreAudio
{
    public sealed record Output(string Id, string Name, bool IsDefault);

    private const int Render = 0, Multimedia = 1, Console = 0, Communications = 2, Active = 1, ClsctxAll = 23;

    private static IMMDeviceEnumerator Enumerator() => (IMMDeviceEnumerator)new MMDeviceEnumerator();

    /// <summary>Volume 0–1 and mute of the default output, or null when there is none.</summary>
    public static (float Volume, bool Muted, string Name)? Read()
    {
        try
        {
            var device = Default();
            if (device is null) return null;
            var v = Volume(device);
            Check(v.GetMasterVolumeLevelScalar(out var level));
            Check(v.GetMute(out var muted));
            return (level, muted, Name(device));
        }
        catch (COMException) { return null; }
    }

    public static void SetVolume(float level)
    {
        if (Default() is not { } d) return;
        var ctx = Guid.Empty;
        Volume(d).SetMasterVolumeLevelScalar(Math.Clamp(level, 0, 1), ref ctx);
    }

    public static void SetMute(bool mute)
    {
        if (Default() is not { } d) return;
        var ctx = Guid.Empty;
        Volume(d).SetMute(mute, ref ctx);
    }

    public static IReadOnlyList<Output> Outputs()
    {
        try
        {
            var e = Enumerator();
            var defaultId = Default() is { } d && d.GetId(out var id) == 0 ? id : "";
            Check(e.EnumAudioEndpoints(Render, Active, out var list));
            Check(list.GetCount(out var count));
            var outputs = new List<Output>();
            for (uint i = 0; i < count; i++)
            {
                if (list.Item(i, out var device) != 0 || device.GetId(out var deviceId) != 0) continue;
                outputs.Add(new Output(deviceId, Name(device), deviceId == defaultId));
            }
            return outputs;
        }
        catch (COMException) { return []; }
    }

    /// <summary>Makes it the default output for everything (console, multimedia and communications).</summary>
    public static bool SetDefault(string id)
    {
        try
        {
            var policy = (IPolicyConfig)new PolicyConfigClient();
            return policy.SetDefaultEndpoint(id, Console) == 0
                & policy.SetDefaultEndpoint(id, Multimedia) == 0
                & policy.SetDefaultEndpoint(id, Communications) == 0;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { return false; }
    }

    private static IMMDevice? Default() =>
        Enumerator().GetDefaultAudioEndpoint(Render, Multimedia, out var device) == 0 ? device : null;

    private static IAudioEndpointVolume Volume(IMMDevice device)
    {
        var iid = typeof(IAudioEndpointVolume).GUID;
        Check(device.Activate(ref iid, ClsctxAll, IntPtr.Zero, out var o));
        return (IAudioEndpointVolume)o;
    }

    private static string Name(IMMDevice device)
    {
        if (device.OpenPropertyStore(0, out var store) != 0) return "";
        var key = new PropertyKey { Fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 14 }; // PKEY_Device_FriendlyName
        if (store.GetValue(ref key, out var value) != 0) return "";
        try { return value.Vt == 31 ? Marshal.PtrToStringUni(value.Pointer) ?? "" : ""; } // VT_LPWSTR
        finally { PropVariantClear(ref value); }
    }

    private static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant pvar);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Fmtid; public int Pid; }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort Vt;
        [FieldOffset(8)] public IntPtr Pointer;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClient;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(string id, IntPtr format);
        [PreserveSig] int GetDeviceFormat(string id, int defaultFormat, IntPtr format);
        [PreserveSig] int ResetDeviceFormat(string id);
        [PreserveSig] int SetDeviceFormat(string id, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod(string id, int defaultPeriod, IntPtr defaultPeriodOut, IntPtr minimumPeriod);
        [PreserveSig] int SetProcessingPeriod(string id, IntPtr period);
        [PreserveSig] int GetShareMode(string id, IntPtr mode);
        [PreserveSig] int SetShareMode(string id, IntPtr mode);
        [PreserveSig] int GetPropertyValue(string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue(string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility(string id, int visible);
    }
}

/// <summary>GetSystemPowerStatus: the battery, if there is one.</summary>
public static class Power
{
    public readonly record struct Status(bool HasBattery, int? Percent, bool Charging, bool PluggedIn, int? SecondsLeft);

    public static Status Read()
    {
        if (!GetSystemPowerStatus(out var s)) return new Status(false, null, false, false, null);
        var none = (s.BatteryFlag & 128) != 0 || s.BatteryFlag == 255 && s.BatteryLifePercent == 255;
        return new Status(!none,
            s.BatteryLifePercent <= 100 ? s.BatteryLifePercent : null,
            (s.BatteryFlag & 8) != 0,
            s.ACLineStatus == 1,
            s.BatteryLifeTime >= 0 ? s.BatteryLifeTime : null);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
}

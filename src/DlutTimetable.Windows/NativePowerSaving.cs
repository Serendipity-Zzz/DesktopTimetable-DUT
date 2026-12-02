using System.Runtime.InteropServices;

namespace DlutTimetable.Windows;

// Event-driven battery-saver state. Reading failures preserve the last known
// state; running on battery alone is not evidence that battery saver is enabled.
internal sealed class NativePowerSaving : IDisposable
{
    internal static readonly Guid Setting = new("E00958C0-C213-4ACE-AC77-FECCED2EEEA5");
    internal static readonly Guid EnergySaverSetting = new("550E8400-E29B-41D4-A716-446655440000");
    private readonly Func<bool?> read;
    private nint registration;
    private nint energySaverRegistration;
    private bool batterySaverEnabled,energySaverEnabled;
    private bool disposed;
    public bool Enabled => batterySaverEnabled || energySaverEnabled;
    public bool Registered => registration != 0 || energySaverRegistration != 0;

    public NativePowerSaving(Func<bool?>? read = null)
    {
        this.read = read ?? ReadSystemState;
        Refresh();
    }

    public void Register(nint window)
    {
        if (disposed || Registered) return;
        var setting = Setting;
        registration = RegisterPowerSettingNotification(window, ref setting, 0);
        var energySaver = EnergySaverSetting;
        energySaverRegistration = RegisterPowerSettingNotification(window, ref energySaver, 0);
        Refresh();
    }

    private bool Refresh() => Apply(read(),ref batterySaverEnabled);
    private bool Apply(bool? enabled,ref bool source)
    {
        if(enabled is not { } value)return false;
        var before=Enabled;
        source=value;
        return Enabled!=before;
    }

    public bool Observe(int message, nint code, nint data)
    {
        if (disposed || message != 0x218) return false;
        return (int)code switch
        {
            0x8013 => ObserveSetting(data), // PBT_POWERSETTINGCHANGE
            0xA or 6 or 7 or 0x12 => Refresh(), // Power status or resume
            _ => false
        };
    }

    private bool ObserveSetting(nint data)
    {
        var enabled=ParseSetting(data);
        if(enabled is null)return false;
        return Marshal.PtrToStructure<Guid>(data)==EnergySaverSetting
            ?Apply(enabled,ref energySaverEnabled):Apply(enabled,ref batterySaverEnabled);
    }

    internal static bool? ParseSetting(nint data)
    {
        // POWERBROADCAST_SETTING: GUID, DWORD length, DWORD saver state.
        if(data==0 || Marshal.ReadInt32(data,16)!=4)return null;
        var setting=Marshal.PtrToStructure<Guid>(data);
        if(setting!=Setting && setting!=EnergySaverSetting)return null;
        return Marshal.ReadInt32(data,20) switch { 0=>false,1=>true,2 when setting==EnergySaverSetting=>true,_=>null };
    }

    private static bool? ReadSystemState() => GetSystemPowerStatus(out var status)
        ? status.SystemStatusFlag switch { 0 => false, 1 => true, _ => null }
        : null;

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (registration != 0) UnregisterPowerSettingNotification(registration);
        if (energySaverRegistration != 0) UnregisterPowerSettingNotification(energySaverRegistration);
        registration = 0;
        energySaverRegistration = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public uint BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint RegisterPowerSettingNotification(nint recipient, ref Guid setting, uint flags);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterPowerSettingNotification(nint registration);
}

using System.Runtime.InteropServices;

namespace ShowMode.Windows;

/// <summary>
/// Win32 calls. The powrprof read functions are documented; the overlay ("power mode")
/// functions are the ones the Settings app uses and were confirmed exported on the laptop.
/// </summary>
internal static partial class Native
{
    // ---------------- powrprof: power schemes and values (documented)

    [LibraryImport("powrprof.dll")]
    internal static partial uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [LibraryImport("powrprof.dll")]
    internal static partial uint PowerReadACValueIndex(IntPtr rootPowerKey, in Guid schemeGuid, in Guid subGroupGuid, in Guid powerSettingGuid, out uint acValueIndex);

    [LibraryImport("powrprof.dll")]
    internal static partial uint PowerReadDCValueIndex(IntPtr rootPowerKey, in Guid schemeGuid, in Guid subGroupGuid, in Guid powerSettingGuid, out uint dcValueIndex);

    [LibraryImport("powrprof.dll")]
    internal static partial uint PowerEnumerate(IntPtr rootPowerKey, IntPtr schemeGuid, IntPtr subGroupGuid, uint accessFlags, uint index, ref Guid buffer, ref uint bufferSize);

    internal const uint ACCESS_SCHEME = 16;

    [LibraryImport("powrprof.dll")]
    internal static partial uint PowerReadFriendlyName(IntPtr rootPowerKey, in Guid schemeGuid, IntPtr subGroupGuid, IntPtr powerSettingGuid, IntPtr buffer, ref uint bufferSize);

    // ---------------- powrprof: power mode overlay (used by Settings; confirmed exported on 26200)

    [LibraryImport("powrprof.dll")]
    internal static partial uint PowerGetEffectiveOverlayScheme(out Guid overlay);

    [LibraryImport("powrprof.dll")]
    internal static partial uint PowerGetActualOverlayScheme(out Guid overlay);

    // Declared by value: that's the function's signature. (On x64 a 16-byte struct is passed by reference anyway.)
    [LibraryImport("powrprof.dll")]
    internal static partial uint PowerSetActiveOverlayScheme(Guid overlay);

    // ---------------- kernel32

    [LibraryImport("kernel32.dll")]
    internal static partial IntPtr LocalFree(IntPtr mem);

    [Flags]
    internal enum ExecutionState : uint
    {
        ES_SYSTEM_REQUIRED = 0x00000001,
        ES_DISPLAY_REQUIRED = 0x00000002,
        ES_CONTINUOUS = 0x80000000,
    }

    [LibraryImport("kernel32.dll")]
    internal static partial ExecutionState SetThreadExecutionState(ExecutionState flags);

    [StructLayout(LayoutKind.Sequential)]
    internal struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    internal static void Check(uint rc, string what)
    {
        if (rc != 0) throw new System.ComponentModel.Win32Exception((int)rc, $"{what} failed (error {rc})");
    }
}

using System.Runtime.InteropServices;
using ShowMode.Core;

namespace ShowMode.Windows;

/// <summary>
/// Power plans and values. Reads go through powrprof.dll, which (unlike `powercfg /q`)
/// also sees hidden settings and returns numbers rather than translated text. The probe
/// showed `/q` silently printing nothing, with exit code 0, for hidden settings.
/// Writes go through powercfg.exe so the log shows the exact command.
/// </summary>
public sealed class PowerApi(ICommandRunner commands)
{
    public static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");

    /// <summary>
    /// The "Show Mode" plan always has this GUID, so Back to Normal can always find and delete
    /// it, even after a crash half-way through creating it.
    /// </summary>
    public static readonly Guid ShowPlan = new("6954ba8b-69d6-4fc0-ad12-eda7a7b5e000");

    public Guid GetActiveScheme()
    {
        Native.Check(Native.PowerGetActiveScheme(IntPtr.Zero, out var ptr), "PowerGetActiveScheme");
        try { return Marshal.PtrToStructure<Guid>(ptr); }
        finally { Native.LocalFree(ptr); }
    }

    public (uint Ac, uint Dc) ReadValue(Guid scheme, Guid subgroup, Guid setting)
    {
        Native.Check(Native.PowerReadACValueIndex(IntPtr.Zero, scheme, subgroup, setting, out var ac), $"Reading AC value of {setting}");
        Native.Check(Native.PowerReadDCValueIndex(IntPtr.Zero, scheme, subgroup, setting, out var dc), $"Reading DC value of {setting}");
        return (ac, dc);
    }

    public IReadOnlyList<Guid> ListSchemes()
    {
        var result = new List<Guid>();
        for (uint i = 0; ; i++)
        {
            var g = Guid.Empty;
            uint size = (uint)Marshal.SizeOf<Guid>();
            var rc = Native.PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, Native.ACCESS_SCHEME, i, ref g, ref size);
            if (rc == 259) break; // ERROR_NO_MORE_ITEMS
            Native.Check(rc, "PowerEnumerate");
            result.Add(g);
        }
        return result;
    }

    public bool SchemeExists(Guid scheme) => ListSchemes().Contains(scheme);

    public string FriendlyName(Guid scheme)
    {
        try
        {
            uint size = 0;
            Native.PowerReadFriendlyName(IntPtr.Zero, scheme, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref size);
            if (size == 0) return scheme.ToString();
            var buf = Marshal.AllocHGlobal((int)size);
            try
            {
                Native.Check(Native.PowerReadFriendlyName(IntPtr.Zero, scheme, IntPtr.Zero, IntPtr.Zero, buf, ref size), "PowerReadFriendlyName");
                return Marshal.PtrToStringUni(buf) ?? scheme.ToString();
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        catch
        {
            return scheme.ToString();
        }
    }

    /// <summary>Writes both AC and DC into the active plan, then re-activates it so the change takes effect now.</summary>
    public void WriteActive(Guid subgroup, Guid setting, uint ac, uint dc)
    {
        commands.Run("powercfg.exe", "/setacvalueindex", "SCHEME_CURRENT", subgroup.ToString(), setting.ToString(), ac.ToString()).EnsureSuccess();
        commands.Run("powercfg.exe", "/setdcvalueindex", "SCHEME_CURRENT", subgroup.ToString(), setting.ToString(), dc.ToString()).EnsureSuccess();
        commands.Run("powercfg.exe", "/setactive", "SCHEME_CURRENT").EnsureSuccess();
    }

    public void Run(params string[] args) => commands.Run("powercfg.exe", args).EnsureSuccess();
}

using Microsoft.Win32;

namespace ShowMode.Windows;

/// <summary>
/// A registry value captured exactly: its type, its data, or the fact that it didn't exist.
/// The probe found sound values of two types and some with no value at all, and restore must
/// put back each one as it was.
/// </summary>
public sealed record RegValue(string Kind, string? Data)
{
    public const string Absent = "Absent";
    public static readonly RegValue Missing = new(Absent, null);
    public bool Exists => Kind != Absent;

    public static RegValue Read(RegistryKey? key, string name)
    {
        if (key is null || !key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) return Missing;
        var kind = key.GetValueKind(name);
        var raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        var data = raw switch
        {
            byte[] b => Convert.ToHexString(b),
            string[] a => string.Join("\0", a),
            int i => unchecked((uint)i).ToString(System.Globalization.CultureInfo.InvariantCulture),
            long l => unchecked((ulong)l).ToString(System.Globalization.CultureInfo.InvariantCulture),
            null => null,
            _ => Convert.ToString(raw, System.Globalization.CultureInfo.InvariantCulture),
        };
        return new RegValue(kind.ToString(), data);
    }

    public void WriteTo(RegistryKey key, string name)
    {
        if (!Exists)
        {
            key.DeleteValue(name, throwOnMissingValue: false);
            return;
        }
        var kind = Enum.Parse<RegistryValueKind>(Kind);
        object value = kind switch
        {
            RegistryValueKind.DWord => unchecked((int)uint.Parse(Data!)),
            RegistryValueKind.QWord => unchecked((long)ulong.Parse(Data!)),
            RegistryValueKind.Binary => Convert.FromHexString(Data ?? ""),
            RegistryValueKind.MultiString => (Data ?? "").Split('\0'),
            _ => Data ?? "",
        };
        key.SetValue(name, value, kind);
    }

    public override string ToString() => Exists ? $"{Data} ({Kind})" : "(not set)";
}

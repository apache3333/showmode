namespace ShowMode.Core;

public enum SettingKind
{
    /// <summary>Always part of Show Mode.</summary>
    Automated,
    /// <summary>Only when its checkbox is ticked (e.g. turning Wi-Fi off).</summary>
    Optional,
}

/// <summary>
/// One thing Show Mode changes. Each setting owns the format of its own value:
/// the engine treats values as opaque strings, stores them in the snapshot, and
/// hands them back to <see cref="Restore"/> unchanged.
/// </summary>
public interface ISetting
{
    /// <summary>Stable key used in the snapshot. Never rename once released.</summary>
    string Id { get; }

    /// <summary>Plain-English name shown in the UI and logs.</summary>
    string DisplayName { get; }

    SettingKind Kind { get; }

    /// <summary>What Show Mode sets it to, in plain English ("Never", "Off").</summary>
    string ShowValueText { get; }

    /// <summary>Reads the live value. Must not change anything.</summary>
    string Read();

    /// <summary>Puts the setting into its show state. Safe to call repeatedly.</summary>
    void Apply();

    /// <summary>True if a value returned by <see cref="Read"/> is the show state.</summary>
    bool IsShowState(string current);

    /// <summary>Puts back a value previously returned by <see cref="Read"/>.</summary>
    void Restore(string saved);

    /// <summary>True if the live value matches what <see cref="Restore"/> was asked to put back.</summary>
    bool IsRestored(string saved, string current) => saved == current;

    /// <summary>
    /// A value for <see cref="Restore"/> that means "Windows default", used only when the
    /// snapshot is lost. Null means there is no safe default; the UI says why instead.
    /// </summary>
    string? WindowsDefault => null;

    /// <summary>Shown when <see cref="WindowsDefault"/> is null.</summary>
    string NoDefaultReason => "No safe Windows default is known for this setting.";

    /// <summary>Turns a stored value into something readable for the log and the results list.</summary>
    string Describe(string value) => value;

    /// <summary>Optional extra line for the results list (e.g. "needs Explorer restart").</summary>
    string? Note => null;
}

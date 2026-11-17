using ShowMode.Core;
using ShowMode.Windows.Settings;

namespace ShowMode.Windows;

/// <summary>
/// Every setting, in apply order (Back to Normal runs this list backwards).
/// Order matters in two places: the plan comes first so the power values land in the
/// Show Mode plan, and "hibernate after" is set before hibernation is switched off
/// (and so restored after it is switched back on).
/// </summary>
public static class Catalog
{
    private static readonly Guid SubSleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    private static readonly Guid SubVideo = new("7516b95f-f776-4464-8c53-06167f40cc99");
    private static readonly Guid SubButtons = new("4f971e89-eebd-4455-a8de-9e59040e7347");
    private static readonly Guid SubUsb = new("2a737441-1930-4402-8d77-b2bebba308a3");
    private static readonly Guid SubPcie = new("501a4d13-42af-4429-9fd1-a8218c268e20");
    private static readonly Guid SubNone = new("fea3413e-7e05-4911-9a71-700331f1c294");

    public static IReadOnlyList<ISetting> Create(ICommandRunner commands, ILog log)
    {
        var power = new PowerApi(commands);
        var sec = PowerValueSetting.Seconds;
        var choices = PowerValueSetting.Choices;
        PowerValueSetting V(string id, string name, Guid sub, string setting, uint show, Func<uint, string> d) =>
            new(power, id, name, sub, new Guid(setting), show, d);

        return
        [
            new PowerPlanSetting(power),
            // Stops the laptop going to sleep mid-show.
            V("power.sleep", "Sleep after", SubSleep, "29f6c1db-86da-48c5-9fdb-f2b67b1f44da", 0, sec),
            // Stops standby turning into hibernation.
            V("power.hibernate-after", "Hibernate after", SubSleep, "9d7815a6-7ee4-497e-8888-515a05f02364", 0, sec),
            // Keeps the screen on so the operator can always see QLC+ and Multiplay.
            V("power.display-off", "Turn off screen after", SubVideo, "3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e", 0, sec),
            // Stops the screen dimming before it would turn off (585 s / 225 s on the laptop).
            V("power.display-dim", "Dim screen after", SubVideo, "17aaa29b-8b43-4b94-aafe-35f64daaf1ee", 0, sec),
            // Closing the lid must not sleep or (on battery, as found on the laptop) shut down.
            V("power.lid", "When the lid is closed", SubButtons, "5ca83367-6e45-459f-a27b-476b1d01c936", 0,
                choices("Do nothing", "Sleep", "Hibernate", "Shut down")),
            // Windows must not suspend the USB port the DMX interface is on.
            V("power.usb-suspend", "USB selective suspend", SubUsb, "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", 0,
                choices("Disabled", "Enabled")),
            // USB 3 links dropping into low-power states can cause dropouts on attached devices.
            V("power.usb3-lpm", "USB 3 link power saving", SubUsb, "d4e98f31-5ffe-4ce1-be31-1b38b384c009", 0,
                choices("Off", "Minimum", "Moderate", "Maximum")),
            // PCIe power saving adds wake-up latency to the USB controllers behind it.
            V("power.pcie-aspm", "PCIe link power saving", SubPcie, "ee12f906-d277-404b-b6da-e5fa1a576df5", 0,
                choices("Off", "Moderate", "Maximum")),
            // Waking the screen must not ask for a password mid-cue.
            V("power.wake-password", "Password when the screen wakes", SubNone, "0e796bdb-100d-47d6-a2d5-f7d2daa51f51", 0,
                choices("Not required", "Required")),
            // A light sensor reacting to stage lighting would change the screen brightness.
            V("power.adaptive-brightness", "Adaptive brightness", SubVideo, "fbd9aa66-9553-4097-ba44-ed6e9d65eab8", 0,
                choices("Off", "On")),
            new HibernationSetting(power),
            new PowerModeSetting(log),
            new DevicePowerSetting(log),
            new SystemSoundsSetting(log),
            new ToastSetting(log),
            new WindowsUpdatePauseSetting(log),
            new WifiSetting(log),
        ];
    }
}

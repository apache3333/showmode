# Probe findings: 2026-11-17 (probe v1)

Laptop: Lenovo 83JX (Yoga Slim 7 14ILL10), BIOS QSCN33WW, Windows 11 Pro 25H2,
build 26200.9711, en-US, Modern Standby (S0 low power idle; S1–S3 unavailable).
The raw probe output is `probe-results/showmode-probe-20261117-*.txt`.

## What the probe confirmed, and what changed in the design

### `powercfg /q` silently omits hidden settings → read values with the powrprof API instead
`/q SCHEME_CURRENT <sub> <setting>` for LIDACTION, USB 3 link power management
and CONSOLELOCK printed only the scheme header, with **exit code 0**. Those
settings are hidden (`Attributes=1`, or no registry key at all for CONSOLELOCK);
`/qh` shows them. A parser treating "not found" as a value would have been wrong
without any error.

**Change:** read and verify every power value with the documented `powrprof.dll`
API (`PowerGetActiveScheme`, `PowerReadACValueIndex`, `PowerReadDCValueIndex`).
These ignore the hidden attribute, return numbers instead of localised text, and
check the result through a different path than the one that wrote it.
Writes still go through `powercfg /setacvalueindex` etc., so the log holds the
exact command. **No setting is ever unhidden, so the `-ATTRIB_HIDE` step is gone.**

### Power mode: no powercfg subcommand on this build → powrprof P/Invoke
`powercfg /?` lists no overlay commands. `PowerGetEffectiveOverlayScheme`,
`PowerGetActualOverlayScheme` and `PowerSetActiveOverlayScheme` are all exported;
the current overlay reads as `00000000-…` (Balanced). The global
`ActiveOverlayAc/DcPowerScheme` registry values are absent. Whether the overlay
is stored per power source is not yet known. The `--dry-run` log records the
overlay on both sources so the self-test can settle it.

### "Allow the computer to turn off this device": matching rule changed
37 `MSPower_DeviceEnable` instances, all `Enable=True`. Matching on `USB` in the
instance name caught two root hubs, a USB4 power entry, and the **Bluetooth
radio**, but **missed both xHCI USB controllers** (their IDs start `PCI\`).
**The FTDI/ENTTEC device has no instance at all.** Its driver doesn't offer this
switch, so USB selective suspend (#7) is what protects it.

**Change:** match instances whose PnP device is in the USB device class
(controllers, hubs), plus `USB4\…` entries, plus anything with `VID_0403`.
Bluetooth is no longer swept in.

### Added: "Dim display after" (VIDEODIM)
Currently 585 s on AC and 225 s on battery. The brief turned off "display off"
but not dimming, and the screen dimming is a failure mode listed in the brief. Show
value: 0 (never) on AC and DC.

### Current values Show Mode will change (Balanced, AC / DC)
| Setting | Now | Show |
|---|---|---|
| Sleep after | 3600 s / 1200 s | Never |
| Hibernate after | 0 / 0x7fffffff | Never |
| Turn off display after | 1500 s / 600 s | Never |
| Dim display after | 585 s / 225 s | Never |
| Lid close action | **Sleep / Shut down** | Do nothing |
| USB selective suspend | Enabled / Enabled | Disabled |
| USB 3 link power mgmt | Moderate / Moderate | Off |
| PCIe ASPM | Maximum / Maximum | Off |
| Require password on wake | Yes / Yes | No |
| Adaptive brightness | Off / Off | Off (already) |
| Hibernation | available (HibernateEnabledDefault=1) | off |

### ENTTEC / FTDI
Present as `USB\VID_0403&PID_6001\EN513704` (Service FTDIBUS) plus the port
`FTDIBUS\VID_0403+PID_6001+EN513704A\0000` named "USB Serial Port (COM6)".
**`Win32_SerialPort` does not list it**, so the COM port comes from the PnP name.
A second FTDI device (`A10NH5F3`, COM5) has been connected in the past; only
present devices are reported. VID 0403 / PID 6001 is a generic FTDI chip, so the
check shows the serial number rather than claiming it is definitely the ENTTEC.

### System sounds
72 `.Current` keys, 49 with a sound. **22 are `REG_EXPAND_SZ`, 48 `REG_SZ`,
2 have no default value at all.** Restore must put back the same value type and
the absence, not just the text.

### Notifications and Windows Update
`ToastEnabled` is absent (absent means on). The `UX\Settings` pause values are
absent (only ActiveHours 6–22). Restore for these means deleting the value
again, not writing a "default". No Group Policy affects power, Windows Update
or notifications.

### Pending reboot at probe time
`RebootRequired` and `RebootPending` were both present, with 6 pending file renames.

### Wi-Fi
Three adapters named Wi-Fi, Wi-Fi 4 and Wi-Fi 5, all the same Intel BE201. Two
are "Not Present" ghosts. The setting targets the present one and records its
InterfaceGuid. `MSFT_NetAdapter` has `Enable` / `Disable`.

### QLC+ and Multiplay
- QLC+: the system drive's `\QLC+\qlcplus.exe`. There's no uninstall entry and
  no file version. `.qxw` is associated only through an "Open with" choice
  (`qxw_auto_file`).
- Multiplay: a portable copy under `Desktop\Show Drive\Multiplay\MultiPlay-beta-214\`.
  It has no install entry and no file association, so auto-detection also
  searches the Desktop.
- **Multiplay already holds DISPLAY and SYSTEM power requests while open**
  (`powercfg /requests`), so it also keeps the laptop awake by itself.
- Two `qlcplus.exe` processes were running at probe time.

### Not found
Lenovo Vantage isn't installed. Intel Graphics Software isn't a Store app; the
app looks for the desktop version at runtime. (The probe's "Arc" filter matched
"BingSearch" by accident; ignore those two lines.)

## Self-test of v0.1.0: 2026-11-17 20:32 (on mains)
The round trip itself worked. All 17 settings applied and verified, the status
check said SHOW MODE, every setting came back, and the before/after captures
were identical, including the power-plan list (Show Mode plan created, then deleted).
It was reported as FAIL because of two app bugs, both fixed in v0.1.1:
- **Wi-Fi**: `ManagementObject.InvokeMethod(name, object[])` throws
  NullReferenceException inside System.Management *after* the call succeeds
  (Wi-Fi did go off and back on). That made Back to Normal keep the snapshot.
  Now uses the in/out-parameters overload.
- **Sounds**: the app found 63 `.Current` keys and the probe 72. Its lookup was
  case-sensitive, so `.current` keys kept their sounds. It now walks the tree
  ignoring case, like the probe.
Also: the power-mode "before" text showed the live mode instead of the
stored one (display-only bug).
Still open: whether power mode is stored separately for mains and battery.
The test ran on mains only.

## Self-tests of v0.1.1: 2026-11-17 21:07 (mains) and 21:08 (battery)
**Both PASS.** Every item applied, verified, restored and verified, the snapshot
was archived, and there was no difference before vs after. Wi-Fi went off and on
cleanly. Sounds now cover 72 events (49 with a sound), matching the probe exactly.
(The leftover v0.1.0 snapshot had been cleared first; the self-test refuses to
run while one exists.)
Power mode was set and restored correctly on both mains and battery. These runs
still don't show whether a mode set on mains carries over when the charger is
pulled mid-show. TEST-CHECKLIST step D (unplug for 2 minutes) will show it, and
the 5-second check would flag it as drift with a Fix button either way.

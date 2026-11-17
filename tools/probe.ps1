<#
  Show Mode - laptop probe (STRICTLY READ-ONLY)

  Confirms, on this exact laptop and Windows build, every mechanism Show Mode
  relies on, and writes the results to one text file on the Desktop.

  It changes nothing: it only runs query commands (powercfg /q, /a, /list...),
  reads the registry, and reads WMI/CIM. The only thing written besides the
  report is the small temporary DLL PowerShell compiles for the powrprof.dll
  read calls (in %TEMP%, as Add-Type always does).

  Privacy: the user name, user profile path and computer name are replaced
  with placeholders. The machine serial number, MAC addresses and Wi-Fi
  network names are never collected. USB device instance IDs ARE kept (some
  include a device's own serial) because Show Mode's matching depends on
  their exact format.

  Run from an ADMIN PowerShell window:
    powershell -ExecutionPolicy Bypass -File <path-to>\probe.ps1
#>

$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
$ProbeVersion = '1'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Host ''
    Write-Host 'This probe must run as Administrator (Show Mode itself runs elevated,' -ForegroundColor Yellow
    Write-Host 'and some queries return different results without it).' -ForegroundColor Yellow
    Write-Host 'Right-click Windows PowerShell > Run as administrator, then run it again.' -ForegroundColor Yellow
    exit 1
}

$sb = New-Object System.Text.StringBuilder
function Add-Line([string]$s) { [void]$sb.AppendLine($s) }

# Runs one block of checks. A failure is recorded and the probe carries on.
function Section([string]$title, [scriptblock]$body) {
    Add-Line ''
    Add-Line ('=' * 78)
    Add-Line "== $title"
    Add-Line ('=' * 78)
    Write-Host "  $title"
    try {
        $r = & $body 2>&1 | Out-String -Width 4096
        Add-Line $r.TrimEnd()
    } catch {
        Add-Line "!! ERROR: $($_.Exception.GetType().FullName): $($_.Exception.Message)"
    }
}

# Runs an external command and reports exactly what was run and its exit code.
function Run([string]$exe, [string[]]$argv) {
    "> $exe $($argv -join ' ')"
    $out = & $exe @argv 2>&1
    $code = $LASTEXITCODE
    $out | ForEach-Object { "$_" }
    "[exit code $code]"
    ''
}

# Prints every value under one registry key, or says the key is absent.
function Dump-Key([string]$path) {
    "[$path]"
    if (-not (Test-Path -LiteralPath $path)) { '  (key does not exist)'; ''; return }
    $k = Get-Item -LiteralPath $path
    $names = $k.GetValueNames()
    if ($names.Count -eq 0) { '  (no values)' }
    foreach ($n in $names) {
        $kind = $k.GetValueKind($n)
        $v = $k.GetValue($n, $null, 'DoNotExpandEnvironmentNames')
        if ($v -is [byte[]]) { $v = ($v | ForEach-Object { $_.ToString('x2') }) -join '' }
        elseif ($v -is [array]) { $v = $v -join ' | ' }
        $label = $n
        if ($n -eq '') { $label = '(Default)' }
        "  $label [$kind] = $v"
    }
    ''
}

Write-Host ''
Write-Host 'Show Mode probe - read-only. This takes about a minute.' -ForegroundColor Cyan

# --------------------------------------------------------------------------
Section 'Probe info' {
    "Probe version : $ProbeVersion"
    "Run at        : $((Get-Date).ToString('o'))"
    "Time zone     : $([TimeZoneInfo]::Local.Id)"
    "Elevated      : $isAdmin"
    "PowerShell    : $($PSVersionTable.PSVersion) ($($PSVersionTable.PSEdition))"
    "Culture       : $((Get-Culture).Name)   UI culture: $((Get-UICulture).Name)"
    "Console OEM codepage: $([Console]::OutputEncoding.CodePage)"
}

Section 'Machine and Windows build' {
    Get-CimInstance Win32_ComputerSystem |
        Format-List Manufacturer, Model, SystemFamily, SystemSKUNumber, PCSystemType, TotalPhysicalMemory
    Get-CimInstance Win32_BIOS | Format-List Manufacturer, SMBIOSBIOSVersion, ReleaseDate
    Get-CimInstance Win32_OperatingSystem | Format-List Caption, Version, BuildNumber, OSArchitecture, MUILanguages
    Dump-Key 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' |
        Select-String -Pattern 'DisplayVersion|CurrentBuild|UBR|EditionID|ProductName|^\['
}

Section 'Power source and battery' {
    Add-Type -AssemblyName System.Windows.Forms
    $ps = [System.Windows.Forms.SystemInformation]::PowerStatus
    "PowerLineStatus      : $($ps.PowerLineStatus)"
    "BatteryChargeStatus  : $($ps.BatteryChargeStatus)"
    "BatteryLifePercent   : $($ps.BatteryLifePercent)"
    Get-CimInstance Win32_Battery | Format-List Name, BatteryStatus, EstimatedChargeRemaining, EstimatedRunTime
    Get-CimInstance -Namespace root\wmi -ClassName BatteryStatus -ErrorAction SilentlyContinue |
        Format-List InstanceName, PowerOnline, Charging, Discharging, Critical
}

# --------------------------------------------------------------------------
Section 'powercfg: help text (to discover overlay / power-mode subcommands)' {
    Run 'powercfg.exe' @('/?')
}

Section 'powercfg: sleep states (/a) - confirms Modern Standby' {
    Run 'powercfg.exe' @('/a')
}

Section 'powercfg: schemes (/list, /getactivescheme)' {
    Run 'powercfg.exe' @('/list')
    Run 'powercfg.exe' @('/getactivescheme')
}

Section 'powercfg: aliases (/aliases and /aliasesh incl. hidden)' {
    Run 'powercfg.exe' @('/aliases')
    Run 'powercfg.exe' @('/aliasesh')
}

# The settings Show Mode will change: subgroup GUID, setting GUID, label.
$PowerSettings = @(
    @('238c9fa8-0aad-41ed-83f4-97be242c8f20', '29f6c1db-86da-48c5-9fdb-f2b67b1f44da', 'Sleep after (STANDBYIDLE)'),
    @('238c9fa8-0aad-41ed-83f4-97be242c8f20', '9d7815a6-7ee4-497e-8888-515a05f02364', 'Hibernate after (HIBERNATEIDLE)'),
    @('7516b95f-f776-4464-8c53-06167f40cc99', '3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e', 'Turn off display after (VIDEOIDLE)'),
    @('7516b95f-f776-4464-8c53-06167f40cc99', 'fbd9aa66-9553-4097-ba44-ed6e9d65eab8', 'Adaptive brightness (ADAPTBRIGHT)'),
    @('4f971e89-eebd-4455-a8de-9e59040e7347', '5ca83367-6e45-459f-a27b-476b1d01c936', 'Lid close action (LIDACTION)'),
    @('2a737441-1930-4402-8d77-b2bebba308a3', '48e6b7a6-50f5-4782-a5d4-53bb8f07e226', 'USB selective suspend'),
    @('2a737441-1930-4402-8d77-b2bebba308a3', 'd4e98f31-5ffe-4ce1-be31-1b38b384c009', 'USB 3 link power management'),
    @('501a4d13-42af-4429-9fd1-a8218c268e20', 'ee12f906-d277-404b-b6da-e5fa1a576df5', 'PCIe link state power mgmt (ASPM)'),
    @('fea3413e-7e05-4911-9a71-700331f1c294', '0e796bdb-100d-47d6-a2d5-f7d2daa51f51', 'Require sign-in on wake (CONSOLELOCK)')
)

Section 'powercfg: each Show Mode setting queried by GUID in the active scheme' {
    foreach ($s in $PowerSettings) {
        "### $($s[2])"
        Run 'powercfg.exe' @('/q', 'SCHEME_CURRENT', $s[0], $s[1])
    }
}

Section 'Power setting attributes in registry (1 = hidden, 2 = shown)' {
    $root = 'HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerSettings'
    foreach ($s in $PowerSettings) {
        $sub = Join-Path $root $s[0]
        $set = Join-Path $sub $s[1]
        $subAttr = '(none)'; $setAttr = '(none)'
        if (Test-Path $sub) { $v = (Get-ItemProperty $sub -ErrorAction SilentlyContinue).Attributes; if ($null -ne $v) { $subAttr = $v } } else { $subAttr = '(subgroup key missing)' }
        if (Test-Path $set) { $v = (Get-ItemProperty $set -ErrorAction SilentlyContinue).Attributes; if ($null -ne $v) { $setAttr = $v } } else { $setAttr = '(setting key missing)' }
        '{0,-42} subgroup Attributes={1,-22} setting Attributes={2}' -f $s[2], $subAttr, $setAttr
    }
}

Section 'Power registry: hibernation, Modern Standby, power-mode overlay' {
    Dump-Key 'HKLM:\SYSTEM\CurrentControlSet\Control\Power'
    Dump-Key 'HKLM:\SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes'
}

Section 'Power-mode overlay: powercfg subcommands mentioning "overlay"' {
    $help = (& powercfg.exe /? 2>&1 | Out-String)
    $tokens = [regex]::Matches($help, '(?i)/[a-z]*overlay[a-z]*') | ForEach-Object { $_.Value.ToLower() } | Sort-Object -Unique
    if (-not $tokens) { 'No overlay-related subcommands listed in powercfg /? on this build.' }
    foreach ($t in $tokens) {
        "Found subcommand: $t"
        Run 'powercfg.exe' @('/?', $t.TrimStart('/'))
        # Only ever run getter/query forms - never anything that sets.
        if ($t -match '^/(get|q)') { Run 'powercfg.exe' @($t) }
    }
}

Section 'Power-mode overlay: powrprof.dll read API' {
    'Known overlays: 961cc777-2547-4f9d-8174-7d86181b8a7a = Best power efficiency'
    '                00000000-0000-0000-0000-000000000000 = Balanced'
    '                3af9b8d9-7c97-431d-ad78-34a8bfea439f = Better performance'
    '                ded574b5-45a0-4f42-8737-46345c09c238 = Best performance'
    ''
    Add-Type -Namespace ShowModeProbe -Name Native -MemberDefinition @'
[DllImport("powrprof.dll")] public static extern uint PowerGetEffectiveOverlayScheme(out Guid g);
[DllImport("powrprof.dll")] public static extern uint PowerGetActualOverlayScheme(out Guid g);
[DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr LoadLibrary(string name);
[DllImport("kernel32.dll", CharSet = CharSet.Ansi)] public static extern IntPtr GetProcAddress(IntPtr h, string name);
'@
    $h = [ShowModeProbe.Native]::LoadLibrary('powrprof.dll')
    foreach ($fn in 'PowerGetEffectiveOverlayScheme', 'PowerGetActualOverlayScheme', 'PowerSetActiveOverlayScheme') {
        "Export $fn present: $([ShowModeProbe.Native]::GetProcAddress($h, $fn) -ne [IntPtr]::Zero)"
    }
    try { $g = [Guid]::Empty; $rc = [ShowModeProbe.Native]::PowerGetEffectiveOverlayScheme([ref]$g); "PowerGetEffectiveOverlayScheme -> rc=$rc guid=$g" }
    catch { "PowerGetEffectiveOverlayScheme failed: $($_.Exception.Message)" }
    try { $g = [Guid]::Empty; $rc = [ShowModeProbe.Native]::PowerGetActualOverlayScheme([ref]$g); "PowerGetActualOverlayScheme    -> rc=$rc guid=$g" }
    catch { "PowerGetActualOverlayScheme failed: $($_.Exception.Message)" }
}

Section 'Group Policy overrides for power / Windows Update / notifications' {
    $p = 'HKLM:\SOFTWARE\Policies\Microsoft\Power\PowerSettings'
    if (Test-Path $p) { Get-ChildItem $p -Recurse | ForEach-Object { Dump-Key $_.PSPath.Replace('Microsoft.PowerShell.Core\Registry::HKEY_LOCAL_MACHINE', 'HKLM:') } }
    else { "[$p]"; '  (key does not exist)'; '' }
    Dump-Key 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate'
    Dump-Key 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU'
    Dump-Key 'HKCU:\Software\Policies\Microsoft\Windows\CurrentVersion\PushNotifications'
}

Section 'powercfg: power requests (/requests)' {
    Run 'powercfg.exe' @('/requests')
}

Section 'powercfg: full active scheme (/q)' {
    Run 'powercfg.exe' @('/q')
}

Section 'powercfg: full active scheme incl. hidden settings (/qh)' {
    Run 'powercfg.exe' @('/qh')
}

# --------------------------------------------------------------------------
Section 'Device power management: MSPower_DeviceEnable (all instances)' {
    $pnp = @{}
    Get-CimInstance Win32_PnPEntity | ForEach-Object { if ($_.PNPDeviceID) { $pnp[$_.PNPDeviceID.ToUpper()] = $_ } }
    $all = @(Get-CimInstance -Namespace root\wmi -ClassName MSPower_DeviceEnable)
    "Total instances: $($all.Count)"
    "Matching USB / FTDI / VID_0403: $(@($all | Where-Object { $_.InstanceName -match 'USB|FTDI|VID_0403' }).Count)"
    ''
    foreach ($i in $all) {
        $id = ($i.InstanceName -replace '_\d+$', '').ToUpper()
        $name = '(no matching PnP entity)'
        if ($pnp.ContainsKey($id)) { $name = $pnp[$id].Name }
        $m = ' '
        if ($i.InstanceName -match 'USB|FTDI|VID_0403') { $m = '*' }
        '{0} Enable={1,-5} Active={2,-5} {3}' -f $m, $i.Enable, $i.Active, $i.InstanceName
        "      -> $name"
    }
}

Section 'USB controllers and hubs' {
    Get-CimInstance Win32_USBController | Format-Table -AutoSize Name, PNPDeviceID, Status
    Get-CimInstance Win32_USBHub | Format-Table -AutoSize Name, PNPDeviceID, Status
}

Section 'ENTTEC DMX USB Pro / FTDI (VID_0403) - plug it in before running' {
    $ftdi = @(Get-CimInstance Win32_PnPEntity | Where-Object { $_.PNPDeviceID -match 'VID_0403' -or $_.PNPDeviceID -like 'FTDIBUS*' -or $_.Service -match 'FTDIBUS|FTSER2K' })
    "FTDI-related PnP entities found: $($ftdi.Count)"
    $ftdi | Format-List Name, Caption, PNPDeviceID, Status, ConfigManagerErrorCode, Service, PNPClass, ClassGuid, Manufacturer, Present
    'Win32_SerialPort:'
    Get-CimInstance Win32_SerialPort | Format-Table -AutoSize DeviceID, Name, PNPDeviceID
    'FTDIBUS device parameters (port name, latency timer...):'
    if (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Enum\FTDIBUS') {
        Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Enum\FTDIBUS' -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.PSChildName -eq 'Device Parameters' } |
            ForEach-Object { Dump-Key $_.PSPath.Replace('Microsoft.PowerShell.Core\Registry::HKEY_LOCAL_MACHINE', 'HKLM:') }
    } else { '  (no FTDIBUS key - the FTDI driver has never enumerated a device here)' }
    'USB\VID_0403 device parameters (selective suspend flags):'
    Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Enum\USB' -ErrorAction SilentlyContinue |
        Where-Object { $_.PSChildName -match 'VID_0403' } |
        Get-ChildItem -ErrorAction SilentlyContinue |
        ForEach-Object { Dump-Key (Join-Path $_.PSPath.Replace('Microsoft.PowerShell.Core\Registry::HKEY_LOCAL_MACHINE', 'HKLM:') 'Device Parameters') }
}

# --------------------------------------------------------------------------
Section 'System sounds (HKCU\AppEvents)' {
    Dump-Key 'HKCU:\AppEvents\Schemes'
    $cur = @(Get-ChildItem 'HKCU:\AppEvents\Schemes\Apps' -Recurse -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -eq '.Current' })
    $nonEmpty = @($cur | Where-Object { $_.GetValue('') })
    ".Current keys: $($cur.Count)   with a sound set: $($nonEmpty.Count)"
    'Sample of .Current values with a sound set (first 15):'
    $nonEmpty | Select-Object -First 15 | ForEach-Object {
        '  {0} = {1}' -f ($_.Name -replace '^HKEY_CURRENT_USER\\AppEvents\\Schemes\\Apps\\', ''), $_.GetValue('', $null, 'DoNotExpandEnvironmentNames')
    }
    'Value kinds of .Current defaults (to confirm String vs ExpandString):'
    $cur | ForEach-Object { try { $_.GetValueKind('') } catch { 'NoDefault' } } | Group-Object | Format-Table -AutoSize Name, Count
}

Section 'Notifications (toasts, Do Not Disturb)' {
    Dump-Key 'HKCU:\Software\Microsoft\Windows\CurrentVersion\PushNotifications'
    Dump-Key 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings'
}

Section 'Windows Update pause values and services' {
    Dump-Key 'HKLM:\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings'
    Get-Service wuauserv, UsoSvc, WaaSMedicSvc -ErrorAction SilentlyContinue | Format-Table -AutoSize Name, Status, StartType
}

Section 'Pending reboot indicators' {
    "WindowsUpdate\Auto Update\RebootRequired exists : $(Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired')"
    "Component Based Servicing\RebootPending exists  : $(Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending')"
    $pfro = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' -ErrorAction SilentlyContinue).PendingFileRenameOperations
    "PendingFileRenameOperations entries            : $(@($pfro | Where-Object { $_ }).Count)"
    Dump-Key 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired'
}

# --------------------------------------------------------------------------
Section 'Network adapters (Wi-Fi option) - no MAC addresses or network names' {
    Get-NetAdapter -Physical -ErrorAction SilentlyContinue |
        Format-List Name, InterfaceDescription, Status, AdminStatus, MediaType, PhysicalMediaType, NdisPhysicalMedium, ifIndex, InterfaceGuid, PnPDeviceID, DriverProvider
    'MSFT_NetAdapter methods (for Disable/Enable):'
    (Get-CimClass -Namespace root\StandardCimv2 -ClassName MSFT_NetAdapter).CimClassMethods | ForEach-Object { "  $($_.Name)" }
    Run 'netsh.exe' @('interface', 'show', 'interface')
}

# --------------------------------------------------------------------------
Section 'QLC+ and Multiplay: install locations' {
    $roots = @($env:ProgramFiles, ${env:ProgramFiles(x86)}, "$env:SystemDrive\", (Join-Path $env:LOCALAPPDATA 'Programs')) | Where-Object { $_ -and (Test-Path $_) } | Sort-Object -Unique
    foreach ($r in $roots) {
        Get-ChildItem -LiteralPath $r -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'QLC|Multiplay|Multi Play|Stagelight' } | ForEach-Object {
            "Folder: $($_.FullName)"
            Get-ChildItem -LiteralPath $_.FullName -Filter *.exe -Recurse -Depth 2 -ErrorAction SilentlyContinue |
                ForEach-Object { '  {0}  ({1})' -f $_.FullName, $_.VersionInfo.FileVersion }
        }
    }
    ''
    'Uninstall registry entries:'
    $keys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*',
            'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*',
            'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*'
    Get-ItemProperty $keys -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -match 'QLC|Multiplay|Multi Play' } |
        Format-List DisplayName, DisplayVersion, Publisher, InstallLocation, DisplayIcon, UninstallString, PSPath
    'App Paths entries:'
    Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths' -ErrorAction SilentlyContinue |
        Where-Object { $_.PSChildName -match 'qlc|multiplay' } | ForEach-Object { "  $($_.PSChildName) = $($_.GetValue(''))" }
}

Section 'QLC+ and Multiplay: Start menu shortcuts, file associations, running processes' {
    $shell = New-Object -ComObject WScript.Shell
    $menus = @([Environment]::GetFolderPath('CommonPrograms'), [Environment]::GetFolderPath('Programs'))
    foreach ($m in $menus) {
        Get-ChildItem -LiteralPath $m -Filter *.lnk -Recurse -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'QLC|Multiplay|Multi Play' } | ForEach-Object {
            $l = $shell.CreateShortcut($_.FullName)
            "$($_.FullName)"
            "  Target: $($l.TargetPath)  Args: $($l.Arguments)  WorkDir: $($l.WorkingDirectory)"
        }
    }
    ''
    'assoc / ftype lines mentioning QLC or Multiplay:'
    $ftype = @(cmd.exe /c ftype 2>$null | Where-Object { $_ -match '(?i)qlc|multiplay' })
    $ftype | ForEach-Object { "  ftype $_" }
    $progIds = $ftype | ForEach-Object { ($_ -split '=', 2)[0] }
    cmd.exe /c assoc 2>$null | Where-Object { $_ -match '(?i)qlc|multiplay|\.qxw' -or $progIds -contains (($_ -split '=', 2)[1]) } | ForEach-Object { "  assoc $_" }
    Dump-Key 'Registry::HKEY_CLASSES_ROOT\.qxw'
    Dump-Key 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.qxw\UserChoice'
    ''
    'Running processes matching QLC / Multiplay (start both apps before probing):'
    Get-Process | Where-Object { $_.ProcessName -match 'qlc|multiplay' } | Format-Table -AutoSize ProcessName, Id, Path
}

Section 'Lenovo Vantage and Intel Graphics (Store apps)' {
    Get-AppxPackage | Where-Object { $_.Name -match 'Vantage|Lenovo|Intel.*Graphics|IntelGraphics|Arc' } | ForEach-Object {
        $ids = @()
        try { $ids = (Get-AppxPackageManifest $_).Package.Applications.Application | ForEach-Object { $_.Id } } catch {}
        '{0}  v{1}' -f $_.Name, $_.Version
        "  PackageFamilyName: $($_.PackageFamilyName)"
        "  App IDs: $($ids -join ', ')"
    }
}

# --------------------------------------------------------------------------
$text = $sb.ToString()
$text = $text.Replace($env:USERPROFILE, '<USERPROFILE>')
if ($env:USERNAME.Length -ge 3) { $text = [regex]::Replace($text, '(?i)\b' + [regex]::Escape($env:USERNAME) + '\b', '<USER>') }
if ($env:COMPUTERNAME.Length -ge 3) { $text = [regex]::Replace($text, '(?i)\b' + [regex]::Escape($env:COMPUTERNAME) + '\b', '<COMPUTER>') }

$desktop = [Environment]::GetFolderPath('DesktopDirectory')
$file = Join-Path $desktop ('showmode-probe-{0}.txt' -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
[IO.File]::WriteAllText($file, $text, (New-Object Text.UTF8Encoding $false))

Write-Host ''
Write-Host "Done. Results written to:" -ForegroundColor Green
Write-Host "  $file" -ForegroundColor Green
Write-Host 'Nothing on this laptop was changed.'

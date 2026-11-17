# Show Mode

A small Windows 11 app that gets the show laptop ready for a live show with one
button, and puts everything back exactly as it was with another.

It exists because the show breaks in front of an audience if the laptop sleeps,
dims or locks, pops up a notification, plays a "ding" through the PA, starts a
Windows Update, or powers down the USB port the ENTTEC DMX interface is on.

- **ENTER SHOW MODE** saves every current setting, then changes them all and
  checks each one took effect.
- **BACK TO NORMAL** (asks first) puts every setting back and checks that too.

Built for one laptop: Lenovo Yoga Slim 7 14ILL10, Windows 11 Pro 25H2, QLC+ with
an ENTTEC DMX USB Pro, and Multiplay.

---

## Download and run it

1. On the laptop, sign in to GitHub in the browser (the repository is private),
   open **Releases** on the right of the repository page, and download
   `ShowMode.exe` from the newest release.
2. Put it somewhere you'll find it, such as the Desktop. It's a single file and
   needs no installer and no .NET install.
3. Double-click it.
   - **"Windows protected your PC"** (SmartScreen) appears the first time,
     because the app isn't signed. Click **More info**, then **Run anyway**.
     This is a one-off for each downloaded version.
   - **"Do you want to allow this app to make changes?"**: click **Yes**. Show Mode
     needs administrator rights to change power and update settings.

Only one copy can be open at a time.

## The screen, top to bottom

1. **Status banner**, big enough to read from across the booth:
   - **NORMAL** (grey): Show Mode is off.
   - **SHOW MODE** (green): every setting is in place, re-checked every 5 seconds.
   - **SHOW MODE – ATTENTION** (amber): something changed back by itself (Windows
     Update can do this) or failed. The item shows in red with a **Fix** button.
2. **The two big buttons.** While one is working, both are greyed out and a
   progress bar runs.
3. **Settings list.** ✔ done, ⚠ skipped, ✖ failed, each with a short reason.
4. **Pre-show checks**, refreshed every few seconds: charger and battery, the DMX
   interface (with its serial number and COM port), whether QLC+ and Multiplay
   are running, and whether Windows is waiting to restart.
5. **Do these by hand.** Things that can't be changed reliably by an app, each
   with an **Open** button and a tick box for your own use.
6. **Launch QLC+ / Launch Multiplay**, plus the optional **Also turn Wi-Fi off**.
7. **Log**: the latest lines, colour-coded.
8. **Footer**: version, **Export diagnostics**, **Settings**.

## What Show Mode changes

Power settings are changed for **both plugged-in and battery**, so a kicked-out
charger can't make the laptop sleep. The pre-show checks warn when you're on battery.

| Setting | In Show Mode |
|---|---|
| Power plan | A separate "Show Mode" plan, copied from your current one. Your own plan is never edited. |
| Sleep after | Never |
| Hibernate after | Never |
| Turn off screen after | Never |
| Dim screen after | Never |
| When the lid is closed | Do nothing |
| USB selective suspend | Disabled |
| USB 3 link power saving | Off |
| PCIe link power saving | Off |
| Password when the screen wakes | Not required |
| Adaptive brightness | Off |
| Hibernation | Off |
| Power mode | Best performance |
| USB controllers and hubs: "Allow the computer to turn off this device" | Not allowed |
| Windows sounds | No sounds |
| Notification banners | Off (Windows may only apply this after you sign out and back in; Do Not Disturb covers it) |
| Windows Update | Paused for 7 days (best effort) |
| Wi-Fi *(only if ticked)* | Off |

**Back to Normal** puts each one back to exactly what it was before, including
settings that weren't set at all before Show Mode. Then it checks every one.

### Done by hand (reminders in the app)
- Presence sensing off ("turn off my screen when I leave", "dim when I look away", "wake when I approach")
- Sign-in after being away → Never
- Do Not Disturb on
- Lenovo Vantage: thermal mode Performance, Zero Touch Lock off (Vantage isn't installed at the moment)
- Intel Graphics Software: content-adaptive brightness and panel self-refresh off
- Close other apps that make sound

### Things worth knowing
- **Closing the app doesn't undo anything.** Show Mode stays on until you press
  Back to Normal, even across a restart. When reopened, the app works out the
  status again from the saved snapshot and a fresh check of every setting.
- **If something fails**, the others still go ahead and the failure is listed with
  its reason. Back to Normal only "forgets" the saved settings when **every**
  item went back successfully; otherwise you can press it again to retry.
- **Lid closed on "Do nothing"** keeps the laptop fully running. Don't put it in a
  bag like that.
- **Multiplay** already keeps the screen and system awake by itself while it's open.

## Where things are kept

Everything is in the `ShowMode` folder under ProgramData (type `%ProgramData%\ShowMode`
into File Explorer's address bar):

| | |
|---|---|
| `snapshot.json` | Your settings from before Show Mode. Its existence means "Show Mode is on". **Don't delete it while Show Mode is on.** |
| `archive\` | Old snapshots, kept after each successful Back to Normal |
| `settings.json` | Program locations, show files, the Wi-Fi tick box |
| `logs\showmode-YYYY-MM-DD.log` | One log per day. Every change with its before value, the value set, what was read back, and OK/FAILED. Every command run, with its output. |

**Export diagnostics** (footer) puts all of that, plus a dump of the current
power and device settings, into a zip on your Desktop. Send that zip when
something looks wrong.

## Rehearsal modes

Both are started from a PowerShell window (Windows asks for admin rights as usual):

```powershell
# Dry run: reads and logs everything, changes NOTHING
& "$env:USERPROFILE\Desktop\ShowMode.exe" --dry-run

# Self-test: a full round trip, after asking you first
& "$env:USERPROFILE\Desktop\ShowMode.exe" --selftest
```

(Change the path if you saved the exe somewhere else.)

- **`--dry-run`**: the banner and title say DRY RUN. Pressing Enter Show Mode lists
  what *would* change, with the current values, and writes it all to the log.
- **`--selftest`**: records every setting, enters Show Mode and checks it, goes
  back to normal, and checks that everything is exactly as before. Wi-Fi goes off
  for a few seconds during the test. It writes
  `showmode-selftest-<date>-<time>.txt` to the Desktop with PASS or FAIL and every
  value before, during and after.

## If the app isn't available: put things back by hand

Open **PowerShell as administrator** (Start → type `powershell` → right-click →
Run as administrator) and run:

```powershell
powercfg /setactive 381b4222-f694-41f0-9685-ff5bb260df2e   # switch back to the Balanced plan
powercfg /delete 6954ba8b-69d6-4fc0-ad12-eda7a7b5e000      # delete the Show Mode plan
powercfg /hibernate on                                      # hibernation back on
```

Switching back to Balanced undoes all the timer, lid, USB and PCIe settings in one
go, because those only ever lived in the Show Mode plan. Then:

- **Power mode**: Settings → System → Power & battery → Power mode.
- **Sounds**: Control Panel → Sound → Sounds tab → Sound Scheme "Windows Default".
- **Notifications**: Settings → System → Notifications → turn on.
- **Windows Update**: Settings → Windows Update → Resume updates.
- **Wi-Fi**: Settings → Network & internet → Wi-Fi → on.
- **USB "allow turn off"**: harmless to leave as it is.

Leave `snapshot.json` alone. Next time the app opens it can still finish the job
with Back to Normal.

## Rebuilding (on the server)

```bash
cd ~/other-projects/showmode
./build.sh                      # runs the tests, then writes dist/ShowMode.exe
gh release create v0.1.1 dist/ShowMode.exe --title "v0.1.1" --notes "What changed"
```

`build.sh` uses the .NET 10 SDK in `~/.dotnet` (a user-local install, no sudo).
The exe is never committed to git. Releases are the only way it's delivered.

### Project layout
| | |
|---|---|
| `src/ShowMode.Core` | The engine: snapshot, apply, verify, restore, logging, settings file, self-test. No Windows code, so it's tested on Linux. |
| `src/ShowMode.Windows` | One class per setting (powercfg, powrprof.dll, WMI, registry), pre-show checks, launcher, diagnostics |
| `src/ShowMode.App` | The WPF window |
| `tests/ShowMode.Tests` | Unit tests for the engine using fake settings (`dotnet test`) |
| `tools/probe.ps1` | Read-only probe of the laptop. Run steps are in its header. |
| `probe-results/` | Probe output from the laptop and `FINDINGS.md`, which explains how it shaped the design |
| `TEST-CHECKLIST.md` | Pre-show rehearsal and soak test |

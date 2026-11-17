# Show Mode

A small Windows 11 app that prepares a laptop for a live show (QLC+ lighting,
Multiplay sound) with one button, and puts everything back with another.

**Status: in development.** The full guide (download, what it changes, logs,
recovery, rebuilding) arrives with the first release.

## Step 1: probe the laptop (read-only)

`tools/probe.ps1` checks how this exact laptop and Windows build expose the
settings Show Mode needs. It changes nothing and writes one text file to the
Desktop.

1. Before you start, plug in the ENTTEC DMX USB Pro and open QLC+ and Multiplay
   (so the probe can see the device and the apps' process names).
2. On the laptop, open this repo on GitHub, go to `tools/probe.ps1`, and click
   the **Download raw file** button (the down-arrow icon, top right of the file).
3. Press Start, type `powershell`, right-click **Windows PowerShell** and choose
   **Run as administrator**. Click **Yes**.
4. Paste this and press Enter:

   ```powershell
   powershell -ExecutionPolicy Bypass -File "$env:USERPROFILE\Downloads\probe.ps1"
   ```

   (`-ExecutionPolicy Bypass` applies to this one run only; it changes no setting.)
5. After about a minute it prints the path of a file named
   `showmode-probe-<date>-<time>.txt` on your Desktop. Bring that file back.

# Pre-show rehearsal

Run this on the show laptop with the real rig before trusting Show Mode for a show,
and again after any Show Mode or major Windows update. Tick as you go.

Note the time you start: the log lines are timestamped, so you can match them up afterwards.

## A. Setup (5 min)
- [ ] Windows is fully updated and **restarted**. The app's pre-show check
      "Windows restart" must say *No restart pending*.
- [ ] Charger in. ENTTEC DMX USB Pro plugged in, along with the audio interface or
      PA feed you'll use in the show.
- [ ] Open Show Mode. The banner says **NORMAL** and the title shows the version
      you expect.
- [ ] Pre-show checks: Power green, DMX interface shows a serial number and a COM
      port, Windows restart green.

## B. Dry run (2 min)
- [ ] Close Show Mode and start it with `--dry-run` (see README).
- [ ] Press **Enter Show Mode**. Every item shows ⚠ "Dry run: would set to…" and
      nothing changes. The banner stays **NORMAL**.
- [ ] Close the app.

## C. Self-test (2 min)
- [ ] Start it with `--selftest` and answer **Yes**.
- [ ] The result says **PASSED**. Keep `showmode-selftest-*.txt` from the Desktop.
- [ ] If it says FAILED: press **Export diagnostics** and stop here. Send both files.

## D. Manual cycle (10 min)
- [ ] Start Show Mode normally. Tick **Also turn Wi-Fi off** if you'll use it in the show.
- [ ] Press **Enter Show Mode**. Every item ✔, banner **SHOW MODE** (green).
- [ ] Go through the **Do these by hand** list using the Open buttons, and tick each one.
- [ ] Press **Launch QLC+** and **Launch Multiplay**. Both open (with your show files
      if you set them). Pre-show checks show both running.
- [ ] Fire a few DMX cues and a few sound cues.
- [ ] Unplug the charger for 2 minutes. The laptop keeps running, the screen
      doesn't dim, and the Power check turns amber. Plug it back in.
- [ ] Close Show Mode and open it again. It still says **SHOW MODE**, worked out
      from the snapshot.
- [ ] Press **Back to Normal** → **Yes**. Every item ✔ and the banner says **NORMAL**.
- [ ] Spot-check: Settings → System → Power & battery shows your usual timeouts and
      plan. Wi-Fi is back on. A Windows sound plays again (e.g. plug a USB stick in).

## E. Soak test (60+ min): the real proof
Run this on the day before a show, or at the venue.
- [ ] Show Mode on (**SHOW MODE**, green), QLC+ and Multiplay running with the show loaded.
- [ ] Charger **in**. Close the **lid**.
- [ ] Don't touch anything for **at least 60 minutes**.
- [ ] Without opening the lid, trigger a DMX change if your rig allows it (e.g. a
      QLC+ chaser running on its own, or a cue from the web/remote). Lights still respond.
- [ ] Open the lid:
  - [ ] The screen is on straight away or with a key press, with **no password prompt**.
  - [ ] The banner still says **SHOW MODE** (green), not ATTENTION.
  - [ ] **GO** a DMX cue in QLC+: the lights respond immediately.
  - [ ] **GO** a sound cue in Multiplay: audio plays immediately, with no dropout and no Windows sound.
  - [ ] No notification banner appeared on screen.
- [ ] Export diagnostics, then press Back to Normal.

## F. After the rehearsal
Bring back:
- `showmode-selftest-*.txt` (step C)
- `showmode-diagnostics-*.zip` (step E)
- anything that surprised you, with the time it happened

# Show Mode

A small Windows 11 app that prepares a laptop for a live show (QLC+ lighting,
Multiplay sound) with one button, and puts everything back with another.

**Status: in development.** The full guide (download, what it changes, logs,
recovery, rebuilding) arrives with the first release.

## Step 1: probe the laptop (read-only)

`tools/probe.ps1` checks how this exact laptop and Windows build expose the
settings Show Mode needs. It changes nothing and writes one text file to the
Desktop. See the instructions in the project chat, or the header of the script.

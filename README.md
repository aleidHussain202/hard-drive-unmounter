# Hard Drive Unmounter

A small Windows tool that **force-ejects removable/USB drives that are stuck in use** — when a
background process (Explorer, an indexer, a media/backup app, a service) holds the volume open and
Windows' normal "Safely Remove Hardware" silently refuses.

It ships as a GUI app *and* a CLI, both built on the same tested core engine.

## Escalation ladder

A single command escalates the result from gentle to last resort. Levels 1–3 are **non-destructive
by design** — they never close another process's handles or kill processes, so no stored data is
touched. Level 4 is the user's explicit, opt-in exception.

| Level | Name                  | What it does                                                            |
|-------|-----------------------|-------------------------------------------------------------------------|
| 1     | Safe eject            | Eject when free; otherwise report the offenders and stop.               |
| 2     | Unmount-then-eject    | Lock → unmount the volume, then eject the device.                        |
| 3     | Force unmount + eject | Force the volume off (`FSCTL_UNMOUNT/DISMISS_VOLUME`), then eject. Non-destructive. |
| 4     | Kill blockers + eject | List the programs using the disk, terminate them (admin), then eject. **Can lose unsaved work — always asks.** |

- Only **removable + USB/eSATA** drives are eligible. The **system/boot volume is always refused**,
  even under `--force`.
- Drive scope and levels 3/4 are gated by an explicit confirmation before anything happens.

## GUI

Run `publish/gui/HardDriveUnmounter.exe`. Launches elevated (UAC). Lists your drives; select one and
press **Safe Eject**, **Force Unmount (L3)**, or **Kill blockers (L4)**.

## CLI

```
hdu list                  List drives (removable/USB + status)
hdu apps E:               Show processes holding drive E: open
hdu eject E:              Safe eject; if busy, report and stop (exit 2)
hdu eject E: --level 2    Unmount the volume, then eject
hdu eject E: --force      Force-unmount (non-destructive), then eject
hdu eject E: --kill       List + terminate blocking processes, then eject (needs admin)
hdu eject E: --assume-yes Skip interactive prompts (never auto-runs --kill)
```

Exit codes: `0` ok · `1` failed · `2` busy · `3` cancelled · `4` refused / needs admin.

## Build

```
dotnet build HardDriveUnmounter.sln
dotnet test tests/Core.Tests
dotnet publish src/Gui  -r win-x64 --self-contained -p:PublishSingleFile=true -o publish/gui
dotnet publish src/Cli  -r win-x64 --self-contained -p:PublishSingleFile=true -o publish/cli
```

## Safety

- Admission policy refuses non-removable/USB drives and the OS volume unconditionally.
- No code path closes other processes' file handles (Unlocker-style) or writes/deletes user data.
- Level 4 (terminate processes) is always opt-in with a second confirmation and a data-loss warning.
- If anything fails, the drive is left online and the tool reports the block list — nothing is left
  half-ejected.

## Architecture

```
src/Core   # Win32 P/Invoke + danger-safe core: DriveCatalog, AdmissionPolicy, BusyDetector,
           #   VolumeUnmounter, DeviceRemover, ProcessKiller, DriveEjector
src/Cli    # console entrypoint
src/Gui    # WinForms wrapper over the same Core
tests      # xunit unit tests for the safety-critical logic
```

The CLI and GUI both drive `DriveEjector` in `src/Core`, so they share identical behavior.
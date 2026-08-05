# CLAUDE.md

## What this is

A Windows utility that **force-ejects removable/USB drives stuck in use** — when a background
process holds the volume open and "Safely Remove Hardware" refuses. Ships as a WinForms GUI **and**
a CLI, both driven by one shared core engine.

## Commands

Run from the repo root:

```sh
dotnet build HardDriveUnmounter.sln        # build everything
dotnet test tests/Core.Tests               # unit tests (16, all in Core)
dotnet run --project src/Cli -- list       # run CLI (list / apps X: / eject X:)
dotnet publish src/Cli -c Release -p:PublishSingleFile=true -o publish/cli   # CLI exe
dotnet publish src/Gui -c Release -p:PublishSingleFile=true -o publish/gui   # GUI exe
```

The published GUI binary (`publish/gui/HardDriveUnmounter.exe`) has a `requireAdministrator`
manifest and prompts UAC on launch. The CLI (`publish/cli/hdu.exe`) runs asInvoker; level 4 returns
`AdminRequired` when not elevated.

## Architecture

```
src/Core   # net9.0 classlib — all logic + Win32 P/Invoke. This is where real work happens.
src/Cli    # console entrypoint; parse args, map exit codes, print prompts
src/Gui    # WinForms wrapper; same DriveEjector as the CLI
tests      # xunit for the safety-critical pure logic (AdmissionPolicy, DriveCatalog, models)
```

Core module map:
- `DriveCatalog` — enumerate drives (letters → volume GUID → bus type via
  `IOCTL_STORAGE_QUERY_PROPERTY`, device number via `IOCTL_STORAGE_GET_DEVICE_NUMBER`).
- `AdmissionPolicy` — the gate: **only** removable or USB/eSATA drives; OS volume always refused,
  even under force. Tested; do not weaken.
- `BusyDetector` — two detectors: Restart Manager (process list) + `FSCTL_LOCK_VOLUME` probe
  (authoritative "busy" boolean).
- `VolumeUnmounter` — `FSCTL_LOCK_VOLUME → UNMOUNT_VOLUME → DISMISS_VOLUME` ladder.
- `DeviceRemover` — maps disk number → diskdrive devnode (matches `SPDRP_PHYSICAL_DEVICE_OBJECT_NAME`
  containing `Harddisk{N}`), walks parents for the USBSTOR ancestor, ejects via
  `CM_Request_Device_EjectW`, falls back to `SetupDiCallClassInstaller(DIF_PROPERTYCHANGE,
  DCM_REMOVE_DEVICE)`.
- `ProcessKiller` — level-4 only: `OpenProcess(PROCESS_TERMINATE)` + `TerminateProcess`.
- `DriveEjector` — orchestrates the escalation ladder (Safe→Unmount→Force→Kill) and the confirm
  callbacks.

## The escalation ladder (product invariant)

| Level | Meaning |
|---|---|
| 1 Safe | eject if free, else report offenders and stop (exit 2) |
| 2 Unmount | lock→unmount→eject |
| 3 Force | force-unmount volume (`FSCTL_DISMISS`), then eject — **non-destructive**, always asks |
| 4 Kill | terminate blocking processes (admin), then eject — **can lose unsaved work**, double-gated, never auto-approved even with `--assume-yes` |

**Levels 1–3 must never close another process's handles or kill processes.** That is the
zero-data-loss guarantee. Keep it.

## Conventions & gotchas

- **`DriveInfo` is ambiguous** with `System.IO.DriveInfo` (implicit usings). Both `src/Cli` and
  `src/Gui` use `using DriveInfo = HardDriveUnmounter.Core.DriveInfo;`.
- Core targets `net9.0` (not `-windows`) and **suppresses CA1416** in the csproj — deliberate; this
  is a Windows-only tool. `WindowsPrincipal`/`WindowsIdentity` are used for the elevation check.
- P/Invoke uses `[DllImport]` (not `LibraryImport`) for robustness with these Win32 structs.
  Interop lives in `src/Core/Interop/` (Kernel32, SetupApi, CfgMgr, RestartManager, Storage).
- **Restart Manager often reports nothing on a genuinely busy drive** (service/AV/system handles it
  can't see). The `FSCTL_LOCK_VOLUME` probe is the source of truth for "busy". `apps` shows both.
- Self-contained publish (`--self-contained -r win-x64`) needs to download the WindowsDesktop
  runtime pack and **stalls on slow NuGet here** — default to framework-dependent publish (the
  machine has the .NET 9 runtime). Self-contained is documented in README but not exercised.
- **Physical device ejection has not been exercised in dev** (we refuse to eject the user's real
  drives). Enumeration, busy detection, and safe-eject refusal ARE verified on real hardware
  (C: system excluded; D: busy; E:/F: USB detected). New hardware-verification steps belong in the
  README's Verification section, not here.
- Exit codes (CLI): 0 ok · 1 failed · 2 busy · 3 cancelled · 4 refused/needs admin.

## Safety rules

- Never target the system/boot volume or any fixed/internal disk — `AdmissionPolicy` enforces it.
- Never close remote handles (Unlocker-style) — explicitly out of scope; level 4 kills instead.
- On failure the drive is left online and the block list reported; nothing is left half-ejected.

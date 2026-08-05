---
name: run-hard-drive-unmounter
description: Build, test, and run Hard Drive Unmounter. Use when asked to build the solution, run its unit tests, or drive the hdu CLI (list / apps / eject) to inspect drives or verify a change works.
---

A Windows-only .NET 9 tool that force-ejects removable/USB drives stuck in use. Ships as a
WinForms GUI **and** a CLI, both driven by the same `src/Core` engine. This is a Windows host with
the .NET 9 SDK installed; run everything from the **repo root**
(`C:\Users\Temp\Desktop\Projects\claude-projects\hard-drive-unmounter`).

The **CLI is the agent-driveable surface** — `list` and `apps` are read-only and safe, and they're
how you verify enumeration/detection works. The GUI is interactive-only (see Run (human path)).

## Prerequisites

- Windows + .NET 9 SDK (`dotnet --version` → 9.0.304). Already present here; no install step.

## Setup

No dependency install. `dotnet restore` runs automatically on first build. The machine has the .NET 9
runtime, so **prefer framework-dependent** builds/publishes (self-contained publish stalls on slow
NuGet here).

## Build

```bash
dotnet build HardDriveUnmounter.sln
```

## Run (agent path)

Build first, then drive the CLI. The three subcommands, with real output from this machine:

```bash
dotnet run --project src/Cli -- list
# Drive  Label       FS    Bus     Busy  Target
#   C:   Os11 Pro    NTFS  Unknown no    no
#   D:   New Volume  NTFS  Usb     yes   yes
#   E:   BAQER       NTFS  Usb     no    yes
#   F:   My Passport NTFS  Usb     no    yes
# Target=yes means AdmissionPolicy says the drive is ejectable (removable or USB/eSATA, not system).
```

```bash
dotnet run --project src/Cli -- apps E:        # processes holding E: open + busy status
```

To verify a change to drive detection (bus type, removable flag, busy detection), rebuild and
re-run `list`; the columns map to `DriveInfo`/`AdmissionPolicy` in `src/Core`.

### Eject — only for exercising the eject path

```bash
dotnet run --project src/Cli -- eject E:               # level 1: eject if free, else exit 2
dotnet run --project src/Cli -- eject E: --level 2     # lock → unmount → eject
dotnet run --project src/Cli -- eject E: --force       # level 3 force-unmount (non-destructive, asks)
dotnet run --project src/Cli -- eject E: --kill        # level 4: terminate blockers (admin, always asks)
dotnet run --project src/Cli -- eject E: --assume-yes  # skip prompts (never auto-approves --kill)
```

**Never run `eject` against the user's real drives to "verify" the eject path.** Dev policy is that
enumeration, busy detection, and safe-eject refusal are verified on real hardware; physical
ejection is deliberately **not** exercised. `eject` unmounts a live volume — treat it as
destructive-on-user-data. Use `list`/`apps` for verification instead.

Exit codes: `0` ok · `1` failed · `2` busy · `3` cancelled · `4` refused / needs admin.

## Run (human path)

```bash
dotnet run --project src/Gui                                  # dev — opens the WinForms window
publish/gui/HardDriveUnmounter.exe                            # published binary (elevated, UAC prompt)
```

The GUI is interactive-only (WinForms). An agent shell cannot drive it or screenshot it; there is no
headless/screenshot path. It launches with a `requireAdministrator` manifest, so expect a UAC prompt
(an unelevated agent shell will see the prompt, not the window).

## Test

```bash
dotnet test tests/Core.Tests
```

16 tests pass (AdmissionPolicy, DriveCatalog recognition, models). All in `src/Core`; the CLI/GUI
have no tests of their own. Run `--no-build` after a build for speed.

## Gotchas

- **`DriveInfo` is ambiguous** with `System.IO.DriveInfo` (implicit usings). Both `src/Cli` and
  `src/Gui` use `using DriveInfo = HardDriveUnmounter.Core.DriveInfo;` — keep that alias in any new
  file that touches drive records.
- **A USB external hard disk reports `DRIVE_FIXED`** and `RemovableMedia=false`, yet is ejectable —
  `DriveCatalog` treats a USB/eSATA bus as removable so the GUI shows only the system volume as
  non-removable. Don't "fix" that by trusting `GetDriveTypeW` alone.
- **Restart Manager often reports nothing** on a genuinely busy drive (service/AV/system handles).
  `BusyDetector`'s `FSCTL_LOCK_VOLUME` probe is the source of truth; `apps` shows both.
- **`dotnet run` output** goes to stderr interleaved; pipe `2>&1` when grepping.

## Troubleshooting

- **Build error `CA1416`**: Core targets `net9.0` (not `-windows`) and suppresses CA1416 in its
  csproj on purpose — don't re-enable; this is a Windows-only tool.
- **Self-contained publish hangs** ("Downloading WindowsDesktop runtime pack"): switch to
  framework-dependent: `dotnet publish src/Cli -c Release -p:PublishSingleFile=true -o publish/cli`.

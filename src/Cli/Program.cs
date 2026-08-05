using HardDriveUnmounter.Core;
using DriveInfo = HardDriveUnmounter.Core.DriveInfo;

namespace HardDriveUnmounter.Cli;

internal static class Program
{
    private const int ExitOk = 0;
    private const int ExitFailed = 1;
    private const int ExitBusy = 2;
    private const int ExitCancelled = 3;
    private const int ExitRefused = 4;

    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        if (args.Length == 0 || args[0] is "help" or "-h" or "--help" or "/?")
        {
            PrintUsage();
            return ExitOk;
        }

        return args[0].ToLowerInvariant() switch
        {
            "list" => List(),
            "apps" => Apps(args),
            "eject" => Eject(args),
            _ => Unknown(args[0]),
        };
    }

    private static int List()
    {
        IReadOnlyList<DriveInfo> drives = DriveCatalog.Enumerate();
        if (drives.Count == 0)
        {
            Console.WriteLine("No drives found.");
            return ExitOk;
        }

        Console.WriteLine("Drive  Label                      FS         Bus          Busy  Target");
        foreach (var d in drives)
        {
            bool target = AdmissionPolicy.CanTarget(d, out _);
            bool busy = target && BusyDetector.IsBusy(d);
            Console.WriteLine(
                $"  {d.Letter}:   {Pad(d.Label ?? "-", 25)} {Pad(d.FileSystem ?? "-", 10)} " +
                $"{Pad(d.BusType.ToString(), 11)} {YesNo(busy)}     {YesNo(target)}");
        }
        return ExitOk;
    }

    private static int Apps(string[] args)
    {
        if (!TryParseLetter(args, 1, out char letter))
            return ExitFailed;

        DriveInfo? drive = FindDrive(letter);
        if (drive is null)
        {
            Console.Error.WriteLine($"No drive {letter}: found.");
            return ExitFailed;
        }

        IReadOnlyList<BlockingProcess> blockers = BusyDetector.FindBlockers(drive);
        bool locked = BusyDetector.ProbeLocked(drive);

        if (blockers.Count > 0)
        {
            Console.WriteLine($"Processes using {letter}:");
            foreach (var p in blockers)
                Console.WriteLine($"  {p}");
        }
        else if (locked)
        {
            Console.WriteLine($"The volume refuses a lock ({letter}: is in use) but no process could be identified via Restart Manager.");
            Console.WriteLine("It may be held by a service, antivirus, or system component that Restart Manager does not report.");
        }
        else
        {
            Console.WriteLine($"Nothing is holding {letter}: open.");
        }

        Console.WriteLine();
        Console.WriteLine(locked ? $"{letter}: is BUSY (volume lock refused)." : $"{letter}: is free (volume lock succeeded).");
        return ExitOk;
    }

    private static int Eject(string[] args)
    {
        if (!TryParseLetter(args, 1, out char letter))
            return ExitFailed;

        ForceMode mode = ParseMode(args);
        bool assumeYes = args.Contains("--assume-yes", StringComparer.OrdinalIgnoreCase);

        DriveInfo? drive = FindDrive(letter);
        if (drive is null)
        {
            Console.Error.WriteLine($"No drive {letter}: found.");
            return ExitFailed;
        }

        var outcome = DriveEjector.Eject(drive, mode, (kind, blockers) => Confirm(kind, blockers, assumeYes));
        Console.WriteLine(outcome.Message);

        return outcome.Outcome switch
        {
            OverallOutcome.Ejected => ExitOk,
            OverallOutcome.BusyNotTouched => ExitBusy,
            OverallOutcome.Cancelled => ExitCancelled,
            OverallOutcome.Refused or OverallOutcome.AdminRequired => ExitRefused,
            _ => ExitFailed,
        };
    }

    private static ForceMode ParseMode(string[] args)
    {
        int level = GetLevel(args); // 0 = none, else 2..4
        if (args.Contains("--kill", StringComparer.OrdinalIgnoreCase) || level == 4)
            return ForceMode.Kill;
        if (args.Contains("--force", StringComparer.OrdinalIgnoreCase) || level == 3)
            return ForceMode.Force;
        if (level == 2)
            return ForceMode.Unmount;
        return ForceMode.Safe;
    }

    private static int GetLevel(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--level", StringComparison.OrdinalIgnoreCase))
            {
                _ = int.TryParse(args[i + 1], out int value);
                return value;
            }
        }
        return 0;
    }

    private static bool Confirm(ConfirmKind kind, IReadOnlyList<BlockingProcess> blockers, bool assumeYes)
    {
        if (kind == ConfirmKind.Level4KillConfirm)
        {
            // Never auto-approve terminating processes, even with --assume-yes.
            Console.WriteLine();
            Console.WriteLine("The following processes are using the drive:");
            foreach (var p in blockers)
                Console.WriteLine($"  - {p}");
            Console.WriteLine();
            Console.WriteLine("Terminating them can LOSE UNSAVED WORK in those programs.");
            Console.Write("Terminate these processes and force-eject? [y/N] ");
            return ReadYes();
        }

        if (assumeYes)
            return true;
        Console.WriteLine();
        Console.WriteLine("This will force-unmount the volume (non-destructive: stored data is not touched)");
        Console.Write("and then eject the device. Proceed? [y/N] ");
        return ReadYes();
    }

    private static bool ReadYes()
    {
        string? line = Console.ReadLine();
        return line is not null && (line.Trim().Equals("y", StringComparison.OrdinalIgnoreCase) ||
                                    line.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase));
    }

    private static int Unknown(string command)
    {
        Console.Error.WriteLine($"Unknown command '{command}'.");
        PrintUsage();
        return ExitFailed;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Hard Drive Unmounter - force-eject removable/USB drives stuck in use.");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  hdu list                  List drives (removable/USB + status)");
        Console.WriteLine("  hdu apps E:               Show processes holding drive E: open");
        Console.WriteLine("  hdu eject E:              Safe eject; if busy, report and stop (exit 2)");
        Console.WriteLine("  hdu eject E: --level 2    Unmount the volume, then eject");
        Console.WriteLine("  hdu eject E: --force      Force-unmount (non-destructive), then eject");
        Console.WriteLine("  hdu eject E: --kill       List + terminate blocking processes, then eject (admin)");
        Console.WriteLine("  hdu eject E: --assume-yes Skip interactive prompts (except --kill)");
        Console.WriteLine();
        Console.WriteLine("Exit codes: 0 ok, 1 failed, 2 busy, 3 cancelled, 4 refused / needs admin.");
    }

    private static bool TryParseLetter(string[] args, int index, out char letter)
    {
        letter = '\0';
        if (args.Length <= index)
        {
            Console.Error.WriteLine("Missing drive letter, e.g. 'hdu eject E:'.");
            return false;
        }
        string raw = args[index];
        if (raw.Length == 0 || !char.IsLetter(raw[0]))
        {
            Console.Error.WriteLine($"'{raw}' is not a drive letter.");
            return false;
        }
        letter = char.ToUpperInvariant(raw[0]);
        return true;
    }

    private static DriveInfo? FindDrive(char letter)
    {
        foreach (var d in DriveCatalog.Enumerate())
            if (d.Letter == letter)
                return d;
        return null;
    }

    private static string Pad(string s, int width) =>
        s.Length >= width ? s : s.PadRight(width);

    private static string YesNo(bool value) => value ? "yes" : "no ";
}
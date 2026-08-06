using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardDriveUnmounter.Core;
using DriveInfo = HardDriveUnmounter.Core.DriveInfo;

namespace HardDriveUnmounter.Gui.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly Func<ConfirmKind, IReadOnlyList<BlockingProcess>, bool> _confirm;

    public MainViewModel(Func<ConfirmKind, IReadOnlyList<BlockingProcess>, bool> confirm)
    {
        _confirm = confirm;
        IsAdmin = IsAdministrator();
    }

    public ObservableCollection<DriveRowViewModel> Drives { get; } = new();

    public bool IsAdmin { get; }
    public string AdminText => IsAdmin ? "Elevated" : "Not elevated";
    public string AdminHint => IsAdmin
        ? "Running elevated — all eject levels are available."
        : "Not elevated — 'Kill blockers' is disabled. Restart the app as Administrator.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EjectSafeCommand))]
    [NotifyCanExecuteChangedFor(nameof(EjectUnmountCommand))]
    [NotifyCanExecuteChangedFor(nameof(EjectForceCommand))]
    [NotifyCanExecuteChangedFor(nameof(EjectKillCommand))]
    private DriveRowViewModel? _selectedDrive;

    partial void OnSelectedDriveChanged(DriveRowViewModel? value)
        => value?.RefreshBlockers();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EjectSafeCommand))]
    [NotifyCanExecuteChangedFor(nameof(EjectUnmountCommand))]
    [NotifyCanExecuteChangedFor(nameof(EjectForceCommand))]
    [NotifyCanExecuteChangedFor(nameof(EjectKillCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusText = "Ready.";

    [ObservableProperty]
    private string? _bannerTitle;

    [ObservableProperty]
    private string? _bannerMessage;

    [ObservableProperty]
    private bool _hasBanner;

    [ObservableProperty]
    private bool _bannerIsSuccess;

    [ObservableProperty]
    private bool _bannerIsWarning;

    [ObservableProperty]
    private bool _bannerIsError;

    public bool CanEject => SelectedDrive is { IsTargetable: true } && !IsBusy;
    public bool CanKill => CanEject && IsAdmin;

    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            IsBusy = true;
            HideBanner();
            StatusText = "Refreshing drives…";

            // Enumeration + per-drive busy probe run off the UI thread; only the
            // ObservableCollection mutation happens back on the UI thread (await continuation).
            var rows = await Task.Run(() =>
            {
                IReadOnlyList<DriveInfo> drives = DriveCatalog.Enumerate();
                var result = new List<DriveRowViewModel>(drives.Count);
                foreach (var d in drives)
                {
                    var row = new DriveRowViewModel(d);
                    if (row.IsTargetable)
                        row.RefreshBlockers(); // busy computed at refresh time, as in the old GUI
                    result.Add(row);
                }
                return result;
            });

            string? previousLetter = SelectedDrive?.Letter;
            Drives.Clear();
            foreach (var r in rows)
                Drives.Add(r);

            SelectedDrive = previousLetter is null
                ? null
                : rows.FirstOrDefault(r => r.Letter == previousLetter);

            StatusText = rows.Count == 0
                ? "No drives found."
                : $"{rows.Count} drive(s). Select a drive to inspect or eject it.";
        }
        catch (Exception ex)
        {
            StatusText = "Enumeration failed: " + ex.Message;
            ShowBanner("Enumeration failed", ex.Message, BannerKind.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanEject))]
    private Task EjectSafeAsync() => RunEjectAsync(ForceMode.Safe);

    [RelayCommand(CanExecute = nameof(CanEject))]
    private Task EjectUnmountAsync() => RunEjectAsync(ForceMode.Unmount);

    [RelayCommand(CanExecute = nameof(CanEject))]
    private Task EjectForceAsync() => RunEjectAsync(ForceMode.Force);

    [RelayCommand(CanExecute = nameof(CanKill))]
    private Task EjectKillAsync() => RunEjectAsync(ForceMode.Kill);

    [RelayCommand]
    private void RefreshBlockers()
    {
        if (SelectedDrive is null) return;
        SelectedDrive.RefreshBlockers();
        StatusText = SelectedDrive.BusySummaryText;
    }

    [RelayCommand]
    private void CopyDetails()
    {
        var d = SelectedDrive;
        if (d is null) return;
        var text = $"{d.Letter}\t{d.DisplayName}\t{d.FileSystem}\t{d.BusTypeText}\t" +
                   $"Removable={d.RemovableText}\tDevice#={d.DeviceNumberText}\t{d.VolumeGuid}\t{d.MountPoint}";
        Clipboard.SetText(text);
        StatusText = "Drive details copied to the clipboard.";
    }

    private async Task RunEjectAsync(ForceMode mode)
    {
        var drive = SelectedDrive?.Drive;
        if (drive is null) return;

        IsBusy = true;
        HideBanner();
        StatusText = mode switch
        {
            ForceMode.Kill => "Terminating blockers and ejecting…",
            ForceMode.Force => "Force-unmounting and ejecting…",
            ForceMode.Unmount => "Unmounting and ejecting…",
            _ => "Ejecting…",
        };
        try
        {
            // DriveEjector blocks (unmount retries, P/Invoke); run it off the UI thread.
            // Its confirm callback is synchronous and marshals back to the UI thread internally.
            var outcome = await Task.Run(() => DriveEjector.Eject(drive, mode, _confirm));
            StatusText = outcome.Message;
            ShowOutcomeBanner(outcome);
            if (outcome.Outcome == OverallOutcome.Ejected)
                await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText = "Eject failed: " + ex.Message;
            ShowBanner("Eject failed", ex.Message, BannerKind.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ShowOutcomeBanner(EjectOutcome outcome)
    {
        var (title, kind) = outcome.Outcome switch
        {
            OverallOutcome.Ejected => ("Ejected", BannerKind.Success),
            OverallOutcome.BusyNotTouched => ("Drive is in use", BannerKind.Warning),
            OverallOutcome.Cancelled => ("Cancelled", BannerKind.Warning),
            OverallOutcome.Refused => ("Refused", BannerKind.Warning),
            OverallOutcome.AdminRequired => ("Admin required", BannerKind.Warning),
            _ => ("Failed", BannerKind.Error),
        };
        ShowBanner(title, outcome.Message, kind);
    }

    private enum BannerKind { Success, Warning, Error }

    private void ShowBanner(string title, string message, BannerKind kind)
    {
        BannerTitle = title;
        BannerMessage = message;
        BannerIsSuccess = kind == BannerKind.Success;
        BannerIsWarning = kind == BannerKind.Warning;
        BannerIsError = kind == BannerKind.Error;
        HasBanner = true;
    }

    private void HideBanner()
    {
        HasBanner = false;
    }

    private static bool IsAdministrator()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        var principal = new System.Security.Principal.WindowsPrincipal(identity);
        return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }
}

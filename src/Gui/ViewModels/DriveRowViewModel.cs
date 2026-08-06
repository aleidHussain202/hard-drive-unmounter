using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using HardDriveUnmounter.Core;
using DriveInfo = HardDriveUnmounter.Core.DriveInfo;

namespace HardDriveUnmounter.Gui.ViewModels;

/// <summary>Presentation row for the drive list; wraps a <see cref="Core.DriveInfo"/>.</summary>
public partial class DriveRowViewModel : ObservableObject
{
    public DriveInfo Drive { get; }
    public bool IsTargetable { get; }
    public string RefusalReasonText { get; }

    public DriveRowViewModel(DriveInfo drive)
    {
        Drive = drive;
        IsTargetable = AdmissionPolicy.CanTarget(drive, out var reason);
        RefusalReasonText = reason switch
        {
            RefusalReason.SystemVolume => "System volume — always refused",
            RefusalReason.NotRemovable => "Not a removable/USB drive",
            RefusalReason.UnknownDrive => "Drive not recognized",
            _ => "Not eligible",
        };
    }

    public string Letter => $"{Drive.Letter}:";
    public string DisplayName => Drive.DisplayName;
    public string Label => Drive.Label ?? "(no label)";
    public string FileSystem => Drive.FileSystem ?? "-";
    public string BusTypeText => Drive.BusType.ToString();
    public string DeviceNumberText => Drive.DeviceNumber < 0 ? "-" : Drive.DeviceNumber.ToString();
    public string VolumeGuid => Drive.VolumeGuid;
    public string MountPoint => Drive.MountPoint;
    public string RemovableText => Drive.IsRemoveable ? "yes" : "no";
    public string SystemVolumeText => Drive.IsSystemVolume ? "yes" : "no";
    public string EligibilityText => IsTargetable ? "Eligible — removable/USB drive" : RefusalReasonText;

    public ObservableCollection<BlockingProcess> Blockers { get; } = new();

    [ObservableProperty]
    private bool _isBusy;

    public string BusyChipText => IsBusy ? "Busy" : "Free";

    public string BusySummaryText => !IsTargetable
        ? "Not ejectable"
        : IsBusy
            ? Blockers.Count > 0 ? $"In use by {Blockers.Count} process(es)" : "Busy (locked volume)"
            : "Free — should eject cleanly";

    /// <summary>Re-queries the blocking-process list and the lock probe. Read-only; safe to call often.</summary>
    public void RefreshBlockers()
    {
        Blockers.Clear();
        if (!IsTargetable)
        {
            IsBusy = false;
            return;
        }

        IReadOnlyList<BlockingProcess> blockers = BusyDetector.FindBlockers(Drive);
        foreach (var p in blockers)
            Blockers.Add(p);
        IsBusy = BusyDetector.ProbeLocked(Drive) || blockers.Count > 0;
        OnPropertyChanged(nameof(BusySummaryText));
        OnPropertyChanged(nameof(BusyChipText));
    }
}

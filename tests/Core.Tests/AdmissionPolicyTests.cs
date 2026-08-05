using HardDriveUnmounter.Core;
using Xunit;

namespace HardDriveUnmounter.Core.Tests;

public class AdmissionPolicyTests
{
    private static DriveInfo Drive(DriveBusType bus, bool removable = false, bool isSystem = false) =>
        new('E', "E:\\", "", "Test", "NTFS", bus, removable, 0, isSystem);

    [Theory]
    [InlineData(DriveBusType.Usb, false)]
    [InlineData(DriveBusType.ESata, false)]
    [InlineData(DriveBusType.Unknown, true)] // removable flag alone is enough
    public void Accepts_Removable_Or_UsbEsata_Bus(DriveBusType bus, bool removable)
    {
        var d = Drive(bus, removable);
        Assert.True(AdmissionPolicy.CanTarget(d, out var reason));
        Assert.Null(reason);
    }

    [Fact]
    public void Refuses_SystemVolume_EvenIfRemovable()
    {
        var d = Drive(DriveBusType.Usb, removable: true, isSystem: true);
        Assert.False(AdmissionPolicy.CanTarget(d, out var reason));
        Assert.Equal(RefusalReason.SystemVolume, reason);
    }

    [Theory]
    [InlineData(DriveBusType.Ata)]
    [InlineData(DriveBusType.Nvme)]
    [InlineData(DriveBusType.Sata)]
    [InlineData(DriveBusType.Unknown)]
    public void Refuses_Fixed_NonRemovable_Disks(DriveBusType bus)
    {
        var d = Drive(bus, removable: false);
        Assert.False(AdmissionPolicy.CanTarget(d, out var reason));
        Assert.Equal(RefusalReason.NotRemovable, reason);
    }
}

public class DriveCatalogPolicyTests
{
    [Theory]
    [InlineData(DriveBusType.Usb, true)]
    [InlineData(DriveBusType.ESata, true)]
    [InlineData(DriveBusType.Ata, false)]
    [InlineData(DriveBusType.Nvme, false)]
    [InlineData(DriveBusType.Sata, false)]
    public void RecognizedTarget_MatchesBus(DriveBusType bus, bool expected)
    {
        var d = new DriveInfo('E', "E:\\", "", null, null, bus, IsRemoveable: false, 0, false);
        Assert.Equal(expected, DriveCatalog.IsRecognizedTarget(d));
    }

    [Fact]
    public void RecognizedTarget_HonorsRemovableFlag()
    {
        var d = new DriveInfo('E', "E:\\", "", null, null, DriveBusType.Unknown, IsRemoveable: true, 0, false);
        Assert.True(DriveCatalog.IsRecognizedTarget(d));
    }
}

public class DriveModelTests
{
    [Fact]
    public void DisplayName_UsesLabel()
    {
        var d = new DriveInfo('F', "F:\\", "", "DATA", "exFAT", DriveBusType.Usb, true, 1, false);
        Assert.Equal("F: DATA", d.DisplayName);
    }

    [Fact]
    public void DisplayName_FallsBackWhenNoLabel()
    {
        var d = new DriveInfo('F', "F:\\", "", null, "exFAT", DriveBusType.Usb, true, 1, false);
        Assert.Equal("F: (no label)", d.DisplayName);
    }
}
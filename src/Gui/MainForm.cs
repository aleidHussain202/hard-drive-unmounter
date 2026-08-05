using HardDriveUnmounter.Core;
using DriveInfo = HardDriveUnmounter.Core.DriveInfo;

namespace HardDriveUnmounter.Gui;

public class MainForm : Form
{
    private readonly DataGridView _grid;
    private readonly Label _status;

    public MainForm()
    {
        Text = "Hard Drive Unmounter";
        Width = 760;
        Height = 420;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            RowHeadersVisible = false,
        };

        _status = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 34,
            Padding = new Padding(8),
            TextAlign = ContentAlignment.MiddleLeft,
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 46,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(6, 6, 6, 4),
        };

        AddButton(buttons, "Refresh", (_, _) => RefreshDrives());
        AddButton(buttons, "Safe Eject", (_, _) => Eject(ForceMode.Safe));
        AddButton(buttons, "Force Unmount (L3)", (_, _) => Eject(ForceMode.Force));
        AddButton(buttons, "Kill blockers (L4)", (_, _) => Eject(ForceMode.Kill));

        var top = new Panel { Dock = DockStyle.Fill };
        top.Controls.Add(_grid);

        Controls.Add(_status);
        Controls.Add(buttons);
        Controls.Add(top);

        RefreshDrives();
    }

    private static void AddButton(FlowLayoutPanel panel, string text, EventHandler onClick)
    {
        var b = new Button { Text = text, AutoSize = true, Margin = new Padding(4), UseVisualStyleBackColor = true };
        b.Click += onClick;
        panel.Controls.Add(b);
    }

    private void RefreshDrives()
    {
        try
        {
            IReadOnlyList<DriveInfo> drives = DriveCatalog.Enumerate();
            _grid.Rows.Clear();
            _grid.Columns.Clear();

            _grid.Columns.Add("Letter", "Drive");
            _grid.Columns.Add("Label", "Label");
            _grid.Columns.Add("FS", "File system");
            _grid.Columns.Add("Bus", "Bus");
            _grid.Columns.Add("Removable", "Removable");
            _grid.Columns.Add("Busy", "Busy");
            _grid.Columns.Add("Eligible", "Eligible");

            foreach (var d in drives)
            {
                bool target = AdmissionPolicy.CanTarget(d, out _);
                bool busy = target && BusyDetector.IsBusy(d);
                int i = _grid.Rows.Add(
                    $"{d.Letter}:",
                    d.Label ?? "-",
                    d.FileSystem ?? "-",
                    d.BusType.ToString(),
                    YesNo(d.IsRemoveable),
                    YesNo(busy),
                    YesNo(target));
                _grid.Rows[i].Tag = d;
                if (!target)
                    _grid.Rows[i].DefaultCellStyle.ForeColor = Color.Gray;
            }

            _status.Text = drives.Count == 0
                ? "No drives found."
                : $"{drives.Count} drive(s). Select a removable/USB drive and press an eject button.";
        }
        catch (Exception ex)
        {
            _status.Text = "Enumeration failed: " + ex.Message;
        }
    }

    private void Eject(ForceMode mode)
    {
        DriveInfo? drive = SelectedDrive();
        if (drive is null)
        {
            MessageBox.Show(this, "Select a drive row first.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var outcome = DriveEjector.Eject(drive, mode, Confirm);
        MessageBox.Show(this, outcome.Message, Text, MessageBoxButtons.OK, OutcomeIcon(outcome.Outcome));

        if (outcome.Outcome == OverallOutcome.Ejected)
            RefreshDrives();
    }

    private bool Confirm(ConfirmKind kind, IReadOnlyList<BlockingProcess> blockers)
    {
        if (kind == ConfirmKind.Level4KillConfirm)
        {
            var lines = string.Join(Environment.NewLine, blockers.Select(p => "  - " + p));
            var msg = $"The following processes are using the drive:{Environment.NewLine}{lines}{Environment.NewLine}{Environment.NewLine}" +
                      "Terminating them can LOSE UNSAVED WORK in those programs." + Environment.NewLine +
                      "Terminate and force-eject?";
            return MessageBox.Show(this, msg, "Kill blocking processes", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        var prompt = "This will force-unmount the volume (non-destructive: stored data is not touched) and then eject the device."
                     + Environment.NewLine + "Proceed?";
        return MessageBox.Show(this, prompt, "Force eject", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }

    private static MessageBoxIcon OutcomeIcon(OverallOutcome outcome) => outcome switch
    {
        OverallOutcome.Ejected => System.Windows.Forms.MessageBoxIcon.Information,
        OverallOutcome.Cancelled => System.Windows.Forms.MessageBoxIcon.Warning,
        OverallOutcome.Refused or OverallOutcome.AdminRequired => System.Windows.Forms.MessageBoxIcon.Warning,
        _ => System.Windows.Forms.MessageBoxIcon.Error,
    };

    private DriveInfo? SelectedDrive()
    {
        if (_grid.SelectedRows.Count == 0)
            return null;
        var row = _grid.SelectedRows[0];
        return row.Tag as DriveInfo;
    }

    private static string YesNo(bool value) => value ? "yes" : "no";
}
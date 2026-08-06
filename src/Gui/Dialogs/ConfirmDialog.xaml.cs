using System.Windows;
using HardDriveUnmounter.Core;

namespace HardDriveUnmounter.Gui.Dialogs;

/// <summary>Themed Yes/No confirmation for the L3 (force-unmount) and L4 (kill) gates.</summary>
public partial class ConfirmDialog : Window
{
    public bool Confirmed { get; private set; }

    private ConfirmDialog(string heading, string message, string confirmText,
        IReadOnlyList<BlockingProcess> blockers, string? warning, bool isDanger)
    {
        InitializeComponent();
        Heading.Text = heading;
        Message.Text = message;
        ConfirmButton.Content = confirmText;
        ConfirmButton.Style = (Style)FindResource(isDanger ? "DangerButtonStyle" : "AccentButtonStyle");
        WarningText.Text = warning ?? string.Empty;
        WarningText.Visibility = string.IsNullOrEmpty(warning) ? Visibility.Collapsed : Visibility.Visible;
        BlockerList.ItemsSource = blockers;
        BlockerList.Visibility = blockers.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Shows the dialog modally over <paramref name="owner"/> and returns whether the user confirmed.</summary>
    public static bool Show(Window owner, ConfirmKind kind, IReadOnlyList<BlockingProcess> blockers)
    {
        var (heading, message, confirmText, warning, isDanger) = kind switch
        {
            ConfirmKind.Level4KillConfirm => (
                "Kill blocking processes",
                "The following processes are using the drive:",
                "Terminate & eject",
                "Terminating them can LOSE UNSAVED WORK in those programs.",
                true),
            _ => (
                "Force eject",
                "This will force-unmount the volume (non-destructive: stored data is not touched) and then eject the device.",
                "Force eject",
                (string?)null,
                false),
        };

        var dialog = new ConfirmDialog(heading, message, confirmText, blockers, warning, isDanger)
        {
            Owner = owner,
        };
        dialog.ShowDialog();
        return dialog.Confirmed;
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        Confirmed = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}

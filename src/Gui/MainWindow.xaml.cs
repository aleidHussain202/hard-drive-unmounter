using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HardDriveUnmounter.Core;
using HardDriveUnmounter.Gui.Dialogs;
using HardDriveUnmounter.Gui.ViewModels;

namespace HardDriveUnmounter.Gui;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel(Confirm);
        DataContext = _vm;
        _vm.RefreshCommand.Execute(null);
    }

    /// <summary>
    /// Called by <see cref="DriveEjector"/> on the background thread during an eject. The
    /// confirmation dialog must render on the UI thread, so marshal the call and block until
    /// the user answers. No deadlock as long as the UI thread never blocks on the eject task.
    /// </summary>
    private bool Confirm(ConfirmKind kind, IReadOnlyList<BlockingProcess> blockers)
        => Dispatcher.Invoke(() => ConfirmDialog.Show(this, kind, blockers));

    private void DriveList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm.SelectedDrive is { IsTargetable: true } && !_vm.IsBusy)
            _vm.EjectSafeCommand.Execute(null);
    }

    /// <summary>Select the row under the mouse when opening the context menu, so the menu
    /// commands act on the drive that was right-clicked.</summary>
    private void DriveList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        var item = FindAncestor<ListViewItem>(source);
        if (item is not null)
            item.IsSelected = true;
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}

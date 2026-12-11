using Toucan.Avalonia.ViewModels;

namespace Toucan.Avalonia.Views.Dialogs;

/// <summary>Review of what syncing from the compared project would take. Closes when the user applies or cancels.</summary>
public partial class CompareSyncDialog : DialogWindow
{
    public CompareSyncDialog() => InitializeComponent();

    public CompareSyncDialog(CompareSyncViewModel vm) : this()
    {
        DataContext = vm;
        vm.CloseRequested += (_, _) => Close();
    }
}

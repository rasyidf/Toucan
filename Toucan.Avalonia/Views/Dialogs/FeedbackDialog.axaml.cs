using Avalonia.Controls;
using Toucan.Avalonia.ViewModels;

namespace Toucan.Avalonia.Views.Dialogs;

/// <summary>Send Feedback: closes once the pre-filled issue opened in the browser.</summary>
public partial class FeedbackDialog : DialogWindow
{
    public FeedbackDialog() => InitializeComponent();

    public FeedbackDialog(FeedbackViewModel vm) : this()
    {
        ArgumentNullException.ThrowIfNull(vm);
        DataContext = vm;
        CancelButton.Click += (_, _) => Close();
        vm.Submitted += (_, _) => Close();
        ShowDiagnosticsRow(vm.IncludeDiagnostics);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FeedbackViewModel.IncludeDiagnostics)) ShowDiagnosticsRow(vm.IncludeDiagnostics);
        };
    }

    /// <summary>A hidden preview still holds its star row; Auto lets the details box take that height instead.</summary>
    private void ShowDiagnosticsRow(bool show) =>
        Body.RowDefinitions[3].Height = show ? new GridLength(1.6, GridUnitType.Star) : GridLength.Auto;
}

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
    }
}

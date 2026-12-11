using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.Services;
using Toucan.Avalonia.ViewModels;
using Toucan.Avalonia.Views;
using Toucan.Core.Models;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// The Start screen's tips say which editing workflow is on and switch to the other one, and Dismiss hides them for
/// good.
/// </summary>
public sealed class StartTipsTests
{
    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaFact]
    public void TheTipsOfferTheOtherWorkflowAndSwitchToIt()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        var previous = PanelService.Instance.Workflow;
        var window = new MainWindow(vm, host.Services.GetRequiredService<StatusBarViewModel>()) { Width = 1280, Height = 800 };
        try
        {
            vm.SetWorkflow(WorkflowMode.Direct);
            window.Show();

            var usePipelined = Named<Button>(window, "UsePipelinedTip");
            var useDirect = Named<Button>(window, "UseDirectTip");
            Assert.True(usePipelined.IsEffectivelyVisible);
            Assert.False(useDirect.IsEffectivelyVisible);

            usePipelined.Command!.Execute(null);
            Assert.Equal(WorkflowMode.Pipelined, PanelService.Instance.Workflow);
            Assert.True(useDirect.IsEffectivelyVisible);
            Assert.False(usePipelined.IsEffectivelyVisible);

            useDirect.Command!.Execute(null);
            Assert.Equal(WorkflowMode.Direct, PanelService.Instance.Workflow);
        }
        finally
        {
            window.Close();
            vm.SetWorkflow(previous);
        }
    }

    [AvaloniaFact]
    public void DismissingTheTipsHidesThemAndIsRemembered()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        var window = new MainWindow(vm, host.Services.GetRequiredService<StatusBarViewModel>()) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            var tips = Named<Border>(window, "StartTips");
            Assert.True(tips.IsEffectivelyVisible);

            vm.DismissStartTipsCommand.Execute(null);

            Assert.False(tips.IsEffectivelyVisible);
            Assert.True(vm.AppOptions.StartTipsDismissed);
            Assert.False(host.CreateViewModel().StartTipsVisible);
        }
        finally
        {
            window.Close();
        }
    }
}

using Avalonia.Headless.XUnit;
using Toucan.Avalonia.Services;
using Toucan.Avalonia.ViewModels;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// Editor placeholder features (scoped to {{ }}): an inline warning when a target drops a source placeholder (toggleable),
/// and a gesture that renames a {{token}} across every language of a key as one undo step.
/// </summary>
public class PlaceholderEditingTests
{
    private const string En = """{"greeting": "Hi {{name}}, you have {{count}} items"}""";
    private const string Fr = """{"greeting": "Bonjour {{name}}"}""";

    private static async Task<(TestHost Host, MainWindowViewModel Vm)> Open(string name)
    {
        var host = new TestHost();
        var folder = host.CreateJsonProject(name, ("en", En), ("fr", Fr));
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(folder);
        vm.ProjectSettings!.PrimaryLanguage = "en";
        return (host, vm);
    }

    private static TranslationItemViewModel Row(MainWindowViewModel vm, string lang) =>
        vm.PagingController.Data.Single(g => g.Namespace == "greeting").Translations.Single(t => t.Language == lang);

    private static string Mismatch(TranslationItemViewModel row)
    {
        row.RefreshInlineValidation();
        return Assert.Single(row.InlineIssues, issue => issue.RuleId == "placeholder-mismatch").Message;
    }

    private static void AssertNoMismatch(TranslationItemViewModel row)
    {
        row.RefreshInlineValidation();
        Assert.DoesNotContain(row.InlineIssues, issue => issue.RuleId == "placeholder-mismatch");
    }

    [AvaloniaFact]
    public async Task ChangedBracesProduceOneFindingWithBothTokens()
    {
        var (host, vm) = await Open("changed-braces");
        using (host)
        {
            var fr = Row(vm, "fr");
            fr.Value = "Bonjour {{name}}, {count} éléments";
            var message = Mismatch(fr);
            Assert.Contains("Missing: {{count}}", message);
            Assert.Contains("Unexpected: {count}", message);
        }
    }

    [AvaloniaFact]
    public async Task TargetMissingASourcePlaceholderIsFlagged()
    {
        PanelService.Instance.ShowPlaceholderWarnings = true;
        var (host, vm) = await Open("warn");
        using (host)
        {
            var fr = Row(vm, "fr"); // "Bonjour {{name}}" — missing {{count}}
            var message = Mismatch(fr);
            Assert.Contains("{{count}}", message);
            Assert.DoesNotContain("{{name}}", message);
            AssertNoMismatch(Row(vm, "en"));
        }
    }

    [AvaloniaFact]
    public async Task AddingTheMissingPlaceholderClearsTheWarning()
    {
        PanelService.Instance.ShowPlaceholderWarnings = true;
        var (host, vm) = await Open("warn-clear");
        using (host)
        {
            var fr = Row(vm, "fr");
            Assert.Contains("{{count}}", Mismatch(fr));

            fr.Value = "Bonjour {{name}}, vous avez {{count}} éléments";
            AssertNoMismatch(fr);
        }
    }

    [AvaloniaFact]
    public async Task TheWarningIsToggleable()
    {
        var (host, vm) = await Open("warn-toggle");
        using (host)
        {
            var fr = Row(vm, "fr");

            PanelService.Instance.ShowPlaceholderWarnings = false;
            AssertNoMismatch(fr);
            PanelService.Instance.ShowPlaceholderWarnings = true;
            Assert.Contains("{{count}}", Mismatch(fr));
        }
    }

    // ── linked rename ──

    [AvaloniaFact]
    public async Task RenameUndoAndRedoKeepWarningsInSyncWithTheSource()
    {
        var (host, vm) = await Open("rename-context");
        using (host)
        {
            var target = Row(vm, "fr");
            vm.RenamePlaceholderAcrossLanguages("greeting", "{{name}}", "{{username}}");
            Assert.Contains("{{username}}", target.SourceText);
            Assert.DoesNotContain("{{name}}", Mismatch(target));
            Assert.Contains("{{count}}", Mismatch(target));

            vm.UndoCommand.Execute(null);
            Assert.Contains("{{name}}", target.SourceText);
            Assert.DoesNotContain("{{name}}", Mismatch(target));

            vm.RedoCommand.Execute(null);
            Assert.Contains("{{username}}", target.SourceText);
            Assert.DoesNotContain("{{name}}", Mismatch(target));
        }
    }

    [AvaloniaFact]
    public async Task EditingTheSourceUpdatesTargetWarningsBeforeSave()
    {
        var (host, vm) = await Open("edit-source-context");
        using (host)
        {
            var target = Row(vm, "fr");
            Row(vm, "en").Value = "Hello {{city}}";
            Assert.Equal("Hello {{city}}", target.SourceText);
            Assert.Contains("{{city}}", Mismatch(target));
            vm.FlushPendingEdits();
            vm.UndoCommand.Execute(null);
            Assert.Equal("Hi {{name}}, you have {{count}} items", target.SourceText);
            Assert.Contains("{{count}}", Mismatch(target));
        }
    }

    [AvaloniaFact]
    public async Task PluralVariantsKeepIndependentLiveSourceContext()
    {
        using var host = new TestHost();
        var folder = host.CreateJsonProject("plural-context",
            ("en", """{"items_one":"One {{name}}","items_other":"Many {{count}}"}"""),
            ("fr", """{"items_one":"Un {{name}}","items_other":"Plusieurs {{count}}"}"""));
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(folder);
        vm.ProjectSettings!.PrimaryLanguage = "en";
        var group = vm.PagingController.Data.Single();
        var one = group.PluralVariants.Single(v => v.Category == "one");
        var other = group.PluralVariants.Single(v => v.Category == "other");
        one.Translations.Single(i => i.Language == "en").Value = "One {{person}}";
        Assert.Contains("{{person}}", Mismatch(one.Translations.Single(i => i.Language == "fr")));
        AssertNoMismatch(other.Translations.Single(i => i.Language == "fr"));
        Assert.Equal("Many {{count}}", other.Translations.Single(i => i.Language == "fr").SourceText);
    }

    [AvaloniaFact]
    public async Task RenamingAPlaceholderUpdatesEveryLanguageInOneUndoStep()
    {
        var (host, vm) = await Open("rename");
        using (host)
        {
            var changed = vm.RenamePlaceholderAcrossLanguages("greeting", "{{name}}", "{{username}}");

            Assert.Equal(2, changed); // en and fr both had {{name}}
            Assert.Contains("{{username}}", Row(vm, "en").Value);
            Assert.Contains("{{username}}", Row(vm, "fr").Value);
            Assert.DoesNotContain("{{name}}", Row(vm, "en").Value);
            Assert.Contains("{{count}}", Row(vm, "en").Value); // other tokens untouched

            vm.UndoCommand.Execute(null); // one step restores both
            Assert.Contains("{{name}}", Row(vm, "en").Value);
            Assert.Contains("{{name}}", Row(vm, "fr").Value);
            Assert.DoesNotContain("{{username}}", Row(vm, "en").Value);
        }
    }

    [AvaloniaFact]
    public async Task RenameRefusesMalformedOrNonMatchingTokens()
    {
        var (host, vm) = await Open("rename-guard");
        using (host)
        {
            Assert.Equal(0, vm.RenamePlaceholderAcrossLanguages("greeting", "name", "{{username}}"));     // old not a {{ }} token
            Assert.Equal(0, vm.RenamePlaceholderAcrossLanguages("greeting", "{{name}}", "username"));     // new not a {{ }} token
            Assert.Equal(0, vm.RenamePlaceholderAcrossLanguages("greeting", "{{missing}}", "{{x}}"));     // token not present
            Assert.Contains("{{name}}", Row(vm, "en").Value); // nothing changed
        }
    }

    [AvaloniaFact]
    public async Task PromptBasedRenameFromTheContextMenuRenamesAcrossLanguages()
    {
        var (host, vm) = await Open("rename-prompt");
        using (host)
        {
            host.Dialogs.Prompts.Enqueue("username"); // the user types the new inner name in the prompt

            await vm.RenamePlaceholderCommand.ExecuteAsync("greeting\t{{name}}");

            Assert.Contains("{{username}}", Row(vm, "en").Value);
            Assert.Contains("{{username}}", Row(vm, "fr").Value);
            Assert.DoesNotContain("{{name}}", Row(vm, "fr").Value);
        }
    }
}

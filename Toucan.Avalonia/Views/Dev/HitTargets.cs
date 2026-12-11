using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace Toucan.Avalonia.Views.Dev;

/// <summary>One control a pointer or finger can act on, with its bounds in the coordinates of the visual it was measured against.</summary>
/// <param name="Exempt">A target WCAG 2.5.8 allows to be smaller (see <see cref="HitTargets.IsExempt"/>).</param>
public sealed record HitTarget(Control Control, Rect Bounds, bool Exempt)
{
    /// <summary>Whether the target meets <see cref="HitTargets.MinimumSize"/> in both directions, or is exempt.</summary>
    public bool Ok => Exempt || (Bounds.Width >= HitTargets.MinimumSize - 0.5 && Bounds.Height >= HitTargets.MinimumSize - 0.5);

    /// <summary>A short description for test failures and the gallery overlay, such as <c>Button.icon.small 20×20</c>.</summary>
    public string Describe()
    {
        var classes = string.Concat(Control.Classes.Where(c => !c.StartsWith(':')).Select(c => "." + c));
        var name = string.IsNullOrEmpty(Control.Name) ? "" : "#" + Control.Name;
        return $"{Control.GetType().Name}{classes}{name} {Bounds.Width:0}×{Bounds.Height:0}";
    }
}

/// <summary>
/// Finds the interactive controls under a visual and measures them against the minimum target size
/// (WCAG 2.2 success criterion 2.5.8, 24×24). Used by the component gallery's overlay and by the hit-target tests.
/// </summary>
public static class HitTargets
{
    /// <summary>The smallest width and height, in device-independent pixels, an interactive control should have.</summary>
    public const double MinimumSize = 24;

    /// <summary>Every visible, enabled interactive control under <paramref name="root"/>, with bounds relative to <paramref name="relativeTo"/>.</summary>
    public static IReadOnlyList<HitTarget> Find(Visual root, Visual? relativeTo = null)
    {
        relativeTo ??= root;
        var found = new List<HitTarget>();
        foreach (var control in root.GetVisualDescendants().OfType<Control>())
        {
            if (!IsInteractive(control) || !control.IsEffectivelyVisible || control.Bounds.Width <= 0 || control.Bounds.Height <= 0) continue;
            // Scroll bars and a switch's knob belong to their parent control, which is measured itself.
            if (control.GetVisualAncestors().Any(a => a is ScrollBar or ToggleSwitch or Slider)) continue;
            if (control.TranslatePoint(default, relativeTo) is not { } origin) continue;
            found.Add(new HitTarget(control, new Rect(origin, control.Bounds.Size), IsExempt(control)));
        }
        return found;
    }

    /// <summary>
    /// Targets WCAG 2.5.8 lets be smaller: inline text links, and a number box's stacked spin buttons, whose
    /// job the full-size text field does too (typing, or the arrow keys).
    /// </summary>
    public static bool IsExempt(Control control) =>
        control.Classes.Contains("link") || (control is RepeatButton && control.GetVisualAncestors().Any(a => a is ButtonSpinner));

    /// <summary>Controls a user clicks or taps directly. Containers such as a ListBox are measured through their items.</summary>
    public static bool IsInteractive(Control control) =>
        control is Button or TextBox or ComboBox or ToggleSwitch or ListBoxItem or Slider or TabItem or MenuItem { Parent: not MenuItem };
}

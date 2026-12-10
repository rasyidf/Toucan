using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Toucan.Avalonia.Views.Dev;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// Renders the component gallery's state matrix and checks that every shared component class responds visibly
/// to hover, press, keyboard focus and disabling, and that every one is at least <see cref="HitTargets.MinimumSize"/> square.
/// Writes 91-component-states.png when TOUCAN_TEST_SCREENSHOTS is set (see docs/visual-review.md).
/// </summary>
public sealed class ComponentStateTests
{
    private static readonly string? OutDir = Environment.GetEnvironmentVariable("TOUCAN_TEST_SCREENSHOTS");

    /// <summary>A state counts as visible when this many pixels of the cell change by more than <see cref="ChannelDelta"/>.</summary>
    private const int MinChangedPixels = 12;
    private const int ChannelDelta = 4;

    /// <summary>A rendered matrix: each cell's pixel rectangle, the hit targets of each rest cell, and the frame's BGRA bytes.</summary>
    /// <summary>Deliberate exceptions, each with its reason, keyed by specimen name and state.</summary>
    private static readonly Dictionary<(string Specimen, SpecimenState State), string> Intended = new()
    {
        [("Button.saveState", SpecimenState.Disabled)] = "Saved: nothing to click, so it keeps looking normal rather than disabled.",
        [("Button.segment.active", SpecimenState.Hover)] = "The selected segment already reads as raised; pressing it still shows.",
    };

    private sealed record Rendered(IReadOnlyList<StateCell> Cells, IReadOnlyDictionary<StateCell, PixelRect> Rects,
        IReadOnlyList<(string Specimen, HitTarget Target)> Targets, byte[] Pixels, int Stride);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryComponentRespondsToHoverPressFocusAndDisabling(bool dark)
    {
        var rendered = Render(dark, "91-component-states.png");
        var failures = new List<string>();
        foreach (var group in rendered.Cells.GroupBy(c => c.Specimen))
        {
            var byState = group.ToDictionary(c => c.State);
            // Pressed is compared with hover, since a press always starts from a hovered control.
            Check(SpecimenState.Rest, SpecimenState.Hover);
            Check(SpecimenState.Hover, SpecimenState.Pressed);
            Check(SpecimenState.Rest, SpecimenState.Focus);
            Check(SpecimenState.Rest, SpecimenState.Disabled);

            void Check(SpecimenState from, SpecimenState to)
            {
                if (Intended.ContainsKey((group.Key.Name, to))) return;
                // Text inputs take focus on press instead of showing a pressed state.
                if (to == SpecimenState.Pressed && byState[to].Target is TextBox) return;
                // The focus ring is drawn just outside the control, so focus is compared over a slightly larger area.
                var pad = to == SpecimenState.Focus ? 3 : 0;
                var changed = ChangedPixels(rendered, Inflate(rendered.Rects[byState[from]], pad), Inflate(rendered.Rects[byState[to]], pad));
                if (changed < MinChangedPixels) failures.Add($"{group.Key.Name}: {to} looks the same as {from} ({changed} px changed)");
            }
        }
        Assert.True(failures.Count == 0, $"{(dark ? "Dark" : "Light")} theme, states with no visible change:\n" + string.Join("\n", failures));
    }

    [AvaloniaFact]
    public void EveryComponentMeetsTheMinimumHitTarget()
    {
        var rendered = Render(dark: false, file: null);
        var small = rendered.Targets.Where(x => !x.Target.Ok)
            .Select(x => $"{x.Specimen}: {x.Target.Describe()}")
            .ToList();
        Assert.True(small.Count == 0, $"Targets under {HitTargets.MinimumSize}×{HitTargets.MinimumSize}:\n" + string.Join("\n", small));
    }

    private static Rendered Render(bool dark, string? file)
    {
        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        var matrix = ComponentGallery.StateMatrix(out var cells);
        var window = new Window { Width = 1400, Height = 2400, Content = new Border { Padding = new Thickness(16), Child = matrix } };
        window.Bind(TemplatedControl.BackgroundProperty, window.GetResourceObservable("ChromeBackgroundBrush"));
        try
        {
            app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            window.Show();
            for (var i = 0; i < 3; i++)
            {
                window.UpdateLayout();
                global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            }
            using var frame = window.CaptureRenderedFrame()!;
            if (!string.IsNullOrEmpty(OutDir) && file != null)
            {
                var folder = Path.Combine(OutDir, dark ? "dark" : "light");
                Directory.CreateDirectory(folder);
                frame.Save(Path.Combine(folder, file));
            }
            using var buffer = frame.Lock();
            var bytes = new byte[buffer.RowBytes * buffer.Size.Height];
            Marshal.Copy(buffer.Address, bytes, 0, bytes.Length);
            var rects = cells.ToDictionary(c => c, c => PixelRect.FromRect(Bounds(c.Cell, window), window.RenderScaling));
            var targets = cells.Where(c => c.State == SpecimenState.Rest)
                .SelectMany(c => HitTargets.Find(c.Cell).Select(t => (c.Specimen.Name, t))).ToList();
            return new Rendered(cells, rects, targets, bytes, buffer.RowBytes);
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previous;
        }
    }

    private static Rect Bounds(Control cell, Visual root) =>
        cell.TranslatePoint(default, root) is { } origin ? new Rect(origin, cell.Bounds.Size) : default;

    private static PixelRect Inflate(PixelRect r, int by) => new(r.X - by, r.Y - by, r.Width + 2 * by, r.Height + 2 * by);

    /// <summary>Counts pixels that differ between two cells, aligned at their top-left corners over their common size.</summary>
    private static int ChangedPixels(Rendered r, PixelRect a, PixelRect b)
    {
        var w = Math.Min(a.Width, b.Width);
        var h = Math.Min(a.Height, b.Height);
        var changed = 0;
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var ia = (a.Y + y) * r.Stride + (a.X + x) * 4;
                var ib = (b.Y + y) * r.Stride + (b.X + x) * 4;
                if (ia < 0 || ib < 0 || ia + 3 >= r.Pixels.Length || ib + 3 >= r.Pixels.Length) continue;
                if (Math.Abs(r.Pixels[ia] - r.Pixels[ib]) > ChannelDelta || Math.Abs(r.Pixels[ia + 1] - r.Pixels[ib + 1]) > ChannelDelta
                    || Math.Abs(r.Pixels[ia + 2] - r.Pixels[ib + 2]) > ChannelDelta) changed++;
            }
        }
        return changed;
    }
}

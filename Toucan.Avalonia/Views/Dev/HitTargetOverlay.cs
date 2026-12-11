using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Toucan.Avalonia.Views.Dev;

/// <summary>
/// Draws the bounds of every interactive control in <see cref="Target"/>: green when it meets
/// <see cref="HitTargets.MinimumSize"/>, red when it is smaller, dashed grey when it is exempt.
/// Place it over the target in the same panel; it never takes input.
/// </summary>
public sealed class HitTargetOverlay : Control
{
    private static readonly IPen OkPen = new Pen(new SolidColorBrush(Color.FromArgb(200, 32, 166, 106)), 1);
    private static readonly IPen SmallPen = new Pen(new SolidColorBrush(Color.FromArgb(230, 232, 17, 35)), 1.5);
    private static readonly IPen ExemptPen = new Pen(new SolidColorBrush(Color.FromArgb(160, 128, 128, 128)), 1, new DashStyle([2, 2], 0));
    private static readonly IBrush SmallFill = new SolidColorBrush(Color.FromArgb(48, 232, 17, 35));
    private static readonly Typeface LabelFace = new(FontFamily.Default);

    private Control? _target;

    public HitTargetOverlay() => IsHitTestVisible = false;

    /// <summary>The control whose interactive descendants are outlined.</summary>
    public Control? Target
    {
        get => _target;
        set
        {
            if (_target != null) _target.LayoutUpdated -= OnTargetLayoutUpdated;
            _target = value;
            if (_target != null) _target.LayoutUpdated += OnTargetLayoutUpdated;
            InvalidateVisual();
        }
    }

    private void OnTargetLayoutUpdated(object? sender, EventArgs e) => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        if (_target is null) return;
        foreach (var target in HitTargets.Find(_target, this))
        {
            var rect = target.Bounds.Deflate(0.5);
            if (target.Exempt)
            {
                context.DrawRectangle(null, ExemptPen, rect);
                continue;
            }
            if (target.Ok)
            {
                context.DrawRectangle(null, OkPen, rect);
                continue;
            }
            context.DrawRectangle(SmallFill, SmallPen, rect);
            var label = new FormattedText($"{target.Bounds.Width:0}×{target.Bounds.Height:0}", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, LabelFace, 9, SmallPen.Brush);
            context.DrawText(label, new Point(rect.X, rect.Bottom + 1));
        }
    }
}

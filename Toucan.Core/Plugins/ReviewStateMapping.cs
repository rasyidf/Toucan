using Toucan.Plugins;

namespace Toucan.Core.Plugins;

/// <summary>Converts between the plugin API's <see cref="ReviewState"/> and the approved / needs-review flags Core stores.</summary>
internal static class ReviewStateMapping
{
    public static ReviewState ToState(bool approved, bool needsReview) =>
        approved ? ReviewState.Approved : needsReview ? ReviewState.NeedsReview : ReviewState.Draft;

    public static (bool Approved, bool NeedsReview) ToFlags(ReviewState state) => state switch
    {
        ReviewState.Approved => (true, false),
        ReviewState.NeedsReview => (false, true),
        _ => (false, false),
    };
}

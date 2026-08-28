using Luminweave.Core;

namespace Luminweave.Web.Components;

/// <summary>
/// Projects the core's pointy-top axial coordinates onto the square observation plate.
/// Keeping play and archive views on this single projection prevents visible seams from
/// drifting away from the logical directions evaluated by the rules engine.
/// </summary>
internal static class BoardProjection
{
    private const double HorizontalStepPercent = 19.8;
    private const double VerticalStepPercent = 18.5;

    public static (double Left, double Top) Center(HexCoord coordinate) =>
        (
            50 + (coordinate.Q + coordinate.R / 2d) * HorizontalStepPercent,
            50 + coordinate.R * VerticalStepPercent
        );
}

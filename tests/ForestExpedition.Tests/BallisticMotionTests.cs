using System.Numerics;
using ForestExpedition.Player;

namespace ForestExpedition.Tests;

public sealed class BallisticMotionTests
{
    [Fact]
    public void GravityProducesTimeOfFlightDropWithoutChangingHorizontalSpeed()
    {
        var position = new Vector3(1, 15, 3);
        var velocity = new Vector3(120, 0, 0);
        BallisticMotion.Advance(ref position, ref velocity, 0.5f, new Vector3(0, -12, 0), 0);
        Assert.Equal(new Vector3(61, 13.5f, 3), position);
        Assert.Equal(new Vector3(120, -6, 0), velocity);
    }

    [Fact]
    public void DragTrajectoryIsStableAcrossDifferentStepPartitions()
    {
        var oncePosition = Vector3.Zero;
        var onceVelocity = new Vector3(240, 4, -7);
        var steppedPosition = oncePosition;
        var steppedVelocity = onceVelocity;
        var gravity = new Vector3(0, -12, 0);
        BallisticMotion.Advance(ref oncePosition, ref onceVelocity, 1, gravity, 0.11f);
        for (var i = 0; i < 100; i++) BallisticMotion.Advance(ref steppedPosition, ref steppedVelocity, 0.01f, gravity, 0.11f);
        Assert.InRange(Vector3.Distance(oncePosition, steppedPosition), 0, 0.002f);
        Assert.InRange(Vector3.Distance(onceVelocity, steppedVelocity), 0, 0.002f);
        Assert.InRange(onceVelocity.X, 210, 240);
    }

    [Fact]
    public void TranslatingAnInFlightProjectilePreservesItsFutureTrajectory()
    {
        var position = new Vector3(1080, 30, -90);
        var velocity = new Vector3(150, -2, 20);
        var shifted = position - new Vector3(1056, 0, -96);
        var shiftedVelocity = velocity;
        BallisticMotion.Advance(ref position, ref velocity, 0.7f, new Vector3(0, -12, 0), 0.11f);
        BallisticMotion.Advance(ref shifted, ref shiftedVelocity, 0.7f, new Vector3(0, -12, 0), 0.11f);
        Assert.InRange(Vector3.Distance(position, shifted + new Vector3(1056, 0, -96)), 0, 0.0002f);
        Assert.Equal(velocity, shiftedVelocity);
    }

    [Theory]
    [InlineData(float.NaN, 0.1f)]
    [InlineData(float.PositiveInfinity, 0.1f)]
    [InlineData(-1, 0.1f)]
    [InlineData(1, -1)]
    public void InvalidFlightParametersFailBeforeChangingState(float time, float drag)
    {
        var position = Vector3.One;
        var velocity = Vector3.UnitX;
        Assert.Throws<ArgumentOutOfRangeException>(() => BallisticMotion.Advance(ref position, ref velocity, time, Vector3.Zero, drag));
        Assert.Equal(Vector3.One, position);
        Assert.Equal(Vector3.UnitX, velocity);
    }
}

using ForestExpedition.World;

public sealed class WildlifeAwarenessTests
{
    [Fact]
    public void OccludedPlayerDoesNotBuildVisualSuspicion()
    {
        var awareness = new WildlifeAwareness();
        for (int frame = 0; frame < 100; frame++)
            awareness.Observe(0.1f, WildlifeAwareness.SightEvidence(2, 1, 35, -0.3f, true, false, 5));
        Assert.Equal(WildlifeMood.Calm, awareness.Mood);
        Assert.Equal(0, awareness.Suspicion);
    }

    [Fact]
    public void SightRequiresRangeAndViewCone()
    {
        Assert.Equal(0, WildlifeAwareness.SightEvidence(50, 1, 35, -0.3f, false, false, 5));
        Assert.Equal(0, WildlifeAwareness.SightEvidence(5, -1, 35, -0.3f, false, false, 5));
        Assert.True(WildlifeAwareness.SightEvidence(5, 0.5f, 35, -0.3f, false, false, 5) > 0.5f);
    }

    [Fact]
    public void CrouchingReducesEvidenceWithoutMakingPlayerInvisible()
    {
        float standing = WildlifeAwareness.SightEvidence(10, 1, 35, -0.3f, false, false, 1);
        float crouched = WildlifeAwareness.SightEvidence(10, 1, 35, -0.3f, false, true, 1);
        Assert.InRange(crouched, 0.01f, standing * 0.6f);
    }

    [Fact]
    public void DistantSoundProducesSuspicionBeforeFlight()
    {
        var awareness = new WildlifeAwareness();
        awareness.Hear(0.25f);
        Assert.Equal(WildlifeMood.Suspicious, awareness.Mood);
        Assert.False(awareness.IsFleeing);
        for (int i = 0; i < 4; i++) awareness.Hear(0.25f);
        Assert.True(awareness.IsFleeing);
    }

    [Fact]
    public void CloseThreatTriggersFlightAndRetainsMemoryAfterSightIsLost()
    {
        var awareness = new WildlifeAwareness();
        awareness.Hear(0.8f);
        for (int i = 0; i < 10; i++) awareness.Observe(0.1f, 0);
        Assert.True(awareness.IsFleeing);
        for (int i = 0; i < 60; i++) awareness.Observe(0.1f, 0);
        Assert.Equal(WildlifeMood.Recovering, awareness.Mood);
        for (int i = 0; i < 60; i++) awareness.Observe(0.1f, 0);
        Assert.Equal(WildlifeMood.Calm, awareness.Mood);
    }

    [Fact]
    public void VisibleThreatMaintainsFlightAfterMinimumFlightTime()
    {
        var awareness = new WildlifeAwareness();
        awareness.Flee();
        for (int i = 0; i < 100; i++) awareness.Observe(0.1f, 0.8f);
        Assert.True(awareness.IsFleeing);
    }

    [Fact]
    public void EvidenceAccumulationDoesNotDependOnRenderFrequency()
    {
        var slow = new WildlifeAwareness();
        var fast = new WildlifeAwareness();
        for (int i = 0; i < 10; i++) slow.Observe(0.1f, 0.5f);
        for (int i = 0; i < 100; i++) fast.Observe(0.01f, 0.5f);
        Assert.InRange(System.Math.Abs(slow.Suspicion - fast.Suspicion), 0, 0.0001f);
        Assert.Equal(slow.Mood, fast.Mood);
    }
}

using ForestExpedition.Player;

namespace ForestExpedition.Tests;

public sealed class ExplorerStressTests
{
    [Fact]
    public void RefugeAndSteadyBreathingAccelerateRecoveryWithoutClearingHistory()
    {
        var exposed = new ExplorerStress(); exposed.HearSuddenSound(1); exposed.Tick(8, new StressConditions(0, 0, 0, 0, 0));
        var sheltered = new ExplorerStress(); sheltered.RestoreSnapshot(exposed.CaptureSnapshot());
        exposed.Tick(20, new StressConditions(0, 0, 0, 0, 0));
        sheltered.Tick(20, new StressConditions(0, 0, 0, 0, 1, true));
        Assert.True(sheltered.Arousal < exposed.Arousal * 0.65); Assert.Equal(1, sheltered.Startles);
        Assert.True(sheltered.Peak > sheltered.Arousal);
    }
    [Fact]
    public void QuietBreathingCannotEraseAnOngoingNeedForAir()
    {
        var state = new ExplorerStress(); state.Tick(20, new StressConditions(0.9, 0.2, 0, 0, 1, true));
        Assert.True(state.Arousal > 0.8); Assert.Equal(StressCause.Breathlessness, state.Cause);
    }
    [Fact]
    public void RestoredContinuationMatchesAndInvalidSnapshotDoesNotMutate()
    {
        var state = new ExplorerStress(); state.HearSuddenSound(0.8); state.Tick(12, new StressConditions(0.2, 0.6, 0.3, 0, 0));
        var snapshot = state.CaptureSnapshot(); var restored = new ExplorerStress(); restored.RestoreSnapshot(snapshot);
        var environment = new StressConditions(0, 0.1, 0.3, 0, 0.8);
        state.Tick(18, environment); for (int i = 0; i < 180; i++) restored.Tick(0.1, environment);
        Assert.InRange(Math.Abs(state.Arousal - restored.Arousal), 0, 1e-8);
        double before = restored.Arousal; snapshot.SoundMemory = double.NaN;
        Assert.Throws<ArgumentException>(() => restored.RestoreSnapshot(snapshot)); Assert.Equal(before, restored.Arousal);
    }
}

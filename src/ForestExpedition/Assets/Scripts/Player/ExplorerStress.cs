using System;

namespace ForestExpedition.Player
{
    public enum StressCause { Calm, SuddenSound, Breathlessness, Cold, Injury, Exertion }

    public readonly struct StressConditions
    {
        public readonly double Breathlessness, Cold, Injury, Exertion, Refuge;
        public readonly bool SteadyBreathing;
        public StressConditions(double breathlessness, double cold, double injury, double exertion, double refuge, bool steadyBreathing = false)
        {
            Breathlessness = Unit(breathlessness); Cold = Unit(cold); Injury = Unit(injury);
            Exertion = Unit(exertion); Refuge = Unit(refuge); SteadyBreathing = steadyBreathing;
        }
        private static double Unit(double value)
        { if (!double.IsFinite(value) || value < 0 || value > 1) throw new ArgumentOutOfRangeException(nameof(value)); return value; }
    }

    [Serializable]
    public sealed class ExplorerStressSnapshot
    {
        public double Arousal, SoundMemory, Peak, AlertSeconds;
        public int Startles;
    }

    /// <summary>Game-tuned contextual alertness. It never controls movement, aim or knowledge of unseen actors.</summary>
    public sealed class ExplorerStress
    {
        public double Arousal { get; private set; }
        public double SoundMemory { get; private set; }
        public double Peak { get; private set; }
        public double AlertSeconds { get; private set; }
        public int Startles { get; private set; }
        public StressCause Cause { get; private set; }

        public void HearSuddenSound(double intensity)
        {
            if (!double.IsFinite(intensity) || intensity < 0 || intensity > 1) throw new ArgumentOutOfRangeException(nameof(intensity));
            if (intensity < 0.1) return;
            SoundMemory = Math.Min(1, SoundMemory + intensity * 0.65);
            Arousal = Math.Min(1, Arousal + intensity * 0.13); Peak = Math.Max(Peak, Arousal);
            Cause = StressCause.SuddenSound; if (Startles < int.MaxValue) Startles++;
        }

        public void Tick(double seconds, StressConditions conditions)
        {
            if (!double.IsFinite(seconds) || seconds < 0 || seconds > 3600) throw new ArgumentOutOfRangeException(nameof(seconds));
            while (seconds > 1e-9)
            {
                double dt = Math.Min(0.05, seconds); seconds -= dt;
                double recovery = 1 + conditions.Refuge * 1.6 + (conditions.SteadyBreathing ? 0.8 : 0);
                SoundMemory *= Math.Exp(-dt * recovery / 28);
                double dominant = SoundMemory; Cause = dominant > 0.07 ? StressCause.SuddenSound : StressCause.Calm;
                Accumulate(conditions.Breathlessness * 0.95, StressCause.Breathlessness, ref dominant);
                Accumulate(conditions.Cold * 0.64, StressCause.Cold, ref dominant);
                Accumulate(conditions.Injury * 0.70, StressCause.Injury, ref dominant);
                Accumulate(conditions.Exertion * 0.42, StressCause.Exertion, ref dominant);
                double target = Math.Min(1, dominant + 0.08 * conditions.Exertion * conditions.Cold);
                double response = target > Arousal ? 2.8 : 22 / recovery;
                Arousal = target + (Arousal - target) * Math.Exp(-dt / response);
                Peak = Math.Max(Peak, Arousal); if (Arousal > 0.55) AlertSeconds += dt;
                if (dominant < 0.07 && Arousal < 0.12) Cause = StressCause.Calm;
            }
        }
        private void Accumulate(double value, StressCause cause, ref double dominant)
        { if (value > dominant && value > 0.07) { dominant = value; Cause = cause; } }

        public ExplorerStressSnapshot CaptureSnapshot() => new ExplorerStressSnapshot
            { Arousal = Arousal, SoundMemory = SoundMemory, Peak = Peak, AlertSeconds = AlertSeconds, Startles = Startles };
        public void RestoreSnapshot(ExplorerStressSnapshot snapshot)
        {
            if (snapshot == null || !Unit(snapshot.Arousal) || !Unit(snapshot.SoundMemory) || !Unit(snapshot.Peak)
                || snapshot.Peak < snapshot.Arousal || !double.IsFinite(snapshot.AlertSeconds) || snapshot.AlertSeconds < 0
                || snapshot.AlertSeconds > 1e12 || snapshot.Startles < 0) throw new ArgumentException("Invalid alertness snapshot.");
            Arousal = snapshot.Arousal; SoundMemory = snapshot.SoundMemory; Peak = snapshot.Peak;
            AlertSeconds = snapshot.AlertSeconds; Startles = snapshot.Startles; Cause = StressCause.Calm;
        }
        public void Respawn() { Arousal = 0; SoundMemory = 0; Cause = StressCause.Calm; }
        private static bool Unit(double value) => double.IsFinite(value) && value >= 0 && value <= 1;
    }
}

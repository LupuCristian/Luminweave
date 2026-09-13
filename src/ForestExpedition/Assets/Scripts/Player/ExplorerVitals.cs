using System;

namespace ForestExpedition.Player
{
    [Serializable]
    public sealed class ExplorerVitalsSnapshot
    {
        public float Health = 1, Stamina = 1, Breath = 1, ExertionRecoveryDelay, InjuryRecoveryDelay;
        public bool Exhausted;
    }

    /// <summary>Time-based survival state independent of Unity, rendering and input.</summary>
    public sealed class ExplorerVitals
    {
        public const float MaximumBreathSeconds = 35;
        private float exertionRecoveryDelay;
        private float injuryRecoveryDelay;

        public float Health { get; private set; } = 1;
        public float Stamina { get; private set; } = 1;
        public float Breath { get; private set; } = 1;
        public bool IsAlive => Health > 0;
        public bool IsExhausted { get; private set; }
        public bool CanSprint => IsAlive && !IsExhausted && Stamina > 0.03f;

        public void Tick(float seconds, bool sprinting, bool underwater, bool swimming)
        {
            if (seconds <= 0 || float.IsNaN(seconds) || float.IsInfinity(seconds) || !IsAlive) return;
            exertionRecoveryDelay = Math.Max(0, exertionRecoveryDelay - seconds);
            injuryRecoveryDelay = Math.Max(0, injuryRecoveryDelay - seconds);
            if (sprinting)
            {
                Stamina = Clamp01(Stamina - seconds / (swimming ? 11 : 15));
                exertionRecoveryDelay = 1.1f;
            }
            else if (exertionRecoveryDelay <= 0) Stamina = Clamp01(Stamina + seconds / (swimming ? 25 : 14));
            if (Stamina <= 0.03f) IsExhausted = true;
            else if (Stamina >= 0.25f) IsExhausted = false;

            if (underwater)
            {
                var remainingBreathSeconds = Breath * MaximumBreathSeconds;
                Breath = Clamp01(Breath - seconds / MaximumBreathSeconds);
                if (seconds > remainingBreathSeconds) Damage((seconds - remainingBreathSeconds) / 12);
            }
            else Breath = Clamp01(Breath + seconds / 4);
            if (!underwater && injuryRecoveryDelay <= 0) Health = Clamp01(Health + seconds / 100);
        }

        public void Damage(float fraction)
        {
            if (fraction <= 0 || float.IsNaN(fraction) || float.IsInfinity(fraction)) return;
            Health = Clamp01(Health - fraction);
            injuryRecoveryDelay = 12;
        }

        public void ApplyLanding(float downwardSpeed)
        {
            if (downwardSpeed > 11) Damage((downwardSpeed - 11) / 19);
        }

        public void Restore()
        {
            Health = Stamina = Breath = 1;
            IsExhausted = false;
            exertionRecoveryDelay = injuryRecoveryDelay = 0;
        }

        public ExplorerVitalsSnapshot CaptureSnapshot() => new ExplorerVitalsSnapshot
        {
            Health = Health, Stamina = Stamina, Breath = Breath, Exhausted = IsExhausted,
            ExertionRecoveryDelay = exertionRecoveryDelay, InjuryRecoveryDelay = injuryRecoveryDelay
        };

        public void RestoreSnapshot(ExplorerVitalsSnapshot state)
        {
            if (state == null || !Unit(state.Health) || !Unit(state.Stamina) || !Unit(state.Breath)
                || !float.IsFinite(state.ExertionRecoveryDelay) || state.ExertionRecoveryDelay < 0 || state.ExertionRecoveryDelay > 2
                || !float.IsFinite(state.InjuryRecoveryDelay) || state.InjuryRecoveryDelay < 0 || state.InjuryRecoveryDelay > 60)
                throw new ArgumentException("Invalid player condition snapshot.");
            Health = state.Health; Stamina = state.Stamina; Breath = state.Breath; IsExhausted = state.Exhausted;
            exertionRecoveryDelay = state.ExertionRecoveryDelay; injuryRecoveryDelay = state.InjuryRecoveryDelay;
        }

        private static bool Unit(float value) => float.IsFinite(value) && value >= 0 && value <= 1;

        private static float Clamp01(float value) => Math.Max(0, Math.Min(1, value));
    }
}

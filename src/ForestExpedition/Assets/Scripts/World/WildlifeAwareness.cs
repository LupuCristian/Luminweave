using System;

namespace ForestExpedition.World
{
    public enum WildlifeMood { Calm, Suspicious, Alert, Fleeing, Recovering }

    /// <summary>Evidence accumulation and threat memory, independent of rendering and physics.</summary>
    public sealed class WildlifeAwareness
    {
        private float fleeRemaining;
        private float recoveryRemaining;

        public float Suspicion { get; private set; }
        public WildlifeMood Mood { get; private set; }
        public bool IsFleeing => Mood == WildlifeMood.Fleeing;

        public void Reset()
        {
            Suspicion = 0;
            fleeRemaining = 0;
            recoveryRemaining = 0;
            Mood = WildlifeMood.Calm;
        }

        public void Observe(float deltaTime, float visibleEvidence)
        {
            float dt = Clamp(deltaTime, 0, 0.25f);
            float evidence = Clamp(visibleEvidence, 0, 1);
            if (fleeRemaining > 0)
            {
                fleeRemaining = Math.Max(0, fleeRemaining - dt);
                if (evidence > 0.35f) fleeRemaining = Math.Max(fleeRemaining, 1.5f);
                if (fleeRemaining > 0) { Mood = WildlifeMood.Fleeing; return; }
                recoveryRemaining = 4;
                Suspicion = 0.52f;
            }

            Suspicion = Clamp(Suspicion + dt * (evidence > 0 ? evidence * 0.72f : -0.12f), 0, 1);
            if (Suspicion >= 0.94f) { Flee(); return; }
            recoveryRemaining = Math.Max(0, recoveryRemaining - dt);
            Mood = Suspicion >= 0.62f ? WildlifeMood.Alert
                : recoveryRemaining > 0 ? WildlifeMood.Recovering
                : Suspicion >= 0.22f ? WildlifeMood.Suspicious : WildlifeMood.Calm;
        }

        public void Hear(float strength)
        {
            strength = Clamp(strength, 0, 1);
            if (strength <= 0) return;
            if (strength >= 0.65f) { Flee(); return; }
            Suspicion = Clamp(Suspicion + strength * 0.8f, 0, 1);
            if (Suspicion >= 0.94f) { Flee(); return; }
            if (!IsFleeing) Mood = Suspicion >= 0.62f ? WildlifeMood.Alert : WildlifeMood.Suspicious;
        }

        public void Flee()
        {
            Suspicion = 1;
            fleeRemaining = 6;
            recoveryRemaining = 0;
            Mood = WildlifeMood.Fleeing;
        }

        public static float SightEvidence(float distance, float forwardDot, float range, float coneCosine,
            bool occluded, bool crouched, float movement)
        {
            if (occluded || range <= 0 || distance >= range || forwardDot < coneCosine) return 0;
            float proximity = 1 - Clamp(distance / range, 0, 1);
            float motion = 0.60f + Clamp(movement / 4, 0, 1) * 0.40f;
            return Clamp(proximity * motion * (crouched ? 0.5f : 1), 0, 1);
        }

        private static float Clamp(float value, float minimum, float maximum)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return minimum;
            return Math.Max(minimum, Math.Min(maximum, value));
        }
    }
}

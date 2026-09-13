using System;
using System.Numerics;

namespace ForestExpedition.Player
{
    /// <summary>Closed-form constant gravity and linear drag for the fictional projectile simulation.</summary>
    public static class BallisticMotion
    {
        public static void Advance(ref Vector3 position, ref Vector3 velocity, float seconds, Vector3 gravity, float drag)
        {
            if (seconds < 0 || !Finite(seconds) || drag < 0 || !Finite(drag))
                throw new ArgumentOutOfRangeException(nameof(seconds), "Flight time and drag must be finite and nonnegative.");
            if (seconds == 0) return;
            if (drag < 0.0001f)
            {
                position += velocity * seconds + gravity * (0.5f * seconds * seconds);
                velocity += gravity * seconds;
                return;
            }
            var decay = Math.Exp(-(double)drag * seconds);
            var integral = (1 - decay) / drag;
            position += velocity * (float)integral + gravity * (float)((seconds - integral) / drag);
            velocity = velocity * (float)decay + gravity * (float)integral;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}

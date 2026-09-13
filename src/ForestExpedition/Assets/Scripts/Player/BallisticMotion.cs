using System;
using System.Numerics;

namespace ForestExpedition.Player
{
    /// <summary>Closed-form gravity and drag relative to moving air for fictional game projectiles.</summary>
    public static class BallisticMotion
    {
        public static void Advance(ref Vector3 position, ref Vector3 velocity, float seconds, Vector3 gravity, float drag)
            => Advance(ref position, ref velocity, seconds, gravity, drag, Vector3.Zero);

        public static void Advance(ref Vector3 position, ref Vector3 velocity, float seconds, Vector3 gravity, float drag, Vector3 wind)
        {
            if (seconds < 0 || !Finite(seconds) || drag < 0 || !Finite(drag)
                || !Finite(position) || !Finite(velocity) || !Finite(gravity) || !Finite(wind))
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
            Vector3 relativeVelocity = velocity - wind;
            position += wind * seconds + relativeVelocity * (float)integral + gravity * (float)((seconds - integral) / drag);
            velocity = wind + relativeVelocity * (float)decay + gravity * (float)integral;
        }

        private static bool Finite(Vector3 value) => Finite(value.X) && Finite(value.Y) && Finite(value.Z);
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}

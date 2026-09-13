using UnityEngine;

namespace ForestExpedition.Rendering
{
    /// <summary>A sampled surface patch for one scattered outdoor reflection, not a full reverberation solver.</summary>
    public readonly struct AcousticReflection
    {
        public readonly Collider Surface;
        public readonly Vector3 Source, Point, Normal;
        public readonly float OutboundDistance, Strength, Cutoff;
        public readonly double EmittedAt;
        public bool Valid => Surface != null;

        public AcousticReflection(Collider surface, Vector3 source, Vector3 point, Vector3 normal,
            float outboundDistance, float strength, float cutoff, double emittedAt)
        {
            Surface = surface; Source = source; Point = point; Normal = normal;
            OutboundDistance = outboundDistance; Strength = strength; Cutoff = cutoff; EmittedAt = emittedAt;
        }

        public float TravelSeconds(Vector3 listener)
            => (OutboundDistance + Vector3.Distance(Point, listener)) / ForestAcoustics.SoundSpeed;

        public AcousticReflection Shifted(Vector3 shift) => new AcousticReflection(Surface, Source - shift,
            Point - shift, Normal, OutboundDistance, Strength, Cutoff, EmittedAt);
    }
}

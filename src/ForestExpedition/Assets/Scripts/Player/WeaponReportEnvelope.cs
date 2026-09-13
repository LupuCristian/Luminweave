using System;
using System.Threading;
using UnityEngine;

namespace ForestExpedition.Player
{
    /// <summary>Leaves each new attack intact while smoothly making room in overlapping recorded report tails.</summary>
    public sealed class WeaponReportEnvelope : MonoBehaviour
    {
        public const float PreviousReportGain = 0.18f;
        public const float TransitionSeconds = 0.0005f;
        private volatile bool softened;
        private int generation, renderedGeneration;
        private float gain = 1, recovery;

        public void Initialize(int sampleRate) => recovery = (float)Math.Exp(-1.0 / (Math.Max(1, sampleRate) * TransitionSeconds));
        public void BeginReport() { softened = false; Interlocked.Increment(ref generation); }
        public void SoftenPreviousReport() => softened = true;

        private void OnAudioFilterRead(float[] data, int channels)
        {
            int current = Volatile.Read(ref generation);
            if (renderedGeneration != current) { gain = 1; renderedGeneration = current; }
            float target = softened ? PreviousReportGain : 1;
            for (int frame = 0; frame < data.Length; frame += channels)
            {
                gain = target + (gain - target) * recovery;
                for (int channel = 0; channel < channels; channel++) data[frame + channel] *= gain;
            }
        }
    }
}

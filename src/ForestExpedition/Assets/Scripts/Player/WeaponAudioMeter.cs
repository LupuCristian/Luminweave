using System;
using UnityEngine;

namespace ForestExpedition.Player
{
    /// <summary>Measures only this weapon voice's actual DSP buffers, excluding world ambience.</summary>
    public sealed class WeaponAudioMeter : MonoBehaviour
    {
        private volatile float peak;
        private volatile float rms;
        public float Peak => peak;
        public float Rms => rms;

        private void OnAudioFilterRead(float[] data, int channels)
        {
            var maximum = 0f;
            double squares = 0;
            for (var i = 0; i < data.Length; i++)
            {
                var value = data[i];
                maximum = Math.Max(maximum, Math.Abs(value));
                squares += value * value;
            }
            peak = Math.Max(peak, maximum);
            if (data.Length > 0) rms = Math.Max(rms, (float)Math.Sqrt(squares / data.Length));
        }
    }
}

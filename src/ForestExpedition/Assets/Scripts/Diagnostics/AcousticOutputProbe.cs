using System;
using System.Diagnostics;
using System.Threading;
using UnityEngine;

namespace ForestExpedition.Diagnostics
{
    /// <summary>One bounded take from a source's real audio-filter chain; excludes every other emitter.</summary>
    public sealed class AcousticOutputProbe : MonoBehaviour
    {
        private float[] samples;
        private int rate, written;
        private long beganAt, firstSignalAt;
        private volatile bool recording;
        public bool HeardSignal => Interlocked.Read(ref firstSignalAt) != 0;
        public float FirstSignalSeconds => HeardSignal
            ? (float)((Interlocked.Read(ref firstSignalAt) - beganAt) / (double)Stopwatch.Frequency) : -1;
        public float Peak { get; private set; }
        public float Rms { get; private set; }
        public float HighFrequencyRatio { get; private set; }
        public int Samples { get; private set; }

        public void Begin()
        {
            if (samples != null) throw new InvalidOperationException("The acoustic probe records one take.");
            rate = AudioSettings.outputSampleRate; samples = new float[rate * 3];
            beganAt = Stopwatch.GetTimestamp(); recording = true;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            float[] destination = samples;
            if (!recording || destination == null || channels < 1) return;
            int cursor = Volatile.Read(ref written);
            long callbackAt = Stopwatch.GetTimestamp();
            for (int i = 0; i < data.Length && cursor < destination.Length; i += channels)
            {
                // A reflected source may be fully panned into either ear. Recording
                // only channel zero falsely reports silence for a right-side wall.
                float value = data[i];
                for (int channel = 1; channel < channels; channel++)
                    if (Math.Abs(data[i + channel]) > Math.Abs(value)) value = data[i + channel];
                destination[cursor++] = value;
                if (firstSignalAt == 0 && Math.Abs(value) > .002f)
                    Interlocked.CompareExchange(ref firstSignalAt, callbackAt + (long)(i / channels * (double)Stopwatch.Frequency / rate), 0);
            }
            Volatile.Write(ref written, cursor);
        }

        public void Finish()
        {
            recording = false; int count = Volatile.Read(ref written);
            double energy = 0, differences = 0; float previous = 0;
            for (int i = 0; i < count; i++)
            {
                float value = samples[i]; Peak = Math.Max(Peak, Math.Abs(value));
                energy += value * value; double delta = value - previous; differences += delta * delta; previous = value;
            }
            Samples = count; Rms = count > 0 ? (float)Math.Sqrt(energy / count) : 0;
            HighFrequencyRatio = energy > 1e-12 ? (float)(differences / (4 * energy)) : 0;
        }
        private void OnDestroy() { recording = false; }
    }
}

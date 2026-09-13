using System;
using System.IO;
using System.Threading;
using UnityEngine;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Opt-in, bounded stereo recording of the listener's actual DSP output.</summary>
    public sealed class NativeAudioCapture : MonoBehaviour
    {
        private float[] samples;
        private int written, sampleRate;
        private volatile bool recording;
        private bool started;
        public float Peak { get; private set; }
        public float Rms { get; private set; }
        public float Seconds { get; private set; }
        public int ClippedSamples { get; private set; }

        public void Begin(float maximumSeconds)
        {
            if (started) throw new InvalidOperationException("This listener recording has already started.");
            started = true;
            sampleRate = AudioSettings.outputSampleRate;
            samples = new float[sampleRate * 2 * Mathf.Clamp(Mathf.CeilToInt(maximumSeconds), 1, 60)];
            written = 0;
            recording = true;
        }

        // Unity invokes this on its audio thread. No engine calls, locks or allocations here.
        private void OnAudioFilterRead(float[] data, int channels)
        {
            float[] buffer = samples;
            if (!recording || buffer == null || channels < 1) return;
            int cursor = Volatile.Read(ref written);
            for (int i = 0; i < data.Length && cursor + 1 < buffer.Length; i += channels)
            {
                buffer[cursor++] = data[i];
                buffer[cursor++] = data[i + (channels > 1 ? 1 : 0)];
            }
            Volatile.Write(ref written, cursor);
        }

        public void Save(string path)
        {
            recording = false;
            if (samples == null) throw new InvalidOperationException("No listener recording is available to save.");
            int count = Volatile.Read(ref written);
            if (count == 0) throw new InvalidOperationException("The listener did not provide any DSP recording samples.");
            double energy = 0;
            Peak = 0; ClippedSamples = 0;
            using (var output = new BinaryWriter(File.Create(path)))
            {
                output.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); output.Write(36 + count * 2);
                output.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); output.Write(16);
                output.Write((short)1); output.Write((short)2); output.Write(sampleRate);
                output.Write(sampleRate * 4); output.Write((short)4); output.Write((short)16);
                output.Write(System.Text.Encoding.ASCII.GetBytes("data")); output.Write(count * 2);
                for (int i = 0; i < count; i++)
                {
                    float value = samples[i];
                    if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidOperationException("Non-finite listener audio sample.");
                    Peak = Math.Max(Peak, Math.Abs(value));
                    energy += value * value;
                    if (Math.Abs(value) >= 0.9999f) ClippedSamples++;
                    output.Write((short)(Math.Max(-1, Math.Min(1, value)) * 32767));
                }
            }
            Rms = (float)Math.Sqrt(energy / count);
            Seconds = count / (sampleRate * 2f);
            samples = null;
        }

        private void OnDestroy() { recording = false; }
    }
}

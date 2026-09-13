using System;
using UnityEngine;

namespace ForestExpedition.Rendering
{
    /// <summary>Two scheduled voices cross-fade a field recording without a hard loop seam.</summary>
    public sealed class RecordedAmbientLoop : MonoBehaviour
    {
        private readonly AudioSource[] voices = new AudioSource[2];
        private double nextStart;
        private float duration, fade;
        private int current;
        private bool initialized;
        public float Gain { get; set; }

        public void Initialize(AudioClip clip, float spatialBlend, float nearDistance = 3, float farDistance = 60)
        {
            if (initialized) throw new InvalidOperationException("Ambient loop is already initialized.");
            if (clip == null || clip.length < 1) throw new ArgumentException("A field recording is required.", nameof(clip));
            duration = clip.length;
            fade = Mathf.Min(3, duration * 0.2f);
            for (int i = 0; i < voices.Length; i++)
            {
                var node = new GameObject("Cross-faded recording " + (i + 1));
                node.transform.SetParent(transform, false);
                var source = node.AddComponent<AudioSource>();
                source.clip = clip;
                source.playOnAwake = false;
                source.loop = false;
                source.volume = 0;
                source.priority = 180;
                source.spatialBlend = spatialBlend;
                source.minDistance = nearDistance;
                source.maxDistance = farDistance;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.dopplerLevel = 0;
                voices[i] = source;
            }
            double start = AudioSettings.dspTime + 0.1;
            voices[0].PlayScheduled(start);
            nextStart = start + duration - fade;
            voices[1].PlayScheduled(nextStart);
            initialized = true;
        }

        private void Update()
        {
            if (!initialized) return;
            double time = AudioSettings.dspTime;
            float blend = Mathf.Clamp01((float)(time - nextStart) / fade);
            voices[current].volume = Mathf.Clamp01(Gain) * Mathf.Cos(blend * Mathf.PI * 0.5f);
            voices[1 - current].volume = Mathf.Clamp01(Gain) * Mathf.Sin(blend * Mathf.PI * 0.5f);
            if (blend < 1) return;
            voices[current].Stop();
            voices[current].volume = 0;
            current = 1 - current;
            nextStart += duration - fade;
            if (nextStart <= time) nextStart = time + duration - fade;
            voices[1 - current].PlayScheduled(nextStart);
        }

        private void OnDestroy()
        {
            foreach (AudioSource voice in voices)
            {
                if (voice == null) continue;
                voice.Stop();
                Destroy(voice.gameObject);
            }
        }
    }
}

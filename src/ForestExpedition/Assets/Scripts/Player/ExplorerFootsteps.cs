using UnityEngine;

namespace ForestExpedition.Player
{
    /// <summary>Distance-based footfalls with self-contained, synthesized ground and water sounds.</summary>
    internal sealed class ExplorerFootsteps : MonoBehaviour
    {
        private const int SampleRate = 24000;
        private readonly AudioClip[] groundClips = new AudioClip[4];
        private readonly AudioClip[] waterClips = new AudioClip[4];
        private AudioSource source;
        private float distanceSinceStep;
        private int stepIndex;
        private bool wasGrounded;

        private void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0.85f;
            source.minDistance = 1.5f;
            source.maxDistance = 8;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.dopplerLevel = 0;
            for (var i = 0; i < groundClips.Length; i++)
            {
                groundClips[i] = CreateFootfall(false, i);
                waterClips[i] = CreateFootfall(true, i);
            }
        }

        public void Tick(float distance, bool grounded, bool sprinting, bool crouching, bool water)
        {
            if (!grounded)
            {
                wasGrounded = false;
                distanceSinceStep = 0;
                return;
            }

            distanceSinceStep += distance;
            var stride = crouching ? 1.15f : sprinting ? 1.9f : 1.65f;
            if (!wasGrounded || distanceSinceStep >= stride)
            {
                if (distance > 0.002f || !wasGrounded)
                {
                    source.pitch = 0.95f + (stepIndex % 4) * 0.035f;
                    source.PlayOneShot((water ? waterClips : groundClips)[stepIndex++ % 4],
                        crouching ? 0.11f : sprinting ? 0.29f : 0.19f);
                }
                distanceSinceStep = 0;
            }
            wasGrounded = true;
        }

        public void Pause()
        {
            source.Stop();
            distanceSinceStep = 0;
        }

        private static AudioClip CreateFootfall(bool water, int variant)
        {
            var duration = water ? 0.32f : 0.24f;
            var samples = new float[Mathf.CeilToInt(SampleRate * duration)];
            var random = new System.Random(821 + variant * 79 + (water ? 117 : 0));
            var filtered = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var time = (float)i / SampleRate;
                var noise = (float)(random.NextDouble() * 2 - 1);
                filtered = Mathf.Lerp(filtered, noise, water ? 0.1f : 0.35f);
                var attack = Mathf.Min(time * 400, 1);
                var envelope = attack * Mathf.Exp(-time * (water ? 13 : 19));
                var thump = Mathf.Sin(2 * Mathf.PI * (72 - time * 90) * time) * Mathf.Exp(-time * 36);
                var texture = water
                    ? filtered * 0.7f + Mathf.Sin((290 + variant * 17 - time * 360) * time * 2 * Mathf.PI) * 0.08f
                    : filtered * (0.4f + 0.25f * Mathf.Sin(time * 910));
                samples[i] = Mathf.Clamp((thump * 0.4f + texture) * envelope, -1, 1);
            }

            var clip = AudioClip.Create($"Footfall {(water ? "water" : "forest")} {variant + 1}", samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDestroy()
        {
            foreach (var clip in groundClips) if (clip != null) Destroy(clip);
            foreach (var clip in waterClips) if (clip != null) Destroy(clip);
        }
    }
}

using UnityEngine;

namespace ForestExpedition.Player
{
    /// <summary>Alternating footfalls with recorded surface and clothing layers; water retains synthesized splashes.</summary>
    internal sealed class ExplorerFootsteps : MonoBehaviour
    {
        private const int SampleRate = 24000;
        private readonly AudioClip[] groundClips = new AudioClip[4];
        private readonly AudioClip[] waterClips = new AudioClip[4];
        private readonly AudioClip[] woodClips = new AudioClip[3];
        private readonly AudioClip[] clothClips = new AudioClip[4];
        private AudioClip stoneClip, gravelClip, mudClip;
        private AudioSource source;
        private AudioSource clothing;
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
            clothing = gameObject.AddComponent<AudioSource>();
            clothing.playOnAwake = false;
            clothing.spatialBlend = 0;
            for (var i = 0; i < groundClips.Length; i++)
            {
                groundClips[i] = Recording("leaves0" + (i % 2 + 1));
                clothClips[i] = Recording("cloth0" + (i + 1));
                waterClips[i] = CreateFootfall(true, i);
            }
            for (int i = 0; i < woodClips.Length; i++) woodClips[i] = Recording("wood0" + (i + 1));
            stoneClip = Recording("stone01"); gravelClip = Recording("gravel"); mudClip = Recording("mud02");
        }

        public bool Tick(float distance, bool grounded, bool sprinting, bool crouching, bool water, bool swimming)
        {
            if (!grounded && !swimming)
            {
                wasGrounded = false;
                distanceSinceStep = 0;
                return false;
            }

            distanceSinceStep += distance;
            var stride = swimming ? 1.1f : crouching ? 0.55f : sprinting ? 1.12f : 0.8f;
            bool played = false;
            if (!wasGrounded || distanceSinceStep >= stride)
            {
                if (distance > 0.002f || !wasGrounded)
                {
                    source.panStereo = stepIndex % 2 == 0 ? -0.075f : 0.075f;
                    source.pitch = 0.94f + (stepIndex * 7 % 11) * 0.012f;
                    source.PlayOneShot(water ? waterClips[stepIndex % 4] : SurfaceClip(),
                        crouching ? 0.12f : sprinting ? 0.46f : 0.31f);
                    if (!swimming) clothing.PlayOneShot(clothClips[stepIndex % 4], crouching ? 0.035f : sprinting ? 0.12f : 0.065f);
                    stepIndex++;
                    played = true;
                }
                distanceSinceStep = 0;
            }
            wasGrounded = true;
            return played;
        }

        private AudioClip SurfaceClip()
        {
            if (Physics.Raycast(transform.position + Vector3.up * 0.4f, Vector3.down, out var hit, 1.2f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                string surface = hit.collider.name.ToLowerInvariant();
                if (surface.Contains("rock") || surface.Contains("stone")) return stoneClip;
                if (surface.Contains("log") || surface.Contains("tree") || surface.Contains("branch")
                    || surface.Contains("bark") || surface.Contains("wood")) return woodClips[stepIndex % 3];
                if (hit.collider is TerrainCollider)
                {
                    var terrain = hit.collider.GetComponent<Terrain>();
                    if (terrain != null)
                    {
                        var data = terrain.terrainData;
                        Vector3 local = hit.point - terrain.transform.position;
                        int x = Mathf.Clamp((int)(local.x / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
                        int z = Mathf.Clamp((int)(local.z / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
                        float[,,] weights = data.GetAlphamaps(x, z, 1, 1);
                        if (weights.GetLength(2) > 2 && weights[0, 0, 2] > 0.45f) return gravelClip;
                    }
                    if (hit.point.y < 0.8f) return mudClip;
                }
            }
            return groundClips[stepIndex % 4];
        }

        public void Land(float speed, bool water)
        {
            if (speed < 3) return;
            wasGrounded = true;
            distanceSinceStep = 0;
            source.pitch = 0.82f;
            source.PlayOneShot(water ? waterClips[stepIndex % 4] : SurfaceClip(), Mathf.Clamp(speed / 14, 0.2f, 0.8f));
        }

        private static AudioClip Recording(string name)
        {
            var original = Resources.Load<AudioClip>("ForestFoley/" + name);
            if (original == null) { Debug.LogWarning("Missing explorer foley: " + name); return CreateFootfall(false, 0); }
            original.LoadAudioData();
            var samples = new float[original.samples * original.channels];
            if (!original.GetData(samples, 0))
            {
                Debug.LogWarning("Could not decode explorer foley: " + name);
                return CreateFootfall(false, 0);
            }
            float peak = 0.001f;
            foreach (float sample in samples) peak = Mathf.Max(peak, Mathf.Abs(sample));
            float gain = Mathf.Min(12, 0.65f / peak);
            for (int i = 0; i < samples.Length; i++) samples[i] *= gain;
            var clip = AudioClip.Create("Recorded " + name, original.samples, original.channels, original.frequency, false);
            clip.SetData(samples, 0); return clip;
        }

        public void Pause()
        {
            source.Stop();
            clothing.Stop();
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
            foreach (var clip in woodClips) if (clip != null) Destroy(clip);
            foreach (var clip in clothClips) if (clip != null) Destroy(clip);
            if (stoneClip != null) Destroy(stoneClip);
            if (gravelClip != null) Destroy(gravelClip);
            if (mudClip != null) Destroy(mudClip);
        }
    }
}

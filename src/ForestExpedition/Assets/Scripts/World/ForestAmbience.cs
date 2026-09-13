using System;
using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>Pre-generated local ambience. Audio playback never calls terrain or allocates sample buffers.</summary>
    public sealed class ForestAmbience : MonoBehaviour
    {
        private const int SampleRate = 24000;
        private readonly AudioClip[] birdClips = new AudioClip[3];
        private readonly System.Random random = new System.Random(47391);
        private Transform viewer;
        private ForestWorld world;
        private AudioSource wind;
        private AudioSource river;
        private AudioSource birds;
        private AudioClip windClip;
        private AudioClip riverClip;
        private float nextBirdTime;
        private float nextWaterSearch;
        private float riverTargetVolume;
        private bool initialized;

        public void Initialize(Transform player, ForestWorld forest)
        {
            if (initialized) throw new InvalidOperationException("Forest ambience has already been initialized.");
            if (player == null) throw new ArgumentNullException(nameof(player));
            if (forest == null) throw new ArgumentNullException(nameof(forest));
            viewer = player;
            world = forest;
            windClip = CreateNoiseLoop(false);
            riverClip = CreateNoiseLoop(true);
            for (var i = 0; i < birdClips.Length; i++) birdClips[i] = CreateBirdPhrase(i);

            wind = CreateSource("Wind in the canopy", 0);
            wind.loop = true;
            wind.clip = windClip;
            wind.volume = 0.18f;
            wind.Play();
            river = CreateSource("Nearby stream", 0.85f);
            river.loop = true;
            river.clip = riverClip;
            river.minDistance = 5;
            river.maxDistance = 42;
            river.volume = 0;
            river.Play();
            birds = CreateSource("Birdsong", 1);
            birds.minDistance = 8;
            birds.maxDistance = 65;
            nextBirdTime = Time.time + 5;
            initialized = true;
            world.OriginShifted += ShiftOrigin;
        }

        private AudioSource CreateSource(string label, float spatialBlend)
        {
            var node = new GameObject(label);
            node.transform.SetParent(transform, false);
            var source = node.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = spatialBlend;
            source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Linear;
            return source;
        }

        private void Update()
        {
            if (!initialized || viewer == null) return;
            wind.volume = 0.14f + Mathf.PerlinNoise(Time.time * 0.035f, 8.3f) * 0.085f;
            if (Time.time >= nextWaterSearch)
            {
                nextWaterSearch = Time.time + 0.7f;
                FindNearbyWater();
            }
            river.volume = Mathf.Lerp(river.volume, riverTargetVolume, 1 - Mathf.Exp(-Time.deltaTime * 1.2f));
            if (Time.time >= nextBirdTime)
            {
                var angle = (float)random.NextDouble() * Mathf.PI * 2;
                var distance = 12 + (float)random.NextDouble() * 18;
                birds.transform.position = viewer.position + new Vector3(Mathf.Cos(angle) * distance, 6 + (float)random.NextDouble() * 7, Mathf.Sin(angle) * distance);
                birds.pitch = 0.92f + (float)random.NextDouble() * 0.19f;
                birds.PlayOneShot(birdClips[random.Next(birdClips.Length)], 0.18f + (float)random.NextDouble() * 0.1f);
                nextBirdTime = Time.time + 13 + (float)random.NextDouble() * 17;
            }
        }

        private void FindNearbyWater()
        {
            var origin = viewer.position;
            var nearest = origin;
            var distanceSquared = float.PositiveInfinity;
            for (var ring = 0; ring < 5; ring++)
            {
                var radius = ring * 8f;
                var count = ring == 0 ? 1 : 12;
                for (var i = 0; i < count; i++)
                {
                    var angle = i * Mathf.PI * 2 / count;
                    var point = origin + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
                    if (world.HeightAt(point) >= WorldSampler.WaterLevel - 0.12f) continue;
                    point.y = WorldSampler.WaterLevel + 0.1f;
                    var distance = (point - origin).sqrMagnitude;
                    if (distance >= distanceSquared) continue;
                    distanceSquared = distance;
                    nearest = point;
                }
                if (!float.IsPositiveInfinity(distanceSquared)) break;
            }

            riverTargetVolume = float.IsPositiveInfinity(distanceSquared) ? 0 : 0.27f;
            if (riverTargetVolume > 0) river.transform.position = nearest;
        }

        private static AudioClip CreateNoiseLoop(bool water)
        {
            const int length = SampleRate * 8;
            const int seam = SampleRate / 2;
            var source = new float[length + seam];
            var random = new System.Random(water ? 3827 : 2911);
            var slow = 0f;
            var medium = 0f;
            for (var i = 0; i < source.Length; i++)
            {
                var noise = (float)(random.NextDouble() * 2 - 1);
                slow += (noise - slow) * 0.006f;
                medium += (noise - medium) * (water ? 0.18f : 0.045f);
                source[i] = water ? medium * 0.7f + noise * 0.13f : slow * 2.5f + medium * 0.35f;
            }
            var samples = new float[length];
            for (var i = 0; i < length; i++)
            {
                var sample = source[i + seam];
                if (i >= length - seam)
                {
                    var blend = (float)(i - (length - seam)) / seam;
                    sample = Mathf.Lerp(sample, source[i + seam - length], blend);
                }
                samples[i] = sample;
            }
            var clip = AudioClip.Create(water ? "Stream over stones" : "Canopy wind", length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateBirdPhrase(int variation)
        {
            var samples = new float[SampleRate * 2];
            var phase = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var time = (float)i / SampleRate;
                var syllable = Mathf.FloorToInt(time / 0.24f);
                if (syllable >= 5 + variation) continue;
                var local = time - syllable * 0.24f;
                var duration = syllable % 2 == 0 ? 0.14f : 0.09f;
                if (local >= duration) continue;
                var envelope = Mathf.Sin(Mathf.PI * local / duration);
                envelope *= envelope;
                var frequency = 2100 + variation * 240 + syllable % 3 * 360 + 1000 * local / duration
                    + Mathf.Sin(local * 170) * 170;
                phase += frequency * 2 * Mathf.PI / SampleRate;
                samples[i] = (Mathf.Sin(phase) * 0.45f + Mathf.Sin(phase * 2) * 0.045f) * envelope;
            }
            var clip = AudioClip.Create($"Canopy bird phrase {variation + 1}", samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void ShiftOrigin(Vector3 shift)
        {
            if (river != null) river.transform.position -= shift;
            if (birds != null) birds.transform.position -= shift;
        }

        private void OnDestroy()
        {
            if (world != null) world.OriginShifted -= ShiftOrigin;
            ReleaseSource(wind);
            ReleaseSource(river);
            ReleaseSource(birds);
            if (windClip != null) Destroy(windClip);
            if (riverClip != null) Destroy(riverClip);
            foreach (var clip in birdClips) if (clip != null) Destroy(clip);
        }

        private static void ReleaseSource(AudioSource source)
        {
            if (source == null) return;
            source.Stop();
            Destroy(source.gameObject);
        }
    }
}

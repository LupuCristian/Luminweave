using System;
using ForestExpedition.Rendering;
using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>Recorded canopy wind, nearby flowing water and occasional spatial tree creaks.</summary>
    public sealed class ForestAmbience : MonoBehaviour
    {
        private readonly System.Random random = new System.Random(47391);
        private Transform viewer;
        private ForestWorld world;
        private RecordedAmbientLoop wind, river;
        private AudioSource creaks;
        private AcousticEmitter creakPropagation;
        private AudioClip creakClip;
        private float nextCreak, nextWaterSearch, riverTargetVolume;
        private bool initialized;

        public void Initialize(Transform player, ForestWorld forest)
        {
            if (initialized) throw new InvalidOperationException("Forest ambience has already been initialized.");
            viewer = player != null ? player : throw new ArgumentNullException(nameof(player));
            world = forest != null ? forest : throw new ArgumentNullException(nameof(forest));
            wind = CreateLoop("Recorded wind through trees", "canopy_wind", 0, 5, 60);
            river = CreateLoop("Recorded stream over stones", "river_current", 0.9f, 5, 48);
            var node = new GameObject("Timber moving in the wind");
            node.transform.SetParent(transform, false);
            creaks = node.AddComponent<AudioSource>();
            creaks.playOnAwake = false;
            creaks.spatialBlend = 1;
            creaks.minDistance = 8;
            creaks.maxDistance = 70;
            creaks.dopplerLevel = 0;
            creaks.rolloffMode = AudioRolloffMode.Linear;
            var filter = node.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = 2400;
            creakPropagation = node.AddComponent<AcousticEmitter>(); creakPropagation.Initialize(creaks, 2400);
            creakClip = Resources.Load<AudioClip>("ForestAudio/tree_creak");
            if (creakClip != null) creakClip.LoadAudioData();
            nextCreak = Time.time + 15;
            world.OriginShifted += ShiftOrigin;
            initialized = true;
        }

        private RecordedAmbientLoop CreateLoop(string name, string resource, float spatial, float near, float far)
        {
            var node = new GameObject(name);
            node.transform.SetParent(transform, false);
            var loop = node.AddComponent<RecordedAmbientLoop>();
            loop.Initialize(Resources.Load<AudioClip>("ForestAudio/" + resource), spatial, near, far);
            return loop;
        }

        private void Update()
        {
            if (!initialized || viewer == null) return;
            wind.Gain = 0.13f + Mathf.Clamp01(ForestWeather.WindVelocity.magnitude / 10) * 0.22f
                + ForestWeather.GustStrength * 0.06f;
            wind.Gain *= Mathf.Lerp(1, 0.5f, ForestWeather.ShelterAmount);
            if (Time.time >= nextWaterSearch)
            {
                nextWaterSearch = Time.time + 0.7f;
                FindNearbyWater();
            }
            river.Gain = Mathf.Lerp(river.Gain, riverTargetVolume, 1 - Mathf.Exp(-Time.deltaTime * 1.2f));
            if (creakClip != null && Time.time >= nextCreak)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2;
                float distance = 14 + (float)random.NextDouble() * 20;
                creaks.transform.position = viewer.position + new Vector3(Mathf.Cos(angle) * distance, 5, Mathf.Sin(angle) * distance);
                creaks.pitch = 0.82f + (float)random.NextDouble() * 0.28f;
                creakPropagation.Play(creakClip, 0.12f + ForestWeather.GustStrength * 0.19f, creaks.pitch);
                nextCreak = Time.time + 20 + (float)random.NextDouble() * 28;
            }
        }

        private void FindNearbyWater()
        {
            Vector3 origin = viewer.position;
            Vector3 nearest = origin;
            float distanceSquared = float.PositiveInfinity;
            for (int ring = 0; ring < 5; ring++)
            {
                float radius = ring * 8;
                int count = ring == 0 ? 1 : 12;
                for (int i = 0; i < count; i++)
                {
                    float angle = i * Mathf.PI * 2 / count;
                    Vector3 point = origin + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
                    if (world.HeightAt(point) >= WorldSampler.WaterLevel - 0.12f) continue;
                    point.y = WorldSampler.WaterLevel + 0.1f;
                    float distance = (point - origin).sqrMagnitude;
                    if (distance >= distanceSquared) continue;
                    distanceSquared = distance;
                    nearest = point;
                }
                if (!float.IsPositiveInfinity(distanceSquared)) break;
            }
            riverTargetVolume = float.IsPositiveInfinity(distanceSquared) ? 0 : 0.36f;
            if (riverTargetVolume > 0) river.transform.position = nearest;
        }

        private void ShiftOrigin(Vector3 shift)
        {
            if (river != null) river.transform.position -= shift;
            if (creaks != null) creaks.transform.position -= shift;
        }

        private void OnDestroy()
        {
            if (world != null) world.OriginShifted -= ShiftOrigin;
            if (wind != null) Destroy(wind.gameObject);
            if (river != null) Destroy(river.gameObject);
            if (creaks != null) { creaks.Stop(); Destroy(creaks.gameObject); }
            // Resource clips belong to Unity's shared asset lifetime, not an individual emitter.
        }
    }
}

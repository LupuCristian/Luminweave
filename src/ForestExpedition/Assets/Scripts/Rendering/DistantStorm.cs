using System;
using ForestExpedition.World;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using LightLayerMask = UnityEngine.Rendering.HighDefinition.RenderingLayerMask;

namespace ForestExpedition.Rendering
{
    /// <summary>One distant lightning event at a time; recorded thunder arrives after distance / sound speed.</summary>
    public sealed class DistantStorm : MonoBehaviour
    {
        private readonly System.Random random = new System.Random(92319);
        private Camera view;
        private ForestWorld world;
        private Light lightning;
        private AudioSource thunder;
        private AudioClip thunderClip;
        private float rainStrength, nextStrike, flashStarted = -10, thunderAt = float.PositiveInfinity;
        private float stormDistance;
        private bool initialized;
        public int LightningCount { get; private set; }
        public int ThunderCount { get; private set; }
        public static event Action<float> ThunderHeard;
        public void SetRainStrength(float value) { rainStrength = Mathf.Clamp01(value); }

        public void Initialize(Camera camera, ForestWorld forest, float rainfall)
        {
            view = camera != null ? camera : throw new ArgumentNullException(nameof(camera));
            world = forest != null ? forest : throw new ArgumentNullException(nameof(forest));
            rainStrength = Mathf.Clamp01(rainfall);
            var lightNode = new GameObject("Distant lightning illumination");
            lightNode.transform.SetParent(transform, false);
            lightning = lightNode.AddComponent<Light>();
            lightning.type = LightType.Directional;
            lightning.color = new Color(0.7f, 0.81f, 1);
            lightning.intensity = 0;
            lightning.shadows = LightShadows.None;
            lightning.enabled = false;
            var additional = lightNode.AddComponent<HDAdditionalLightData>();
            additional.SetLightLayer(LightLayerMask.Everything, LightLayerMask.Everything);
            additional.interactsWithSky = false;
            additional.volumetricDimmer = 0.55f;
            var soundNode = new GameObject("Delayed rolling thunder");
            soundNode.transform.SetParent(transform, false);
            thunder = soundNode.AddComponent<AudioSource>();
            thunder.playOnAwake = false;
            thunder.spatialBlend = 0.8f;
            thunder.minDistance = 450;
            thunder.maxDistance = 4000;
            thunder.rolloffMode = AudioRolloffMode.Linear;
            thunder.dopplerLevel = 0;
            thunder.priority = 110;
            var muffling = soundNode.AddComponent<AudioLowPassFilter>();
            muffling.cutoffFrequency = 1900;
            thunderClip = Resources.Load<AudioClip>("ForestAudio/distant_thunder");
            if (thunderClip != null) thunderClip.LoadAudioData();
            nextStrike = Time.time + 15;
            world.OriginShifted += ShiftOrigin;
            initialized = true;
        }

        private void Update()
        {
            if (!initialized) return;
            if (rainStrength > 0.1f && Time.time >= nextStrike) BeginStrike();
            float age = Time.time - flashStarted;
            if (age < 0.7f)
            {
                // Two rounded pulses separated by a small cloud flicker, at most once every 35 seconds.
                float first = Mathf.Exp(-Mathf.Pow((age - 0.065f) * 21, 2));
                float second = Mathf.Exp(-Mathf.Pow((age - 0.24f) * 13, 2)) * 0.55f;
                lightning.intensity = (first + second) * 11000 * rainStrength;
                lightning.enabled = lightning.intensity > 2;
            }
            else lightning.enabled = false;
            if (Time.time < thunderAt) return;
            thunderAt = float.PositiveInfinity;
            if (thunderClip == null) return;
            thunder.pitch = 0.85f + (float)random.NextDouble() * 0.15f;
            float gain = Mathf.Lerp(0.55f, 0.32f, stormDistance / 1800);
            thunder.PlayOneShot(thunderClip, gain);
            ThunderCount++;
            float attenuation = 1 - Mathf.InverseLerp(thunder.minDistance, thunder.maxDistance,
                Vector3.Distance(view.transform.position, thunder.transform.position));
            float audibleGain = gain * thunder.volume * AudioListener.volume * Mathf.Lerp(1, attenuation, thunder.spatialBlend);
            if (!AudioListener.pause && !thunder.mute && thunder.isActiveAndEnabled
                && thunderClip.loadState == AudioDataLoadState.Loaded && audibleGain > 0)
                ThunderHeard?.Invoke(Mathf.Clamp01(audibleGain));
            Debug.Log("FOREST_THUNDER event=" + ThunderCount);
        }

        private void BeginStrike()
        {
            float bearing = (float)random.NextDouble() * Mathf.PI * 2;
            stormDistance = 650 + (float)random.NextDouble() * 1050;
            Vector3 offset = new Vector3(Mathf.Cos(bearing), 0.17f, Mathf.Sin(bearing)).normalized * stormDistance;
            thunder.transform.position = view.transform.position + offset;
            lightning.transform.rotation = Quaternion.LookRotation(-offset.normalized, Vector3.up);
            flashStarted = Time.time;
            thunderAt = Time.time + stormDistance / 343;
            nextStrike = Time.time + 35 + (float)random.NextDouble() * 35;
            LightningCount++;
            Debug.Log("FOREST_LIGHTNING event=" + LightningCount + " distance=" + Mathf.RoundToInt(stormDistance)
                + " thunderDelay=" + (stormDistance / 343).ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        }

        private void ShiftOrigin(Vector3 shift) { if (thunder != null) thunder.transform.position -= shift; }

        private void OnDestroy()
        {
            if (world != null) world.OriginShifted -= ShiftOrigin;
            if (lightning != null) Destroy(lightning.gameObject);
            if (thunder != null) { thunder.Stop(); Destroy(thunder.gameObject); }
        }
    }
}

using System;
using System.Globalization;
using ForestExpedition.Player;
using ForestExpedition.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ForestExpedition.Rendering
{
    /// <summary>Bounded local rainfall and camera immersion; native HDRP water owns optical extinction.</summary>
    public sealed class ForestWeather : MonoBehaviour
    {
        private const int RingCount = 48;
        private readonly System.Random random = new System.Random(70311);
        private readonly LineRenderer[] rings = new LineRenderer[RingCount];
        private readonly float[] ringAges = new float[RingCount];
        private readonly ParticleSystem.Particle[] shiftBuffer = new ParticleSystem.Particle[2400];
        private Camera cameraView;
        private FirstPersonExplorer explorer;
        private ForestWorld world;
        private ParticleSystem rain;
        private ParticleSystem bubbles;
        private ParticleSystemRenderer rainRenderer;
        private Material rainMaterial;
        private Material bubbleMaterial;
        private Material ringMaterial;
        private Texture2D rainTexture;
        private Texture2D bubbleTexture;
        private RecordedAmbientLoop lightRainAudio, heavyRainAudio;
        private readonly AudioLowPassFilter[] rainShelterFilters = new AudioLowPassFilter[4];
        private bool sheltered;
        private DistantStorm storm;
        private AudioSource immersionAudio;
        private AudioClip waterClip;
        private AudioLowPassFilter listenerFilter;
        private Volume immersionVolume;
        private VolumeProfile immersionProfile;
        private float intensity, rainCeiling;
        private double simulationSeconds;
        private bool externalClock;
        private float immersion;
        private float nextRing;
        private float nextBreath;
        private int ringCursor;
        private bool initialized;

        public bool IsUnderwater { get; private set; }
        public static Vector3 WindVelocity { get; private set; } = new Vector3(3, 0, 1.5f);
        public static float GustStrength { get; private set; } = 0.35f;
        public static WeatherConditions Conditions { get; private set; } = WeatherTimeline.Sample(0);
        public float RainIntensity => intensity;
        public double AirTemperatureC => Conditions.AirTemperatureC;
        public static float ShelterAmount { get; private set; }
        public float RainHighFrequencyCutoff => rainShelterFilters[0] != null ? rainShelterFilters[0].cutoffFrequency : 22000;
        public float RainParticlesPerSecond => rain != null ? rain.emission.rateOverTime.constant : 0;
        public void SetShelter(bool value) { sheltered = value; }

        /// <summary>Survival supplies its saved active-play clock; no weather time accrues while paused.</summary>
        public void SetSimulationTime(double elapsedSeconds)
        {
            Conditions = WeatherTimeline.Sample(elapsedSeconds, rainCeiling);
            simulationSeconds = elapsedSeconds; externalClock = true;
            ApplyConditions();
        }

        public void Initialize(Camera camera, FirstPersonExplorer player, ForestWorld forest, Material effectMaterial)
        {
            if (initialized) throw new InvalidOperationException("Weather was already initialized.");
            cameraView = camera != null ? camera : throw new ArgumentNullException(nameof(camera));
            explorer = player != null ? player : throw new ArgumentNullException(nameof(player));
            world = forest != null ? forest : throw new ArgumentNullException(nameof(forest));
            if (effectMaterial == null) throw new ArgumentNullException(nameof(effectMaterial));
            rainCeiling = intensity = ReadRainIntensity();
            Conditions = WeatherTimeline.Sample(0, rainCeiling);
            ShelterAmount = 0;
            rainTexture = CreateParticleTexture(false);
            bubbleTexture = CreateParticleTexture(true);
            rainMaterial = CreateEffectMaterial(effectMaterial, "Blue-hour rain droplets", rainTexture, new Color(0.3f, 0.36f, 0.44f, 0.24f));
            bubbleMaterial = CreateEffectMaterial(effectMaterial, "Breath bubbles", bubbleTexture, new Color(0.35f, 0.48f, 0.44f, 0.45f));
            ringMaterial = CreateEffectMaterial(effectMaterial, "Raindrop water rings", null, new Color(0.18f, 0.27f, 0.27f, 0.3f));
            CreateRain();
            CreateBubbles();
            CreateRings();
            CreateImmersion();
            CreateSound();
            storm = new GameObject("Distant electrical storm").AddComponent<DistantStorm>();
            storm.transform.SetParent(transform, false);
            storm.Initialize(cameraView, world, intensity);
            world.OriginShifted += ShiftOrigin;
            initialized = true;
            ApplyConditions();
        }

        private void CreateRain()
        {
            rain = CreateParticleSystem("Light rain around explorer", rainMaterial, 2400);
            var main = rain.main;
            main.startLifetime = 1.6f;
            main.startSpeed = 17f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.009f, 0.017f);
            main.gravityModifier = 0.15f;
            var shape = rain.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(30, 30, 0.1f);
            var emission = rain.emission;
            emission.enabled = true;
            emission.rateOverTime = 1700 * intensity;
            var velocity = rain.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = 1.4f;
            velocity.z = 0.7f;
            var collision = rain.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.Medium;
            collision.enableDynamicColliders = false;
            collision.lifetimeLoss = 1f;
            collision.maxCollisionShapes = 128;
            rainRenderer = rain.GetComponent<ParticleSystemRenderer>();
            rainRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            rainRenderer.velocityScale = 0.007f;
            rainRenderer.lengthScale = 2f;
            rain.transform.rotation = Quaternion.Euler(90, 0, 0);
            rain.Play();
        }

        private void CreateBubbles()
        {
            bubbles = CreateParticleSystem("Exhaled underwater bubbles", bubbleMaterial, 64);
            var main = bubbles.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.12f, 0.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.037f);
            main.gravityModifier = -0.045f;
            var shape = bubbles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;
            var velocity = bubbles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.y = 0.55f;
            var noise = bubbles.noise;
            noise.enabled = true;
            noise.strength = 0.05f;
            noise.frequency = 0.8f;
            bubbles.Play();
        }

        private ParticleSystem CreateParticleSystem(string label, Material material, int limit)
        {
            var node = new GameObject(label);
            node.transform.SetParent(transform, false);
            var system = node.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = limit;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = system.emission;
            emission.enabled = false;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            return system;
        }

        private void CreateRings()
        {
            var vertices = new Vector3[16];
            for (int i = 0; i < vertices.Length; i++)
            {
                float angle = i * Mathf.PI * 2 / vertices.Length;
                vertices[i] = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            }
            for (int i = 0; i < rings.Length; i++)
            {
                var node = new GameObject("Rain on river");
                node.transform.SetParent(transform, false);
                var ring = node.AddComponent<LineRenderer>();
                ring.sharedMaterial = ringMaterial;
                ring.useWorldSpace = false;
                ring.loop = true;
                ring.positionCount = vertices.Length;
                ring.SetPositions(vertices);
                ring.shadowCastingMode = ShadowCastingMode.Off;
                ring.receiveShadows = false;
                ring.enabled = false;
                rings[i] = ring;
                ringAges[i] = 2;
            }
        }

        private void CreateImmersion()
        {
            listenerFilter = cameraView.gameObject.AddComponent<AudioLowPassFilter>();
            listenerFilter.cutoffFrequency = 22000;
            listenerFilter.lowpassResonanceQ = 1;
            immersionVolume = gameObject.AddComponent<Volume>();
            immersionVolume.isGlobal = true;
            immersionVolume.priority = 25;
            immersionVolume.weight = 0;
            immersionProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            immersionProfile.name = "Underwater camera response";
            immersionVolume.sharedProfile = immersionProfile;
            var adjustment = immersionProfile.Add<ColorAdjustments>();
            adjustment.postExposure.Override(0.8f);
            adjustment.saturation.Override(-16);
            immersionProfile.Add<Vignette>().intensity.Override(0.22f);
            immersionProfile.Add<ChromaticAberration>().intensity.Override(0.08f);
        }

        private void CreateSound()
        {
            lightRainAudio = CreateRainLoop("Rain on leaves", "rain_light");
            heavyRainAudio = CreateRainLoop("Gusting sheets of rainfall", "rain_heavy");
            int filterIndex = 0;
            foreach (RecordedAmbientLoop loop in new[] { lightRainAudio, heavyRainAudio })
                foreach (AudioSource source in loop.GetComponentsInChildren<AudioSource>())
                {
                    var filter = source.gameObject.AddComponent<AudioLowPassFilter>();
                    filter.cutoffFrequency = 22000; filter.lowpassResonanceQ = 1;
                    rainShelterFilters[filterIndex++] = filter;
                }
            var node = new GameObject("Immersion and breath sound");
            node.transform.SetParent(transform, false);
            immersionAudio = node.AddComponent<AudioSource>();
            immersionAudio.playOnAwake = false;
            immersionAudio.spatialBlend = 0;
            waterClip = CreateImmersionSound();
        }

        private RecordedAmbientLoop CreateRainLoop(string name, string resource)
        {
            var node = new GameObject(name);
            node.transform.SetParent(transform, false);
            var loop = node.AddComponent<RecordedAmbientLoop>();
            loop.Initialize(Resources.Load<AudioClip>("ForestAudio/" + resource), 0);
            return loop;
        }

        private void LateUpdate()
        {
            if (!initialized) return;
            UpdateGusts();
            Vector3 eye = cameraView.transform.position;
            bool underwater = eye.y < WorldSampler.WaterLevel - (IsUnderwater ? -0.025f : 0.055f)
                && world.HeightAt(eye) < WorldSampler.WaterLevel - 0.12f;
            if (underwater != IsUnderwater)
            {
                IsUnderwater = underwater;
                immersionAudio.pitch = underwater ? 0.8f : 1.05f;
                immersionAudio.PlayOneShot(waterClip, underwater ? 0.42f : 0.3f);
                nextBreath = Time.time + 0.4f;
                if (!underwater) bubbles.Clear();
            }
            immersion = Mathf.MoveTowards(immersion, IsUnderwater ? 1 : 0, Time.deltaTime * 5);
            listenerFilter.cutoffFrequency = Mathf.Lerp(22000, 550, immersion);
            immersionVolume.weight = immersion;
            rainRenderer.enabled = !IsUnderwater;
            rain.transform.position = eye + Vector3.up * 11f;
            ShelterAmount = Mathf.MoveTowards(ShelterAmount, sheltered ? 1 : 0, Time.deltaTime * 2);
            foreach (AudioLowPassFilter filter in rainShelterFilters)
                if (filter != null) filter.cutoffFrequency = Mathf.Lerp(22000, 3200, ShelterAmount);
            float audibleRain = intensity * (1 - immersion * 0.85f) * Mathf.Lerp(1, 0.68f, ShelterAmount);
            lightRainAudio.Gain = audibleRain * Mathf.Lerp(0.3f, 0.16f, GustStrength);
            heavyRainAudio.Gain = audibleRain * Mathf.Lerp(0.06f, 0.28f, GustStrength);
            if (IsUnderwater && !explorer.IsPaused && Time.time >= nextBreath)
            {
                bubbles.transform.position = eye + cameraView.transform.forward * 0.22f - Vector3.up * 0.13f;
                bubbles.Emit(7 + random.Next(5));
                immersionAudio.pitch = 0.85f + NextFloat() * 0.15f;
                immersionAudio.PlayOneShot(waterClip, 0.11f);
                nextBreath = Time.time + 2.6f + NextFloat();
            }
            UpdateRings(eye);
        }

        private void UpdateGusts()
        {
            if (!externalClock && !explorer.IsPaused && explorer.HasStarted)
            {
                simulationSeconds += Time.deltaTime;
                Conditions = WeatherTimeline.Sample(simulationSeconds, rainCeiling);
            }
            ApplyConditions();
        }

        private void ApplyConditions()
        {
            intensity = (float)Conditions.Rain;
            GustStrength = (float)Conditions.Gust;
            float angle = (float)Conditions.WindHeadingRadians;
            WindVelocity = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (float)Conditions.WindSpeed;
            if (!initialized) return;
            var velocity = rain.velocityOverLifetime;
            velocity.x = WindVelocity.x;
            velocity.z = WindVelocity.z;
            var emission = rain.emission;
            emission.rateOverTime = intensity * Mathf.Lerp(1100, 1800, GustStrength);
            storm.SetRainStrength(intensity);
        }

        private void UpdateRings(Vector3 eye)
        {
            if (intensity > 0 && !IsUnderwater && Time.time >= nextRing)
            {
                nextRing = Time.time + 0.055f / intensity;
                Vector3 ahead = cameraView.transform.forward;
                ahead.y = 0;
                Vector3 point = eye + ahead.normalized * 6 + new Vector3((NextFloat() - 0.5f) * 22, 0, (NextFloat() - 0.5f) * 22);
                if (world.HeightAt(point) < WorldSampler.WaterLevel - 0.04f)
                {
                    int index = ringCursor++ % rings.Length;
                    point.y = WorldSampler.WaterLevel + 0.025f;
                    rings[index].transform.position = point;
                    ringAges[index] = 0;
                }
            }
            for (int i = 0; i < rings.Length; i++)
            {
                if (ringAges[i] >= 1) continue;
                ringAges[i] += Time.deltaTime;
                float life = 1 - ringAges[i];
                rings[i].enabled = life > 0 && !IsUnderwater;
                rings[i].widthMultiplier = 0.006f * Mathf.Max(0, life);
                rings[i].transform.localScale = Vector3.one * (0.025f + ringAges[i] * 0.22f);
            }
        }

        private void ShiftOrigin(Vector3 shift)
        {
            ShiftParticles(rain, shift);
            ShiftParticles(bubbles, shift);
            foreach (LineRenderer ring in rings) if (ring != null) ring.transform.position -= shift;
        }

        private void ShiftParticles(ParticleSystem particles, Vector3 shift)
        {
            int count = particles.GetParticles(shiftBuffer);
            for (int i = 0; i < count; i++) shiftBuffer[i].position -= shift;
            particles.SetParticles(shiftBuffer, count);
        }

        private static Material CreateEffectMaterial(Material source, string label, Texture texture, Color color)
        {
            var material = new Material(source) { name = label };
            material.SetColor("_UnlitColor", color);
            material.SetColor("_EmissiveColor", new Color(color.r, color.g, color.b));
            material.SetFloat("_EmissiveExposureWeight", 0);
            if (texture != null) material.SetTexture("_UnlitColorMap", texture);
            return material;
        }

        private static Texture2D CreateParticleTexture(bool bubble)
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = bubble ? "Bubble rim" : "Soft rain streak", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) / size * 2 - 1;
                    float py = (y + 0.5f) / size * 2 - 1;
                    float radius = Mathf.Sqrt(px * px + py * py);
                    float alpha = bubble ? Mathf.Exp(-Mathf.Pow((radius - 0.74f) * 13, 2))
                        : Mathf.Exp(-px * px * 22) * Mathf.Pow(Mathf.Max(0, 1 - py * py), 2);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static AudioClip CreateImmersionSound()
        {
            const int rate = 24000;
            const int count = rate;
            var samples = new float[count];
            var noise = new System.Random(3721);
            float filtered = 0;
            for (int i = 0; i < count; i++)
            {
                float time = (float)i / rate;
                float value = (float)noise.NextDouble() * 2 - 1;
                filtered = Mathf.Lerp(filtered, value, 0.075f);
                float envelope = Mathf.Min(time * 60, 1) * Mathf.Exp(-time * 5);
                samples[i] = (filtered * 0.8f + Mathf.Sin(time * (900 - 440 * time)) * 0.15f) * envelope;
            }
            var clip = AudioClip.Create("Water immersion", count, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float ReadRainIntensity()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(arguments, "--rain");
            return index >= 0 && index + 1 < arguments.Length
                && float.TryParse(arguments[index + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                && !float.IsNaN(value) ? Mathf.Clamp01(value) : 0.85f;
        }

        private float NextFloat() => (float)random.NextDouble();

        private void OnDestroy()
        {
            if (world != null) world.OriginShifted -= ShiftOrigin;
            if (listenerFilter != null) Destroy(listenerFilter);
            if (rain != null) Destroy(rain.gameObject);
            if (bubbles != null) Destroy(bubbles.gameObject);
            foreach (LineRenderer ring in rings) if (ring != null) Destroy(ring.gameObject);
            if (lightRainAudio != null) Destroy(lightRainAudio.gameObject);
            if (heavyRainAudio != null) Destroy(heavyRainAudio.gameObject);
            if (storm != null) Destroy(storm.gameObject);
            if (immersionAudio != null) { immersionAudio.Stop(); Destroy(immersionAudio.gameObject); }
            if (immersionVolume != null) Destroy(immersionVolume);
            if (rainMaterial != null) Destroy(rainMaterial);
            if (bubbleMaterial != null) Destroy(bubbleMaterial);
            if (ringMaterial != null) Destroy(ringMaterial);
            if (rainTexture != null) Destroy(rainTexture);
            if (bubbleTexture != null) Destroy(bubbleTexture);
            if (waterClip != null) Destroy(waterClip);
            if (immersionProfile != null) Destroy(immersionProfile);
        }
    }
}

using System;
using System.Collections.Generic;
using ForestExpedition.World;
using ForestExpedition.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ForestExpedition.Survival
{
    /// <summary>At most four camp presentations; durable state stays in global coordinates in SurvivalSession.</summary>
    public sealed class CampSystem : MonoBehaviour
    {
        private sealed class View
        {
            public int Id;
            public GameObject Root;
            public ParticleSystem Flame;
            public ParticleSystem Smoke, Embers;
            public HDAdditionalLightData Light;
            public Light Lamp;
            public AudioSource Audio;
        }
        private readonly Dictionary<int, View> views = new Dictionary<int, View>(SurvivalSession.MaximumCamps);
        private readonly Collider[] overlaps = new Collider[32];
        private readonly List<int> retired = new List<int>(SurvivalSession.MaximumCamps);
        private ForestWorld world;
        private SurvivalSession session;
        private Material canvas, stone, wood, flameMaterial, emberMaterial, smokeMaterial;
        private Texture2D flameTexture, emberTexture, smokeTexture;
        private AudioClip crackle;
        private bool ownsCrackle;
        public IReadOnlyList<SurvivalCamp> Entries => session.Camps;
        public int Count => session.Camps.Count;
        public bool RecordedFireAudioLoaded => !ownsCrackle && crackle != null && crackle.loadState == AudioDataLoadState.Loaded;
        internal GameObject Presentation(int id) => views.TryGetValue(id, out View presentation) ? presentation.Root : null;

        public void Initialize(ForestWorld forest, SurvivalSession state)
        {
            world = forest; session = state;
            ForestAssets assets = Resources.Load<ForestAssets>("ForestAssets");
            canvas = new Material(Shader.Find("HDRP/Lit")) { name = "Camp canvas fallback" };
            canvas.SetColor("_BaseColor", new Color(0.19f, 0.23f, 0.17f)); canvas.SetFloat("_Smoothness", 0.2f); HDMaterial.ValidateMaterial(canvas);
            stone = assets.RockMaterial; wood = assets.BarkMaterial;
            Material retained = Resources.Load<Material>("ForestEffects/BloodCloud");
            if (retained == null) throw new InvalidOperationException("Missing retained transparent camp effect material.");
            // The retained unlit path always samples its color map: its hot core and orange
            // edges remain distinct instead of adding uniform emission to a soft blood mask.
            flameTexture = CreateFlameTexture();
            flameMaterial = new Material(assets.RippleMaterial) { name = "Camp flame tongues" };
            flameMaterial.SetTexture("_UnlitColorMap", flameTexture);
            flameMaterial.SetColor("_UnlitColor", new Color(1.6f, 1.6f, 1.6f, 0.92f));
            flameMaterial.SetColor("_EmissiveColor", Color.black);
            emberTexture = CreateWispTexture(false);
            emberMaterial = new Material(assets.RippleMaterial) { name = "Small glowing camp embers" };
            emberMaterial.SetTexture("_UnlitColorMap", emberTexture);
            emberMaterial.SetColor("_UnlitColor", new Color(3, 0.7f, 0.035f, 0.9f));
            emberMaterial.SetColor("_EmissiveColor", Color.black);
            smokeTexture = CreateWispTexture(true);
            smokeMaterial = new Material(retained) { name = "Thin campfire smoke" };
            smokeMaterial.SetTexture("_BaseColorMap", smokeTexture);
            smokeMaterial.SetColor("_BaseColor", new Color(0.11f, 0.12f, 0.13f, 0.075f));
            smokeMaterial.SetColor("_EmissiveColor", Color.black);
            crackle = Resources.Load<AudioClip>("ForestCamp/fire_crackle"); ownsCrackle = crackle == null;
            if (ownsCrackle) crackle = CreateCrackle(); else crackle.LoadAudioData();
            world.OriginShifted += ShiftOrigin;
            Synchronize();
        }

        public void SetSession(SurvivalSession state) { session = state; Synchronize(); }
        public Vector3 Position(SurvivalCamp camp) => new Vector3((float)(camp.GlobalX - world.OriginX), (float)camp.GroundY, (float)(camp.GlobalZ - world.OriginZ));
        public Vector3 FirePosition(SurvivalCamp camp) => Position(camp) + Quaternion.Euler(0, camp.Heading, 0) * new Vector3(0, 0, 2.5f);
        public SurvivalCamp Nearest(Vector3 point, float range = 4)
        {
            SurvivalCamp closest = null; float best = range * range;
            foreach (SurvivalCamp camp in Entries)
            {
                float distance = Mathf.Min((point - Position(camp)).sqrMagnitude, (point - FirePosition(camp)).sqrMagnitude);
                if (distance < best) { best = distance; closest = camp; }
            }
            return closest;
        }
        public bool IsSheltered(Vector3 eye)
        {
            foreach (SurvivalCamp camp in Entries)
            {
                Vector3 local = Quaternion.Inverse(Quaternion.Euler(0, camp.Heading, 0)) * (eye - Position(camp));
                float roof = 1.62f - Mathf.Abs(local.x) * 1.02f;
                if (Mathf.Abs(local.x) < 1.16f && Mathf.Abs(local.z) < 1.36f && local.y >= 0 && local.y < roof) return true;
            }
            return false;
        }
        public float HeatAt(Vector3 point)
        {
            float heat = 0;
            foreach (SurvivalCamp camp in Entries)
            {
                if (!camp.IsLit) continue;
                Vector3 fire = FirePosition(camp) + Vector3.up * 0.45f;
                float distance = Vector3.Distance(point, fire);
                if (distance >= 4) continue;
                if (Physics.Linecast(fire, point, out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && hit.distance < distance - 0.35f) continue;
                heat = Mathf.Max(heat, Mathf.Clamp01(1 - distance / 4));
            }
            return heat;
        }

        public SurvivalActionResult ValidatePlacement(Vector3 position, float heading)
        {
            if (!world.IsReady) return SurvivalActionResult.Fail("Wait for the ground to finish loading.");
            Quaternion rotation = Quaternion.Euler(0, heading, 0);
            float centerHeight = world.HeightAt(position), minimum = centerHeight, maximum = centerHeight;
            foreach (Vector3 offset in new[] { new Vector3(-1.95f,0,-1.9f), new Vector3(1.95f,0,-1.9f),
                new Vector3(-1.95f,0,1.9f), new Vector3(1.95f,0,1.9f), new Vector3(0,0,3.3f) })
            {
                Vector3 sample = position + rotation * offset;
                float height = world.HeightAt(sample); minimum = Mathf.Min(minimum, height); maximum = Mathf.Max(maximum, height);
            }
            if (minimum < WorldSampler.WaterLevel + 0.35f) return SurvivalActionResult.Fail("Pitch the tent on dry ground above the river.");
            if (maximum - minimum > 0.32f) return SurvivalActionResult.Fail("Find a flatter patch for the tent and its doorway.");
            position.y = centerHeight;
            int count = Physics.OverlapBoxNonAlloc(position + rotation * new Vector3(0, 0.85f, 0.65f),
                new Vector3(2, 0.78f, 2.65f), overlaps, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length) return SurvivalActionResult.Fail("This patch is too crowded for a camp.");
            for (int i = 0; i < count; i++)
                if (!(overlaps[i] is TerrainCollider)) return SurvivalActionResult.Fail("Keep the tent, fire and doorway clear of trees, rocks and objects.");
            // Tree capsules describe the trunk; reserve another metre for low branches and
            // guy ropes so a physically clear trunk does not put foliage through the canvas.
            count = Physics.OverlapBoxNonAlloc(position + rotation * new Vector3(0, 1, 0.6f),
                new Vector3(3, 0.95f, 3.6f), overlaps, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length) return SurvivalActionResult.Fail("Leave more clearance from the nearby tree canopy.");
            for (int i = 0; i < count; i++)
                if (overlaps[i].GetComponent<TreeResponse>() != null)
                    return SurvivalActionResult.Fail("Leave room between the tent and low tree branches.");
            foreach (SurvivalCamp camp in Entries)
                if ((Position(camp) - position).sqrMagnitude < 10 * 10) return SurvivalActionResult.Fail("Leave more space between camps.");
            return SurvivalActionResult.Ok("Clear, dry camp site.");
        }

        public void Synchronize()
        {
            retired.Clear();
            foreach (var pair in views) if (session.FindCamp(pair.Key) == null) retired.Add(pair.Key);
            foreach (int id in retired) { Destroy(views[id].Root); views.Remove(id); }
            foreach (SurvivalCamp camp in Entries)
            {
                if (!views.TryGetValue(camp.Id, out View presentation)) { presentation = CreateView(camp); views.Add(camp.Id, presentation); }
                presentation.Root.transform.SetPositionAndRotation(Position(camp), Quaternion.Euler(0, camp.Heading, 0));
                bool visible = Vector3.Distance(presentation.Root.transform.position, Camera.main.transform.position) < 400;
                presentation.Root.SetActive(visible);
                if (!visible) continue;
                presentation.Lamp.enabled = camp.IsLit;
                if (camp.IsLit)
                {
                    if (!presentation.Flame.isPlaying) presentation.Flame.Play();
                    if (!presentation.Audio.isPlaying) presentation.Audio.Play();
                    SetFireWind(presentation.Flame, 0.012f);
                    SetFireWind(presentation.Smoke, 0.045f);
                    SetFireWind(presentation.Embers, 0.025f);
                    presentation.Lamp.intensity = 550 + Mathf.Sin(Time.time * 8.3f + camp.Id) * 85 + Mathf.Sin(Time.time * 17.1f) * 35;
                }
                else
                {
                    if (presentation.Flame.isPlaying) presentation.Flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    if (presentation.Audio.isPlaying) presentation.Audio.Stop();
                }
            }
        }

        private View CreateView(SurvivalCamp camp)
        {
            var root = new GameObject("Camp " + camp.Id); root.transform.SetParent(transform, false);
            CreateModel("ForestCamp/tent", root.transform, Vector3.zero, canvas);
            CreateModel("ForestCamp/fire_ring", root.transform, new Vector3(0, 0, 2.5f), stone);
            GameObject logModel = CreateModel("ForestCamp/camp_log", root.transform, new Vector3(1.1f, 0, 2.5f), wood);
            // These thin side/back shapes leave the +Z entrance open. Crouch under the real canopy.
            AddBox(root, new Vector3(-1.19f, 0.42f, 0), new Vector3(0.06f, 0.84f, 2.8f));
            AddBox(root, new Vector3(1.19f, 0.42f, 0), new Vector3(0.06f, 0.84f, 2.8f));
            AddBox(root, new Vector3(0, 0.5f, -1.38f), new Vector3(2.4f, 1, 0.06f));
            AddBox(root, new Vector3(-0.835f, 0.43f, 1.38f), new Vector3(0.75f, 0.86f, 0.06f));
            AddBox(root, new Vector3(0.835f, 0.43f, 1.38f), new Vector3(0.75f, 0.86f, 0.06f));
            for (int side = -1; side <= 1; side += 2)
            {
                var roof = new GameObject("Tent pitched roof collider"); roof.transform.SetParent(root.transform, false);
                roof.transform.localPosition = new Vector3(side * 0.6f, 1, 0); roof.transform.localRotation = Quaternion.Euler(0, 0, -side * 45);
                roof.AddComponent<BoxCollider>().size = new Vector3(1.72f, 0.045f, 2.8f);
            }
            for (int i = 0; i < 10; i++)
            {
                float angle = i * Mathf.PI * 2 / 10;
                SphereCollider ring = root.AddComponent<SphereCollider>(); ring.center = new Vector3(Mathf.Cos(angle) * 0.40f, 0.08f, 2.5f + Mathf.Sin(angle) * 0.40f); ring.radius = 0.10f;
            }
            // The source log runs along X. A guessed Z-axis capsule left both
            // visible ends pass-through and blocked an invisible crosswise bar.
            // Camp logs are static: use their actual bark/end/branch surfaces.
            foreach (MeshFilter part in logModel.GetComponentsInChildren<MeshFilter>())
                if (part.sharedMesh != null) part.gameObject.AddComponent<MeshCollider>().sharedMesh = part.sharedMesh;
            var fire = new GameObject("Camp fire"); fire.transform.SetParent(root.transform, false); fire.transform.localPosition = new Vector3(0, 0.17f, 2.5f);
            ParticleSystem particles = CreateFlameTongues(fire);
            ParticleSystem smoke = CreateSecondaryFireParticles(fire.transform, true);
            ParticleSystem embers = CreateSecondaryFireParticles(fire.transform, false);
            var lamp = new GameObject("Campfire warm light"); lamp.transform.SetParent(root.transform, false); lamp.transform.localPosition = new Vector3(0, 0.55f, 2.5f);
            var light = lamp.AddComponent<Light>(); light.type = LightType.Point; light.color = new Color(1, 0.37f, 0.12f); light.range = 7; light.shadows = LightShadows.None;
            var hd = lamp.AddComponent<HDAdditionalLightData>(); light.lightUnit = LightUnit.Candela; light.intensity = 550;
            hd.lightlayersMask = UnityEngine.Rendering.HighDefinition.RenderingLayerMask.Everything; hd.volumetricDimmer = 0.12f; light.enabled = false;
            var voice = fire.AddComponent<AudioSource>(); voice.clip = crackle; voice.loop = true; voice.playOnAwake = false;
            voice.spatialBlend = 1; voice.minDistance = 1; voice.maxDistance = 18; voice.volume = 0.38f; voice.dopplerLevel = 0;
            voice.gameObject.AddComponent<AcousticEmitter>().Initialize(voice);
            return new View { Id = camp.Id, Root = root, Flame = particles, Smoke = smoke, Embers = embers, Light = hd, Lamp = light, Audio = voice };
        }

        private ParticleSystem CreateFlameTongues(GameObject node)
        {
            ParticleSystem particles = CreateFireParticles(node, flameMaterial, 32, 17);
            var main = particles.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.68f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.17f, 0.34f);
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.12f, 0.19f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(0.26f, 0.40f);
            main.startSizeZ = 0.12f;
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.13f, 0.13f);
            var shape = particles.shape; shape.angle = 6; shape.radius = 0.13f;
            var size = particles.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.65f), new Keyframe(0.25f, 1), new Keyframe(0.7f, 0.68f), new Keyframe(1, 0)));
            var noise = particles.noise; noise.enabled = true; noise.separateAxes = true;
            noise.strengthX = 0.033f; noise.strengthY = 0.012f; noise.strengthZ = 0.033f;
            noise.frequency = 4; noise.scrollSpeed = 0.65f; noise.quality = ParticleSystemNoiseQuality.Low;
            var animation = particles.textureSheetAnimation; animation.enabled = true;
            animation.numTilesX = 4; animation.numTilesY = 2;
            animation.animation = ParticleSystemAnimationType.WholeSheet;
            animation.frameOverTime = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0, 1, 1));
            animation.startFrame = new ParticleSystem.MinMaxCurve(0, 1);
            particles.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.VerticalBillboard;
            return particles;
        }

        private ParticleSystem CreateSecondaryFireParticles(Transform parent, bool smoke)
        {
            var node = new GameObject(smoke ? "Fine smoke above coals" : "Occasional rising embers");
            node.transform.SetParent(parent, false); node.transform.localPosition = Vector3.up * (smoke ? 0.22f : 0.025f);
            ParticleSystem particles = CreateFireParticles(node, smoke ? smokeMaterial : emberMaterial, smoke ? 20 : 12, smoke ? 3 : 3.5f);
            var main = particles.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(smoke ? 1.6f : 0.55f, smoke ? 2.5f : 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(smoke ? 0.22f : 0.42f, smoke ? 0.34f : 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(smoke ? 0.13f : 0.007f, smoke ? 0.22f : 0.012f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.gravityModifier = smoke ? 0 : 0.035f;
            var shape = particles.shape; shape.radius = smoke ? 0.1f : 0.12f; shape.angle = smoke ? 9 : 17;
            var size = particles.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, smoke
                ? new AnimationCurve(new Keyframe(0, 0.4f), new Keyframe(0.6f, 2.4f), new Keyframe(0.85f, 2.9f), new Keyframe(1, 0))
                : new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(0.2f, 1), new Keyframe(1, 0)));
            return particles;
        }

        private static ParticleSystem CreateFireParticles(GameObject node, Material material, int capacity, float rate)
        {
            var particles = node.AddComponent<ParticleSystem>(); particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main; main.playOnAwake = false; main.loop = true; main.maxParticles = capacity;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.cullingMode = ParticleSystemCullingMode.Pause;
            var shape = particles.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.rotation = new Vector3(-90, 0, 0);
            var emission = particles.emission; emission.rateOverTime = rate;
            var renderer = particles.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            return particles;
        }

        private static void SetFireWind(ParticleSystem particles, float factor)
        {
            var velocity = particles.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = ForestWeather.WindVelocity.x * factor; velocity.z = ForestWeather.WindVelocity.z * factor;
        }

        private GameObject CreateModel(string resource, Transform parent, Vector3 point, Material fallback)
        {
            GameObject model = Resources.Load<GameObject>(resource);
            if (model != null)
            { GameObject instance = Instantiate(model, parent); instance.transform.localPosition = point; return instance; }
            // Development fallback is replaced by the supplied authored Resources/ForestCamp FBX models.
            GameObject primitive = GameObject.CreatePrimitive(resource.EndsWith("tent", StringComparison.Ordinal) ? PrimitiveType.Cube : PrimitiveType.Cylinder);
            Destroy(primitive.GetComponent<Collider>()); primitive.transform.SetParent(parent, false);
            primitive.transform.localPosition = point + Vector3.up * 0.15f;
            primitive.transform.localScale = resource.EndsWith("tent", StringComparison.Ordinal) ? new Vector3(2.4f, 0.12f, 2.8f) : new Vector3(0.9f, 0.12f, 0.9f);
            primitive.GetComponent<Renderer>().sharedMaterial = fallback;
            return primitive;
        }
        private static void AddBox(GameObject parent, Vector3 center, Vector3 size)
        { BoxCollider box = parent.AddComponent<BoxCollider>(); box.center = center; box.size = size; }
        private void ShiftOrigin(Vector3 shift) { foreach (View presentation in views.Values) presentation.Root.transform.position -= shift; }
        private static Texture2D CreateFlameTexture()
        {
            const int width = 64, height = 128, atlasSize = 256;
            var texture = new Texture2D(atlasSize, atlasSize, TextureFormat.RGBA32, true)
                { name = "Eight-frame tapered flame atlas", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[atlasSize * atlasSize];
            for (int frame = 0; frame < 8; frame++)
                for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                {
                    float h = (y + 0.5f) / height, u = (x + 0.5f) / width * 2 - 1, phase = frame * Mathf.PI * 0.25f;
                    float curl = (Mathf.Sin(h * 6 + phase) * 0.14f + Mathf.Sin(h * 15 - phase) * 0.055f) * h;
                    float halfWidth = (0.49f * Mathf.Pow(1 - h, 0.86f) + 0.012f)
                        * Mathf.Lerp(0.73f, 1, Mathf.PerlinNoise(h * 10, frame * 0.41f));
                    float core = Mathf.Clamp01(1 - Mathf.Abs(u - curl) / halfWidth);
                    float alpha = Mathf.SmoothStep(0, 1, core * 5) * Mathf.Clamp01(h * 18) * Mathf.Clamp01((1 - h) * 30);
                    float heat = Mathf.Pow(core, 1.8f) * Mathf.Pow(1 - h, 0.65f);
                    Color color = Color.Lerp(new Color(1, 0.065f, 0.001f), new Color(1, 0.9f, 0.52f), Mathf.Pow(heat, 0.7f));
                    color.a = alpha;
                    pixels[(frame / 4 * height + y) * atlasSize + frame % 4 * width + x] = color;
                }
            texture.SetPixels(pixels); texture.Apply(true, true); return texture;
        }

        private static Texture2D CreateWispTexture(bool smoke)
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
                { name = smoke ? "Irregular low-density smoke" : "Fine ember glow", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2 - 1, dy = (y + 0.5f) / size * 2 - 1;
                float alpha = Mathf.Pow(Mathf.Clamp01(1 - dx * dx - dy * dy), smoke ? 2.5f : 0.7f);
                if (smoke) alpha *= Mathf.PerlinNoise(x * 0.12f, y * 0.15f) * Mathf.PerlinNoise(x * 0.25f + 7, y * 0.21f);
                pixels[y * size + x] = new Color(1, 1, 1, alpha);
            }
            texture.SetPixels(pixels); texture.Apply(true, true); return texture;
        }
        private static AudioClip CreateCrackle()
        {
            const int rate = 22050; var random = new System.Random(731); var samples = new float[rate * 4];
            float filtered = 0, pop = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float noise = (float)random.NextDouble() * 2 - 1; filtered += (noise - filtered) * 0.055f;
                if (random.NextDouble() < 0.00045) pop = 0.25f + (float)random.NextDouble() * 0.5f;
                pop *= 0.96f; samples[i] = filtered * 0.34f + noise * pop;
            }
            var clip = AudioClip.Create("Procedural campfire crackle", samples.Length, 1, rate, false); clip.SetData(samples, 0); return clip;
        }
        private void OnDestroy()
        {
            if (world != null) world.OriginShifted -= ShiftOrigin;
            foreach (View view in views.Values) if (view.Root != null) Destroy(view.Root);
            if (canvas != null) Destroy(canvas); if (flameMaterial != null) Destroy(flameMaterial);
            if (emberMaterial != null) Destroy(emberMaterial); if (smokeMaterial != null) Destroy(smokeMaterial);
            if (flameTexture != null) Destroy(flameTexture); if (emberTexture != null) Destroy(emberTexture); if (smokeTexture != null) Destroy(smokeTexture);
            if (ownsCrackle && crackle != null) Destroy(crackle);
        }
    }
}

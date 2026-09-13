using ForestExpedition.Player;
using ForestExpedition.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ForestExpedition.World
{
    /// <summary>Surface-specific bullet contact presentation with bounded marks, debris, ripples and spatial voices.</summary>
    public sealed class BallisticImpactEffects : MonoBehaviour
    {
        private sealed class Mark
        {
            public Transform Node, Surface;
            public Vector3 LocalPoint, LocalNormal;
            public float Expires, Size, Roll;
        }

        private sealed class Fragment
        {
            public Transform Node;
            public MeshRenderer Renderer;
            public Vector3 Position, Velocity, Spin, Scale;
            public Quaternion Rotation;
            public float Expires;
            public bool Active, Bounced;
        }

        private sealed class Ring
        {
            public LineRenderer Line;
            public Vector3 Position;
            public float Born = -10, Strength;
        }

        private sealed class Puff
        {
            public GameObject Node;
            public MeshRenderer Renderer;
            public Vector3 Position, Velocity;
            public Color Color;
            public float Born = -10, Size, Expansion;
        }

        private sealed class Crown
        {
            public GameObject Node;
            public Vector3 Position;
            public float Born = -10, Strength;
        }

        private readonly Mark[] marks = new Mark[48];
        private readonly Fragment[] fragments = new Fragment[112];
        private readonly Ring[] rings = new Ring[12];
        private readonly AudioSource[] voices = new AudioSource[12];
        private readonly AcousticEmitter[] acoustics = new AcousticEmitter[12];
        private readonly AudioClip[] sounds = new AudioClip[5];
        private readonly bool[] ownsSound = new bool[5];
        private readonly Puff[] puffs = new Puff[16];
        private readonly Crown[] crowns = new Crown[6];
        private readonly MaterialPropertyBlock puffProperties = new MaterialPropertyBlock();
        private readonly Material[] fragmentMaterials = new Material[5];
        private readonly Material[] markMaterials = new Material[5];
        private readonly int[] surfaceCounts = new int[5];
        private readonly System.Random random = new System.Random(78291);
        private Mesh fragmentMesh, markMesh, crownMesh;
        private Material rippleMaterial, dustMaterial, crownMaterial, sparkMaterial;
        private Texture2D markTexture, dustTexture;
        private Camera view;
        private int markCursor, fragmentCursor, ringCursor, voiceCursor, puffCursor, crownCursor;
        private bool initialized;
        public int TotalImpacts { get; private set; }
        public int ActiveMarks { get; private set; }
        public int ActiveFragments { get; private set; }
        public int ActiveDust { get; private set; }
        public int ActiveWaterCrowns { get; private set; }
        public float LastImpactEnergy { get; private set; }
        public int LastFragmentCount { get; private set; }
        public float LastMarkSize { get; private set; }
        public float LastWaterCrownHeight { get; private set; }
        public int ImpactsFor(BallisticSurface surface) => surfaceCounts[(int)surface];

        public void Initialize()
        {
            if (initialized) throw new System.InvalidOperationException("Impact effects already initialized.");
            view = Camera.main;
            fragmentMesh = CreateFragment();
            sparkMaterial = new Material(Shader.Find("HDRP/Unlit")) { name = "Brief glancing stone fleck" };
            sparkMaterial.SetColor("_UnlitColor", new Color(3, 1.1f, 0.22f));
            markMesh = CreateMarkQuad();
            markTexture = CreateMarkTexture();
            for (var i = 0; i < 5; i++)
            {
                var surface = (BallisticSurface)i;
                fragmentMaterials[i] = new Material(Shader.Find("HDRP/Lit")) { name = surface + " impact fragments" };
                fragmentMaterials[i].SetColor("_BaseColor", SurfaceColor(surface));
                fragmentMaterials[i].SetFloat("_Smoothness", surface == BallisticSurface.Water ? 0.85f : 0.18f);
                HDMaterial.ValidateMaterial(fragmentMaterials[i]);
                markMaterials[i] = new Material(Shader.Find("HDRP/Lit")) { name = surface + " impact mark" };
                markMaterials[i].SetTexture("_BaseColorMap", markTexture);
                markMaterials[i].SetColor("_BaseColor", SurfaceColor(surface) * 0.32f + new Color(0, 0, 0, 0.68f));
                markMaterials[i].SetFloat("_AlphaCutoffEnable", 1);
                markMaterials[i].SetFloat("_AlphaCutoff", 0.22f);
                markMaterials[i].SetFloat("_Smoothness", 0.1f);
                HDMaterial.ValidateMaterial(markMaterials[i]);
                string recording = surface == BallisticSurface.Wood ? "wood03" : surface == BallisticSurface.Stone ? "stone01"
                    : surface == BallisticSurface.Soil || surface == BallisticSurface.Flesh ? "mud02" : null;
                sounds[i] = recording != null ? Resources.Load<AudioClip>("ForestFoley/" + recording) : null;
                ownsSound[i] = sounds[i] == null;
                if (ownsSound[i]) sounds[i] = CreateImpactSound(surface);
                else sounds[i].LoadAudioData();
            }
            var transparent = Resources.Load<Material>("ForestEffects/BloodCloud");
            if (transparent == null) throw new System.InvalidOperationException("Missing impact material variants; run ImpactAssetPreparation.Prepare.");
            dustMaterial = new Material(transparent) { name = "Material-specific contact dust" };
            dustTexture = BloodEffects.CreateDiffusionMask();
            dustMaterial.SetTexture("_BaseColorMap", dustTexture);
            dustMaterial.SetFloat("_Smoothness", 0);
            for (int i = 0; i < puffs.Length; i++)
            {
                var node = new GameObject("Contact dust " + i); node.transform.SetParent(transform, false);
                node.AddComponent<MeshFilter>().sharedMesh = markMesh;
                var renderer = node.AddComponent<MeshRenderer>(); renderer.sharedMaterial = dustMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off; node.SetActive(false);
                puffs[i] = new Puff { Node = node, Renderer = renderer };
            }
            crownMaterial = new Material(transparent) { name = "Short water impact sheet" };
            crownMaterial.SetColor("_BaseColor", new Color(0.48f, 0.68f, 0.64f, 0.42f));
            crownMaterial.SetFloat("_Smoothness", 0.92f);
            crownMesh = CreateWaterCrown();
            for (int i = 0; i < crowns.Length; i++)
            {
                var node = new GameObject("Water impact crown " + i); node.transform.SetParent(transform, false);
                node.AddComponent<MeshFilter>().sharedMesh = crownMesh;
                var renderer = node.AddComponent<MeshRenderer>(); renderer.sharedMaterial = crownMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off; node.SetActive(false);
                crowns[i] = new Crown { Node = node };
            }
            for (var i = 0; i < marks.Length; i++)
            {
                var node = new GameObject("Surface impact mark " + i);
                node.transform.SetParent(transform, false);
                node.AddComponent<MeshFilter>().sharedMesh = markMesh;
                var renderer = node.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                node.SetActive(false);
                marks[i] = new Mark { Node = node.transform };
            }
            for (var i = 0; i < fragments.Length; i++)
            {
                var node = new GameObject("Impact debris " + i);
                node.transform.SetParent(transform, false);
                node.AddComponent<MeshFilter>().sharedMesh = fragmentMesh;
                var renderer = node.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                node.SetActive(false);
                fragments[i] = new Fragment { Node = node.transform, Renderer = renderer };
            }
            rippleMaterial = new Material(Shader.Find("HDRP/Unlit")) { name = "Ballistic water rings" };
            rippleMaterial.SetColor("_UnlitColor", new Color(0.56f, 0.75f, 0.7f, 0.3f));
            rippleMaterial.SetFloat("_SurfaceType", 1);
            HDMaterial.ValidateMaterial(rippleMaterial);
            var circle = new Vector3[36];
            for (var i = 0; i < circle.Length; i++)
            {
                var angle = i * Mathf.PI * 2 / circle.Length;
                circle[i] = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            }
            for (var i = 0; i < rings.Length; i++)
            {
                var node = new GameObject("Ballistic water ring " + i);
                node.transform.SetParent(transform, false);
                var line = node.AddComponent<LineRenderer>();
                line.sharedMaterial = rippleMaterial;
                line.useWorldSpace = false;
                line.loop = true;
                line.positionCount = circle.Length;
                line.SetPositions(circle);
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.enabled = false;
                rings[i] = new Ring { Line = line };
            }
            for (var i = 0; i < voices.Length; i++)
            {
                var node = new GameObject("Ballistic contact voice " + i);
                node.transform.SetParent(transform, false);
                var voice = node.AddComponent<AudioSource>();
                voice.spatialBlend = 1;
                voice.playOnAwake = false;
                voice.minDistance = 3;
                voice.maxDistance = 90;
                voice.dopplerLevel = 0;
                voice.rolloffMode = AudioRolloffMode.Logarithmic;
                voices[i] = voice;
                acoustics[i] = node.AddComponent<AcousticEmitter>(); acoustics[i].Initialize(voice);
            }
            initialized = true;
        }

        public void PlayContact(Vector3 point, Vector3 normal)
        {
            normal = normal.sqrMagnitude > 0.01f ? normal.normalized : Vector3.up;
            bool water = Mathf.Abs(point.y - WorldSampler.WaterLevel) < 0.08f;
            bool physical = Physics.Raycast(point + normal * 0.15f, -normal, out RaycastHit contact,
                0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            BallisticSurface surface = water && !physical ? BallisticSurface.Water
                : physical ? BallisticProjectileSystem.Classify(contact.collider) : BallisticSurface.Soil;
            Play(new BallisticHit(0, point, normal, -normal, 0, 8, 12, physical ? contact.collider : null, surface));
        }

        public void Play(BallisticHit hit)
        {
            if (!initialized) return;
            TotalImpacts++;
            surfaceCounts[(int)hit.Surface]++;
            float energy = hit.EnergyScale;
            float strength = Mathf.Sqrt(energy);
            float contact = Mathf.Lerp(0.3f, 1, hit.Incidence);
            float sizeScale = Mathf.Lerp(0.18f, 1, strength) * Mathf.Lerp(0.65f, 1, hit.Incidence);
            LastImpactEnergy = energy; LastFragmentCount = 0; LastMarkSize = LastWaterCrownHeight = 0;
            int voiceIndex = voiceCursor++ % voices.Length;
            voices[voiceIndex].transform.position = hit.Point + hit.Normal * .035f;
            float gain = Mathf.Lerp(0.10f, hit.Surface == BallisticSurface.Flesh ? 0.38f : 0.64f, strength) * Mathf.Lerp(0.65f, 1, hit.Incidence);
            acoustics[voiceIndex].Play(sounds[(int)hit.Surface], gain, .88f + Next() * .24f);
            // Actual wildlife damage and corpse contacts are owned by BloodEffects.
            if (hit.Surface == BallisticSurface.Flesh) return;
            if (hit.Surface == BallisticSurface.Water)
            {
                var crown = crowns[crownCursor++ % crowns.Length];
                crown.Position = hit.Point + Vector3.up * 0.02f; crown.Born = Time.time;
                crown.Strength = sizeScale;
                LastWaterCrownHeight = 0.38f * sizeScale;
                int ringCount = energy > 0.3f ? 3 : 2;
                for (var i = 0; i < ringCount; i++)
                {
                    var ring = rings[ringCursor++ % rings.Length];
                    ring.Position = hit.Point + Vector3.up * (0.028f + i * 0.002f);
                    ring.Born = Time.time + i * 0.1f;
                    ring.Strength = sizeScale;
                }
            }
            else if (hit.Collider != null)
            {
                var mark = marks[markCursor++ % marks.Length];
                mark.Surface = hit.Collider.transform;
                var tree = hit.Collider.GetComponentInParent<TreeResponse>();
                if (tree != null && tree.FallingBody != null) mark.Surface = tree.FallingBody.transform;
                mark.LocalPoint = mark.Surface.InverseTransformPoint(hit.Point + hit.Normal * 0.003f);
                mark.LocalNormal = mark.Surface.InverseTransformDirection(hit.Normal);
                mark.Expires = Time.time + (hit.Surface == BallisticSurface.Flesh ? 18 : 45);
                mark.Size = (hit.Surface == BallisticSurface.Wood ? 0.058f : hit.Surface == BallisticSurface.Soil ? 0.105f : 0.065f) * sizeScale;
                LastMarkSize = mark.Size;
                mark.Roll = Next() * 360;
                mark.Node.GetComponent<Renderer>().sharedMaterial = markMaterials[(int)hit.Surface];
                mark.Node.localScale = new Vector3(mark.Size, mark.Size * (hit.Surface == BallisticSurface.Wood ? 1.7f : 1), 1);
                mark.Node.gameObject.SetActive(true);
            }
            if (hit.Surface != BallisticSurface.Water)
            {
                int dustCount = Mathf.Max(1, Mathf.CeilToInt((hit.Surface == BallisticSurface.Wood ? 2 : 3) * strength * contact));
                for (int i = 0; i < dustCount; i++)
                {
                    Puff puff = puffs[puffCursor++ % puffs.Length];
                    puff.Position = hit.Point + hit.Normal * (0.04f + i * 0.025f);
                    puff.Velocity = hit.Normal * (0.35f + Next() * 0.6f) * strength + Vector3.up * 0.15f;
                    puff.Size = (0.09f + Next() * 0.1f) * sizeScale; puff.Born = Time.time;
                    puff.Expansion = 0.45f * sizeScale;
                    puff.Color = hit.Surface == BallisticSurface.Stone ? new Color(0.32f, 0.33f, 0.31f, 0.24f)
                        : hit.Surface == BallisticSurface.Wood ? new Color(0.24f, 0.14f, 0.055f, 0.22f)
                        : new Color(0.12f, 0.075f, 0.035f, 0.3f);
                    // Rain-damp ground ejects heavier debris with less lingering dust.
                    puff.Color.a *= Mathf.Lerp(0.6f, 1, strength)
                        * Mathf.Lerp(1, 0.6f, (float)ForestWeather.Conditions.Rain);
                    puff.Node.SetActive(true);
                }
            }
            var count = Mathf.Max(2, Mathf.RoundToInt((hit.Surface == BallisticSurface.Water ? 34 : hit.Surface == BallisticSurface.Wood ? 22 : 18)
                * Mathf.Lerp(0.08f, 1, strength) * contact));
            LastFragmentCount = count;
            Vector3 reflected = Vector3.Reflect(hit.Direction.normalized, hit.Normal);
            int sparks = hit.Surface == BallisticSurface.Stone && energy > 0.25f
                ? Mathf.RoundToInt(3 * energy * (1 - hit.Incidence)) : 0;
            for (var i = 0; i < count; i++)
            {
                var fragment = fragments[fragmentCursor++ % fragments.Length];
                fragment.Active = true;
                fragment.Bounced = false;
                fragment.Position = hit.Point + hit.Normal * 0.035f;
                Vector3 scatter = new Vector3(Next() - 0.5f, Next() * 0.75f, Next() - 0.5f);
                Vector3 ejection = Vector3.Lerp(reflected, hit.Normal, hit.Surface == BallisticSurface.Water ? 0.78f : 0.45f).normalized;
                fragment.Velocity = (ejection * (1.1f + Next() * (hit.Surface == BallisticSurface.Water ? 5.3f : 3.5f))
                    + scatter * 2) * Mathf.Lerp(0.2f, 1, strength);
                fragment.Rotation = Quaternion.Euler(Next() * 360, Next() * 360, Next() * 360);
                fragment.Spin = new Vector3(Next() - 0.5f, Next(), Next() - 0.5f) * 480;
                var size = (hit.Surface == BallisticSurface.Water ? 0.012f : 0.010f + Next() * 0.025f) * Mathf.Lerp(0.35f, 1, strength);
                fragment.Scale = new Vector3(size, size * (hit.Surface == BallisticSurface.Wood ? 3.7f : 1), size);
                fragment.Expires = Time.time + (hit.Surface == BallisticSurface.Stone ? 1.1f : 0.72f) + Next() * 0.3f;
                fragment.Renderer.sharedMaterial = fragmentMaterials[(int)hit.Surface];
                if (i < sparks)
                {
                    fragment.Renderer.sharedMaterial = sparkMaterial;
                    fragment.Velocity = (reflected * 7 + scatter) * strength;
                    fragment.Expires = Time.time + 0.065f + Next() * 0.055f;
                    fragment.Scale = new Vector3(0.004f, 0.018f, 0.004f);
                }
                fragment.Node.gameObject.SetActive(true);
            }
        }

        private void Update()
        {
            if (!initialized) return;
            var seconds = Mathf.Min(Time.deltaTime, 0.04f);
            ActiveMarks = ActiveFragments = 0;
            foreach (var mark in marks)
            {
                if (!mark.Node.gameObject.activeSelf) continue;
                if (mark.Surface == null || Time.time > mark.Expires) { mark.Node.gameObject.SetActive(false); continue; }
                mark.Node.SetPositionAndRotation(mark.Surface.TransformPoint(mark.LocalPoint),
                    Quaternion.LookRotation(mark.Surface.TransformDirection(mark.LocalNormal)) * Quaternion.Euler(0, 0, mark.Roll));
                ActiveMarks++;
            }
            foreach (var fragment in fragments)
            {
                if (!fragment.Active) continue;
                if (Time.time >= fragment.Expires)
                {
                    fragment.Active = false;
                    fragment.Node.gameObject.SetActive(false);
                    continue;
                }
                var movement = fragment.Velocity * seconds;
                if (!fragment.Bounced && Physics.Raycast(fragment.Position, movement.normalized, out var floor,
                    movement.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    fragment.Position = floor.point + floor.normal * 0.008f;
                    fragment.Velocity = Vector3.Reflect(fragment.Velocity, floor.normal) * 0.22f;
                    fragment.Bounced = true;
                }
                else fragment.Position += movement;
                fragment.Velocity += Vector3.down * (12 * seconds);
                fragment.Rotation *= Quaternion.Euler(fragment.Spin * seconds);
                fragment.Node.SetPositionAndRotation(fragment.Position, fragment.Rotation);
                fragment.Node.localScale = fragment.Scale * Mathf.Clamp01((fragment.Expires - Time.time) / 0.2f);
                ActiveFragments++;
            }
            foreach (var ring in rings)
            {
                var age = Time.time - ring.Born;
                ring.Line.enabled = age >= 0 && age < 1.7f;
                if (!ring.Line.enabled) continue;
                ring.Line.transform.position = ring.Position;
                ring.Line.transform.localScale = Vector3.one * (0.035f + age * 0.78f * ring.Strength);
                ring.Line.widthMultiplier = 0.018f * ring.Strength * (1 - age / 1.7f);
            }
            ActiveDust = ActiveWaterCrowns = 0;
            foreach (Puff puff in puffs)
            {
                if (!puff.Node.activeSelf) continue;
                float age = Time.time - puff.Born;
                if (age > 1.05f) { puff.Node.SetActive(false); continue; }
                puff.Position += (puff.Velocity + Rendering.ForestWeather.WindVelocity * 0.08f) * seconds;
                puff.Velocity *= Mathf.Exp(-seconds * 2);
                puff.Node.transform.SetPositionAndRotation(puff.Position, view.transform.rotation);
                puff.Node.transform.localScale = Vector3.one * (puff.Size + age * puff.Expansion);
                Color color = puff.Color; color.a *= Mathf.Pow(1 - age / 1.05f, 1.4f);
                puffProperties.SetColor("_BaseColor", color); puff.Renderer.SetPropertyBlock(puffProperties);
                ActiveDust++;
            }
            foreach (Crown crown in crowns)
            {
                float age = Time.time - crown.Born;
                crown.Node.SetActive(age >= 0 && age < 0.42f);
                if (!crown.Node.activeSelf) continue;
                crown.Node.transform.position = crown.Position;
                float radius = 0.035f + age * 0.72f * crown.Strength;
                crown.Node.transform.localScale = new Vector3(radius, Mathf.Sin(age / 0.42f * Mathf.PI) * 0.38f * crown.Strength, radius);
                ActiveWaterCrowns++;
            }
        }

        public void ShiftOrigin(Vector3 shift)
        {
            foreach (var fragment in fragments) if (fragment != null && fragment.Active) fragment.Position -= shift;
            foreach (var ring in rings) if (ring != null) ring.Position -= shift;
            foreach (var voice in voices) if (voice != null) voice.transform.position -= shift;
            foreach (Puff puff in puffs) if (puff != null) puff.Position -= shift;
            foreach (Crown crown in crowns) if (crown != null) crown.Position -= shift;
            // Mark positions are local to the struck surface and follow its own origin shift.
        }

        private float Next() => (float)random.NextDouble();
        private static Color SurfaceColor(BallisticSurface surface)
        {
            switch (surface)
            {
                case BallisticSurface.Wood: return new Color(0.31f, 0.19f, 0.07f);
                case BallisticSurface.Stone: return new Color(0.4f, 0.42f, 0.4f);
                case BallisticSurface.Water: return new Color(0.54f, 0.73f, 0.7f);
                case BallisticSurface.Flesh: return new Color(0.17f, 0.035f, 0.028f);
                default: return new Color(0.16f, 0.115f, 0.055f);
            }
        }

        private static Mesh CreateFragment()
        {
            var mesh = new Mesh { name = "Ballistic debris shard" };
            mesh.vertices = new[] { new Vector3(-0.5f, 0, -0.25f), new Vector3(0.5f, 0, -0.2f), new Vector3(0, 0, 0.5f), new Vector3(0, 0.5f, 0) };
            mesh.triangles = new[] { 0, 2, 1, 0, 1, 3, 1, 2, 3, 2, 0, 3 };
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }

        private static Mesh CreateMarkQuad()
        {
            var mesh = new Mesh { name = "Small impact mark" };
            mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }

        private static Mesh CreateWaterCrown()
        {
            const int sides = 24;
            var vertices = new Vector3[sides * 2]; var triangles = new int[sides * 6];
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2 / sides;
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                vertices[i * 2] = radial * 0.8f;
                vertices[i * 2 + 1] = radial * 1.12f + Vector3.up * (i % 2 == 0 ? 1 : 0.35f);
                int next = (i + 1) % sides * 2;
                triangles[i * 6] = i * 2; triangles[i * 6 + 1] = i * 2 + 1; triangles[i * 6 + 2] = next;
                triangles[i * 6 + 3] = next; triangles[i * 6 + 4] = i * 2 + 1; triangles[i * 6 + 5] = next + 1;
            }
            var mesh = new Mesh { name = "Short jagged water crown", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }

        private static Texture2D CreateMarkTexture()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false) { name = "Fractured impact mask", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var dx = (x + 0.5f) / size * 2 - 1; var dy = (y + 0.5f) / size * 2 - 1;
                    var distance = Mathf.Sqrt(dx * dx + dy * dy);
                    var angle = Mathf.Atan2(dy, dx);
                    var edge = 0.64f + Mathf.Sin(angle * 11) * 0.07f + Mathf.Cos(angle * 19) * 0.035f;
                    var alpha = Mathf.Clamp01((edge - distance) * 15);
                    var shade = Mathf.Lerp(0.24f, 0.8f, Mathf.Clamp01(distance / edge));
                    pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                }
            texture.SetPixels(pixels); texture.Apply(true, true); return texture;
        }

        private static AudioClip CreateImpactSound(BallisticSurface surface)
        {
            const int rate = 24000;
            var samples = new float[surface == BallisticSurface.Water ? 14400 : 7200];
            var noise = new System.Random(1197 + (int)surface * 53);
            var filtered = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var t = (float)i / rate;
                var n = (float)noise.NextDouble() * 2 - 1;
                var water = surface == BallisticSurface.Water;
                var wood = surface == BallisticSurface.Wood;
                var stone = surface == BallisticSurface.Stone;
                filtered = Mathf.Lerp(filtered, n, water ? 0.09f : stone ? 0.85f : 0.3f);
                var pitch = water ? 330 - t * 270 : wood ? 155 : stone ? 1800 : 75;
                var body = Mathf.Sin(t * 2 * Mathf.PI * pitch) * Mathf.Exp(-t * (stone ? 42 : 24));
                var grit = filtered * Mathf.Exp(-t * (water ? 12 : stone ? 29 : 35));
                samples[i] = (grit * 0.65f + body * (water ? 0.15f : 0.35f)) * Mathf.Min(t * 900, 1);
            }
            var clip = AudioClip.Create(surface + " projectile contact", samples.Length, 1, rate, false);
            clip.SetData(samples, 0); return clip;
        }

        private void OnDestroy()
        {
            foreach (var material in fragmentMaterials) if (material != null) Destroy(material);
            foreach (var material in markMaterials) if (material != null) Destroy(material);
            for (int i = 0; i < sounds.Length; i++) if (ownsSound[i] && sounds[i] != null) Destroy(sounds[i]);
            if (dustMaterial != null) Destroy(dustMaterial);
            if (crownMaterial != null) Destroy(crownMaterial);
            if (sparkMaterial != null) Destroy(sparkMaterial);
            if (dustTexture != null) Destroy(dustTexture);
            if (crownMesh != null) Destroy(crownMesh);
            if (rippleMaterial != null) Destroy(rippleMaterial);
            if (markTexture != null) Destroy(markTexture);
            if (markMesh != null) Destroy(markMesh);
            if (fragmentMesh != null) Destroy(fragmentMesh);
        }
    }
}

using System;
using System.Collections.Generic;
using ForestExpedition.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ForestExpedition.World
{
    /// <summary>Shared, bounded blood presentation: swept droplets, conforming surface stains and skin-bound wounds.</summary>
    public sealed class BloodEffects : MonoBehaviour
    {
        public const int DropletCapacity = 160;
        public const int SplatCapacity = 72;
        public const int CloudCapacity = 12;
        private const int SplatSides = 24;

        private sealed class Drop
        {
            public Vector3 Position, Previous, Velocity;
            public WildlifeActor Owner;
            public float Size, Expires;
            public bool Active;
        }

        private sealed class Splat
        {
            public GameObject Node;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public Transform Surface;
            public Vector3 LocalPoint, LocalNormal;
            public float Born, Radius, Roll;
            public readonly Vector3[] Vertices = new Vector3[SplatSides + 1];
        }

        private sealed class Registration
        {
            public WildlifeActor Actor;
            public Action<float, Vector3, Vector3> Handler;
            public int DamageFrame = -1;
            public Vector3 DamagePoint;
        }

        private sealed class Cloud
        {
            public GameObject Node;
            public MeshRenderer Renderer;
            public Vector3 Position, Velocity;
            public float Born, Size;
        }

        private readonly Drop[] drops = new Drop[DropletCapacity];
        private readonly Matrix4x4[] dropMatrices = new Matrix4x4[DropletCapacity];
        private readonly Splat[] splats = new Splat[SplatCapacity];
        private readonly Cloud[] clouds = new Cloud[CloudCapacity];
        private readonly RaycastHit[] contacts = new RaycastHit[12];
        private readonly List<Registration> registrations = new List<Registration>(35);
        private readonly System.Random random = new System.Random(61743);
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Material freshBlood, stainBlood, woundBlood, cloudBlood;
        private Texture2D woundMask, stainMask, cloudMask;
        private Mesh dropMesh, cloudMesh;
        private int dropCursor, splatCursor, cloudCursor, drawCount;
        private Camera view;
        private bool initialized;
        public WoundEffects Wounds { get; private set; }
        public int ActiveDroplets { get; private set; }
        public int ActiveSplats { get; private set; }
        public int TotalSprays { get; private set; }
        public int TotalDroplets { get; private set; }
        public int TotalSplats { get; private set; }
        public int WaterContacts { get; private set; }
        public int RetiredWithSurface { get; private set; }
        public int ActiveClouds { get; private set; }
        internal void SetSurfaceVisibility(bool visible)
        {
            foreach (Splat splat in splats) if (splat != null) splat.Renderer.enabled = visible;
            if (Wounds != null) Wounds.SetVisible(visible);
        }
        internal void SetCloudVisibility(bool visible)
        { foreach (Cloud cloud in clouds) if (cloud != null) cloud.Renderer.enabled = visible; }

        internal bool TryGetLargestCloud(out Vector3 position)
        {
            position = Vector3.zero; float largest = 0;
            foreach (Cloud cloud in clouds)
                if (cloud != null && cloud.Node.activeSelf && cloud.Size > largest)
                { largest = cloud.Size; position = cloud.Position; }
            return largest > 0;
        }
        public bool TryGetDropState(int slot, out Vector3 position, out Vector3 velocity)
        {
            position = velocity = Vector3.zero;
            if (slot < 0 || slot >= drops.Length || drops[slot] == null || !drops[slot].Active) return false;
            position = drops[slot].Position; velocity = drops[slot].Velocity; return true;
        }

        internal int EmitDiagnosticDrop(Vector3 position, Vector3 velocity, WildlifeActor owner)
        {
            int slot = dropCursor % drops.Length;
            SpawnDrop(position, velocity, 0.012f, owner); return slot;
        }

        internal bool TryGetDropSweep(int slot, out Vector3 start, out Vector3 end)
        {
            start = end = Vector3.zero;
            if (slot < 0 || slot >= drops.Length || drops[slot] == null) return false;
            start = drops[slot].Previous; end = drops[slot].Position; return true;
        }

        internal int CountSplatsOn(Transform surface)
        {
            int count = 0;
            foreach (Splat splat in splats)
                if (splat != null && splat.Node.activeSelf && splat.Surface == surface) count++;
            return count;
        }

        public bool TryGetLatestSplat(out Vector3 point, out Transform surface)
        {
            point = Vector3.zero; surface = null;
            if (splatCursor == 0) return false;
            Splat splat = splats[(splatCursor - 1) % splats.Length];
            if (!splat.Node.activeSelf || splat.Surface == null) return false;
            surface = splat.Surface; point = surface.TransformPoint(splat.LocalPoint); return true;
        }

        public bool HasFiniteGeometry()
        {
            foreach (Drop drop in drops)
                if (drop != null && drop.Active && (!Finite(drop.Position) || !Finite(drop.Velocity))) return false;
            foreach (Splat splat in splats)
                if (splat != null && splat.Node.activeSelf)
                    foreach (Vector3 vertex in splat.Vertices) if (!Finite(vertex)) return false;
            foreach (Cloud cloud in clouds)
                if (cloud != null && cloud.Node.activeSelf && (!Finite(cloud.Position) || !Finite(cloud.Velocity))) return false;
            return Wounds == null || Wounds.HasFiniteGeometry();
        }

        private static bool Finite(Vector3 point) => float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z);

        public void Initialize(ForestWorld forest, FirstPersonExplorer player)
        {
            if (initialized) throw new InvalidOperationException("Blood effects already initialized.");
            world = forest != null ? forest : throw new ArgumentNullException(nameof(forest));
            explorer = player != null ? player : throw new ArgumentNullException(nameof(player));
            view = player.GetComponentInChildren<Camera>();
            freshBlood = BloodMaterial("Fresh blood droplets", new Color(0.42f, 0.014f, 0.01f), 0.78f);
            freshBlood.enableInstancing = true;
            stainBlood = BloodMaterial("Blood-soaked receiving surface", new Color(0.52f, 0.008f, 0.004f), 0.48f, "BloodStain");
            stainMask = BloodSurfaceMasks.Create(false); stainBlood.SetTexture("_BaseColorMap", stainMask);
            HDMaterial.ValidateMaterial(stainBlood);
            woundBlood = BloodMaterial("Blood-soaked skin surface", new Color(0.58f, 0.008f, 0.005f), 0.48f, "Wound");
            woundMask = BloodSurfaceMasks.Create(true);
            woundBlood.SetTexture("_BaseColorMap", woundMask);
            HDMaterial.ValidateMaterial(woundBlood);
            dropMesh = CreateDropMesh();
            cloudBlood = BloodMaterial("Suspended underwater blood", new Color(0.38f, 0.012f, 0.006f, 0.58f), 0.08f, "BloodCloud");
            cloudMask = CreateDiffusionMask(); cloudBlood.SetTexture("_BaseColorMap", cloudMask);
            cloudMesh = new Mesh { name = "Soft blood diffusion plane" };
            cloudMesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0),
                new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            cloudMesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            // Billboard front normals face the viewer and the physical flashlight, not into the fish.
            cloudMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            cloudMesh.RecalculateNormals(); cloudMesh.RecalculateTangents(); cloudMesh.RecalculateBounds();
            for (int i = 0; i < clouds.Length; i++)
            {
                var node = new GameObject("Underwater blood diffusion " + i); node.transform.SetParent(transform, false);
                node.AddComponent<MeshFilter>().sharedMesh = cloudMesh;
                var renderer = node.AddComponent<MeshRenderer>(); renderer.sharedMaterial = cloudBlood;
                renderer.shadowCastingMode = ShadowCastingMode.Off; node.SetActive(false);
                clouds[i] = new Cloud { Node = node, Renderer = renderer };
            }
            for (int i = 0; i < drops.Length; i++) drops[i] = new Drop();
            int[] triangles = new int[SplatSides * 3];
            var stainUvs = new Vector2[SplatSides + 1]; stainUvs[0] = Vector2.one * 0.5f;
            for (int i = 0; i < SplatSides; i++)
            {
                // The local +Z face points along the receiving surface's outward normal.
                triangles[i * 3] = 0; triangles[i * 3 + 1] = i + 1; triangles[i * 3 + 2] = (i + 1) % SplatSides + 1;
                float angle = i * Mathf.PI * 2 / SplatSides;
                stainUvs[i + 1] = new Vector2(0.5f + Mathf.Cos(angle) * 0.5f, 0.5f + Mathf.Sin(angle) * 0.5f);
            }
            for (int i = 0; i < splats.Length; i++)
            {
                var node = new GameObject("Ground blood stain " + i); node.transform.SetParent(transform, false);
                var mesh = new Mesh { name = "Irregular blood stain " + i };
                mesh.vertices = new Vector3[SplatSides + 1]; mesh.triangles = triangles; mesh.uv = stainUvs;
                node.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = node.AddComponent<MeshRenderer>(); renderer.sharedMaterial = stainBlood;
                renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = true;
                node.SetActive(false);
                splats[i] = new Splat { Node = node, Mesh = mesh, Renderer = renderer };
            }
            Wounds = gameObject.AddComponent<WoundEffects>();
            Wounds.Initialize(this, explorer.transform, woundBlood);
            foreach (WildlifeActor actor in FindObjectsByType<WildlifeActor>(FindObjectsSortMode.None)) Register(actor);
            world.OriginShifted += ShiftOrigin;
            explorer.Rifle.Projectiles.Hit += OnProjectile;
            initialized = true;
        }

        private void Register(WildlifeActor actor)
        {
            var registration = new Registration { Actor = actor };
            registration.Handler = (damage, point, direction) =>
            {
                registration.DamageFrame = Time.frameCount; registration.DamagePoint = point;
                Play(actor, point, direction, damage);
            };
            actor.Life.Damaged += registration.Handler;
            registrations.Add(registration);
        }

        private void OnProjectile(BallisticHit hit)
        {
            if (hit.Surface != BallisticSurface.Flesh || hit.Collider == null) return;
            WildlifeActor actor = hit.Collider.GetComponentInParent<WildlifeActor>();
            if (actor == null) return;
            // The damage notification precedes Hit. Consume it once; a corpse hit has no damage notification.
            foreach (Registration registration in registrations)
                if (registration.Actor == actor && registration.DamageFrame == Time.frameCount
                    && (registration.DamagePoint - hit.Point).sqrMagnitude < 0.0001f)
                { registration.DamageFrame = -1; return; }
            Play(actor, hit.Point, hit.Direction, hit.Damage);
        }

        private void Play(WildlifeActor actor, Vector3 point, Vector3 direction, float damage)
        {
            if (!initialized || actor == null) return;
            direction = direction.sqrMagnitude > 0.01f ? direction.normalized : actor.transform.forward;
            Wounds.Add(actor, point, direction, damage, out Vector3 surfacePoint, out Vector3 surfaceNormal);
            if (surfaceNormal.sqrMagnitude < 0.01f) surfaceNormal = -direction;
            TotalSprays++;
            if (surfacePoint.y < WorldSampler.WaterLevel && world.IsWaterAt(surfacePoint))
            {
                AddCloud(surfacePoint + surfaceNormal * 0.04f, actor.Kind == WildlifeKind.Deer ? 0.42f : 0.30f,
                    surfaceNormal * 0.14f);
                return;
            }
            int count = Mathf.RoundToInt(Mathf.Lerp(12, 30, Mathf.Clamp01(damage / 65)));
            float speciesScale = actor.Kind == WildlifeKind.Deer ? 1 : 0.58f;
            for (int i = 0; i < count; i++)
            {
                Vector3 scatter = new Vector3(Next() - 0.5f, Next() * 0.75f, Next() - 0.5f);
                Vector3 velocity = (surfaceNormal * (1.8f + Next() * 3.3f) + scatter * 3.1f) * speciesScale;
                SpawnDrop(surfacePoint + surfaceNormal * 0.012f, velocity, (0.006f + Next() * 0.012f) * speciesScale, actor);
            }
        }

        public void EmitDrip(Vector3 point, WildlifeActor actor)
        {
            if (point.y < WorldSampler.WaterLevel && world.IsWaterAt(point)) { AddCloud(point, 0.1f); return; }
            SpawnDrop(point, new Vector3((Next() - 0.5f) * 0.18f, -0.25f, (Next() - 0.5f) * 0.18f),
                actor.Kind == WildlifeKind.Deer ? 0.012f : 0.007f, actor);
        }

        private void SpawnDrop(Vector3 position, Vector3 velocity, float size, WildlifeActor owner)
        {
            Drop drop = drops[dropCursor++ % drops.Length];
            drop.Position = drop.Previous = position; drop.Velocity = velocity; drop.Size = size;
            drop.Owner = owner; drop.Expires = Time.time + 3; drop.Active = true;
            TotalDroplets++;
        }

        private void Update()
        {
            if (!initialized) return;
            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            drawCount = 0;
            foreach (Drop drop in drops)
            {
                if (!drop.Active) continue;
                if (Time.time >= drop.Expires) { drop.Active = false; continue; }
                Vector3 previous = drop.Position;
                drop.Velocity += (Vector3.down * 9.81f + Rendering.ForestWeather.WindVelocity * 0.06f) * dt;
                drop.Velocity *= Mathf.Exp(-0.32f * dt);
                Vector3 displacement = drop.Velocity * dt;
                int count = displacement.sqrMagnitude > 1e-9f
                    ? Physics.RaycastNonAlloc(previous, displacement.normalized, contacts, displacement.magnitude,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) : 0;
                int closest = -1; float distance = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    if (contacts[i].collider.GetComponentInParent<WildlifeActor>() != null || contacts[i].distance >= distance) continue;
                    closest = i; distance = contacts[i].distance;
                }
                Vector3 next = previous + displacement;
                drop.Previous = previous; drop.Position = next;
                // Water competes with the nearest solid in the same swept segment. Sampling
                // its actual crossing point also avoids attributing a shore endpoint to water.
                float waterDistance = float.PositiveInfinity;
                if (previous.y <= WorldSampler.WaterLevel && world.IsWaterAt(previous)) waterDistance = 0;
                else if (previous.y > WorldSampler.WaterLevel && next.y <= WorldSampler.WaterLevel)
                {
                    float fraction = (previous.y - WorldSampler.WaterLevel) / -displacement.y;
                    Vector3 crossing = previous + displacement * fraction;
                    if (world.IsWaterAt(crossing)) waterDistance = displacement.magnitude * fraction;
                }
                if (waterDistance < distance)
                { drop.Active = false; WaterContacts++; continue; }
                if (closest >= 0)
                {
                    RaycastHit hit = contacts[closest];
                    AddSplat(hit, drop.Size, drop.Velocity);
                    drop.Active = false; continue;
                }
                Vector3 forward = drop.Velocity.sqrMagnitude > 0.01f ? drop.Velocity.normalized : Vector3.down;
                dropMatrices[drawCount++] = Matrix4x4.TRS(next, Quaternion.LookRotation(forward),
                    new Vector3(drop.Size, drop.Size, drop.Size * Mathf.Clamp(drop.Velocity.magnitude * 0.35f, 1, 2.8f)));
            }
            ActiveDroplets = drawCount;
            ActiveSplats = 0;
            foreach (Splat splat in splats)
            {
                if (!splat.Node.activeSelf) continue;
                if (splat.Surface == null || Time.time - splat.Born > 240)
                { splat.Node.SetActive(false); if (splat.Surface == null) RetiredWithSurface++; continue; }
                Vector3 point = splat.Surface.TransformPoint(splat.LocalPoint);
                if ((point - explorer.transform.position).sqrMagnitude > 240 * 240)
                { splat.Node.SetActive(false); continue; }
                splat.Node.transform.SetPositionAndRotation(point, SurfaceRotation(splat.Surface.TransformDirection(splat.LocalNormal), splat.Roll));
                float age = Time.time - splat.Born;
                properties.Clear();
                properties.SetColor("_BaseColor", Color.Lerp(new Color(0.52f, 0.008f, 0.004f), new Color(0.16f, 0.016f, 0.008f), Mathf.Clamp01(age / 75)));
                properties.SetFloat("_Smoothness", Mathf.Lerp(0.48f, 0.28f, Mathf.Clamp01(age / 100)));
                splat.Renderer.SetPropertyBlock(properties);
                ActiveSplats++;
            }
            ActiveClouds = 0;
            foreach (Cloud cloud in clouds)
            {
                if (!cloud.Node.activeSelf) continue;
                float age = Time.time - cloud.Born;
                if (age > 4.5f) { cloud.Node.SetActive(false); continue; }
                cloud.Velocity *= Mathf.Exp(-0.8f * dt);
                cloud.Position += (cloud.Velocity + new Vector3(0.025f, -0.007f, 0.075f)) * dt;
                cloud.Position.y = Mathf.Min(cloud.Position.y, WorldSampler.WaterLevel - 0.025f);
                cloud.Node.transform.SetPositionAndRotation(cloud.Position, view.transform.rotation);
                Vector3 scale = new Vector3(1.3f, 0.95f, 1) * (cloud.Size + age * 0.35f);
                float upperExtent = 0.5f * (Mathf.Abs(view.transform.right.y) * scale.x + Mathf.Abs(view.transform.up.y) * scale.y);
                float submergedScale = Mathf.Min(1, (WorldSampler.WaterLevel - cloud.Position.y - 0.015f) / Mathf.Max(upperExtent, 0.001f));
                scale.x *= submergedScale; scale.y *= submergedScale;
                cloud.Node.transform.localScale = scale;
                properties.Clear();
                properties.SetColor("_BaseColor", new Color(0.38f, 0.012f, 0.006f, 0.58f * (1 - age / 4.5f) / (1 + age * 0.35f)));
                cloud.Renderer.SetPropertyBlock(properties); ActiveClouds++;
            }
        }

        private void AddCloud(Vector3 point, float size, Vector3 velocity = default)
        {
            Cloud cloud = clouds[cloudCursor++ % clouds.Length];
            cloud.Position = point; cloud.Velocity = velocity; cloud.Born = Time.time; cloud.Size = size;
            cloud.Node.SetActive(true); WaterContacts++;
        }

        private void LateUpdate()
        {
            if (drawCount == 0 || freshBlood == null) return;
            var parameters = new RenderParams(freshBlood) { worldBounds = new Bounds(explorer.transform.position, Vector3.one * 480),
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, renderingLayerMask = 1 };
            Graphics.RenderMeshInstanced(parameters, dropMesh, 0, dropMatrices, drawCount);
        }

        private void AddSplat(RaycastHit contact, float dropSize, Vector3 incoming)
        {
            Splat splat = splats[splatCursor++ % splats.Length];
            splat.Surface = contact.collider.transform; splat.Born = Time.time;
            Vector3 normal = contact.normal.normalized;
            Vector3 center = contact.point + normal * 0.0025f;
            splat.LocalPoint = splat.Surface.InverseTransformPoint(center);
            splat.LocalNormal = splat.Surface.InverseTransformDirection(normal);
            splat.Radius = dropSize * Mathf.Lerp(1.7f, 3.7f, Mathf.Clamp01(incoming.magnitude / 6));
            splat.Roll = Next() * 360;
            Quaternion rotation = SurfaceRotation(normal, splat.Roll);
            splat.Node.transform.SetPositionAndRotation(center, rotation);
            splat.Vertices[0] = Vector3.zero;
            for (int i = 0; i < SplatSides; i++)
            {
                float angle = i * Mathf.PI * 2 / SplatSides;
                // The mesh only conforms to the receiver. The opacity mask defines fluid edges.
                Vector3 local = new Vector3(Mathf.Cos(angle) * splat.Radius * 1.12f, Mathf.Sin(angle) * splat.Radius, 0);
                Vector3 worldPoint = center + rotation * local;
                var ray = new Ray(worldPoint + normal * 0.18f, -normal);
                if (contact.collider.Raycast(ray, out RaycastHit projected, 0.38f))
                    worldPoint = projected.point + projected.normal * 0.0025f;
                splat.Vertices[i + 1] = Quaternion.Inverse(rotation) * (worldPoint - center);
            }
            splat.Mesh.vertices = splat.Vertices; splat.Mesh.RecalculateNormals(); splat.Mesh.RecalculateBounds();
            splat.Node.SetActive(true); TotalSplats++;
        }

        private static Quaternion SurfaceRotation(Vector3 normal, float roll)
            => Quaternion.LookRotation(normal) * Quaternion.Euler(0, 0, roll);

        private void ShiftOrigin(Vector3 shift)
        {
            foreach (Drop drop in drops) if (drop.Active) { drop.Position -= shift; drop.Previous -= shift; }
            foreach (Cloud cloud in clouds) if (cloud.Node.activeSelf) cloud.Position -= shift;
            // Stains use surface-local coordinates; skin patches reconstruct positions from their moving bones.
        }

        private float Next() => (float)random.NextDouble();

        private static Material BloodMaterial(string name, Color color, float smoothness, string template = "Blood")
        {
            var retained = Resources.Load<Material>("ForestEffects/" + template);
            if (retained == null) throw new InvalidOperationException("Missing impact material: run ImpactAssetPreparation.Prepare.");
            var material = new Material(retained) { name = name };
            material.SetColor("_BaseColor", color); material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_DoubleSidedEnable"))
            {
                material.SetFloat("_DoubleSidedEnable", 1); material.SetFloat("_DoubleSidedNormalMode", 1);
                material.SetFloat("_CullMode", 0); material.SetFloat("_CullModeForward", 0);
            }
            HDMaterial.ValidateMaterial(material); return material;
        }

        internal static Texture2D CreateDiffusionMask()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
                { name = "Turbulent blood diffusion opacity", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2 - 1, dy = (y + 0.5f) / size * 2 - 1;
                    float alpha = Mathf.Pow(Mathf.Clamp01(1 - dx * dx - dy * dy), 2)
                        * Mathf.Lerp(0.35f, 1, Mathf.PerlinNoise(x * 0.12f, y * 0.12f));
                    pixels[y * size + x] = new Color(1, 1, 1, alpha);
                }
            texture.SetPixels(pixels); texture.Apply(true, true); return texture;
        }

        private static Mesh CreateDropMesh()
        {
            const int sides = 8, rings = 5;
            var vertices = new Vector3[sides * rings]; var triangles = new int[sides * (rings - 1) * 6];
            int cursor = 0;
            for (int y = 0; y < rings; y++)
            {
                float latitude = Mathf.PI * y / (rings - 1);
                for (int x = 0; x < sides; x++)
                {
                    float angle = x * Mathf.PI * 2 / sides;
                    vertices[y * sides + x] = new Vector3(Mathf.Cos(angle) * Mathf.Sin(latitude), Mathf.Sin(angle) * Mathf.Sin(latitude), Mathf.Cos(latitude)) * 0.5f;
                    if (y == rings - 1) continue;
                    int a = y * sides + x, b = y * sides + (x + 1) % sides, c = a + sides, d = b + sides;
                    triangles[cursor++] = a; triangles[cursor++] = c; triangles[cursor++] = b;
                    triangles[cursor++] = b; triangles[cursor++] = c; triangles[cursor++] = d;
                }
            }
            var mesh = new Mesh { name = "Small stretched blood drop", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }

        private void OnDestroy()
        {
            if (world != null) world.OriginShifted -= ShiftOrigin;
            if (explorer != null && explorer.Rifle != null) explorer.Rifle.Projectiles.Hit -= OnProjectile;
            foreach (Registration registration in registrations)
                if (registration.Actor != null && registration.Actor.Life != null) registration.Actor.Life.Damaged -= registration.Handler;
            foreach (Splat splat in splats) if (splat != null && splat.Mesh != null) Destroy(splat.Mesh);
            if (Wounds != null) Destroy(Wounds);
            if (dropMesh != null) Destroy(dropMesh);
            if (cloudMesh != null) Destroy(cloudMesh);
            if (cloudBlood != null) Destroy(cloudBlood);
            if (cloudMask != null) Destroy(cloudMask);
            if (woundMask != null) Destroy(woundMask);
            if (stainMask != null) Destroy(stainMask);
            if (freshBlood != null) Destroy(freshBlood);
            if (stainBlood != null) Destroy(stainBlood);
            if (woundBlood != null) Destroy(woundBlood);
        }
    }
}

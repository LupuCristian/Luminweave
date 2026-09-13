using System;
using System.Collections.Generic;
using ForestExpedition.Player;
using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>Nearby physical objects have a bounded lifetime; held objects survive streaming and origin rebases.</summary>
    public sealed class LooseForestObjects : MonoBehaviour
    {
        private readonly List<CarryableProp> props = new List<CarryableProp>();
        private readonly Dictionary<GameObject, Mesh> stoneHulls = new Dictionary<GameObject, Mesh>();
        private readonly RaycastHit[] groundHits = new RaycastHit[16];
        private readonly Collider[] spawnContacts = new Collider[16];
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private ForestAssets assets;
        private WorldImpactEffects effects;
        private PhysicsMaterial stonePhysics, woodPhysics;
        private float nextRefresh;
        public int Count => props.Count;

        public void Initialize(ForestAssets library, ForestWorld forest, FirstPersonExplorer player, WorldImpactEffects impacts)
        {
            assets = library; world = forest; explorer = player; effects = impacts;
            stonePhysics = new PhysicsMaterial("Resting stone contact") { dynamicFriction = 0.55f, staticFriction = 0.7f,
                bounciness = 0, frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Minimum };
            woodPhysics = new PhysicsMaterial("Wet bark contact") { dynamicFriction = 0.5f, staticFriction = 0.65f,
                bounciness = 0, frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Minimum };
            for (int i = 0; i < 42; i++) Create(i);
            world.OriginShifted += ShiftOrigin;
        }

        private void Create(int index)
        {
            bool wood = index % 3 == 0;
            GameObject model = wood ? assets.Stick : index % 2 == 0 ? assets.RockA : assets.RockB;
            if (model == null) return;
            var node = new GameObject(wood ? "Loose branch" : "Loose river stone");
            node.transform.SetParent(transform, false);
            var visual = Instantiate(model, node.transform);
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = wood ? assets.BarkMaterial : assets.RockMaterial;
            // Fit the shared visual by its actual imported bounds; all colliders use the same measured fit.
            Bounds bounds = BoundsOf(visual);
            float size = wood ? 0.72f + index % 4 * 0.09f : 0.13f + index % 5 * 0.025f;
            Vector3 importedSize = Vector3.Scale(bounds.size, visual.transform.localScale);
            float scale = size / Mathf.Max(Mathf.Abs(importedSize.x), Mathf.Abs(importedSize.y), Mathf.Abs(importedSize.z), 0.001f);
            visual.transform.localScale *= scale;
            Mesh stoneHull = null;
            if (wood)
            {
                visual.transform.localRotation = Quaternion.Euler(90, 0, 0);
                var capsule = node.AddComponent<CapsuleCollider>();
                capsule.direction = 2; capsule.radius = 0.026f; capsule.height = size;
                capsule.sharedMaterial = woodPhysics;
            }
            else
            {
                if (!stoneHulls.TryGetValue(model, out stoneHull))
                { stoneHull = PropContactGeometry.StoneHull(model); stoneHulls.Add(model, stoneHull); }
                // The hull shares the visual's imported transform and fitted scale.
                var collider = visual.AddComponent<MeshCollider>();
                collider.sharedMesh = stoneHull; collider.convex = true;
                collider.sharedMaterial = stonePhysics;
                collider.contactOffset = 0.003f;
            }
            // Center after orientation: a base-pivoted branch otherwise rotates away from its capsule.
            visual.transform.localPosition = -(visual.transform.localRotation * Vector3.Scale(bounds.center, visual.transform.localScale));
            var body = node.AddComponent<Rigidbody>();
            body.mass = wood ? 0.65f : 0.45f + index % 5 * 0.3f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearDamping = 0.08f; body.angularDamping = wood ? 0.5f : 0.8f;
            body.sleepThreshold = 0.01f; body.maxDepenetrationVelocity = 1;
            body.solverIterations = 8; body.solverVelocityIterations = 3;
            var prop = node.AddComponent<CarryableProp>(); prop.Initialize(wood ? "Weathered branch" : "River stone");
            var support = new List<Vector3>();
            if (stoneHull != null)
            {
                Matrix4x4 local = node.transform.worldToLocalMatrix * visual.transform.localToWorldMatrix;
                foreach (Vector3 vertex in stoneHull.vertices) support.Add(local.MultiplyPoint3x4(vertex));
            }
            else
            {
                const float radius = 0.026f;
                float half = Mathf.Max(0, size * 0.5f - radius);
                for (int end = -1; end <= 1; end += 2)
                    for (int around = 0; around < 8; around++)
                    {
                        float angle = around * Mathf.PI / 4;
                        support.Add(new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, end * half));
                    }
                support.Add(Vector3.forward * (half + radius)); support.Add(Vector3.back * (half + radius));
            }
            prop.SetContactPoints(support.ToArray());
            node.AddComponent<WaterborneObject>().Initialize(world, effects, wood);
            props.Add(prop);
            if (!Place(prop, index)) node.SetActive(false);
        }

        private bool Place(CarryableProp prop, int index)
        {
            Vector3 eye = explorer.transform.position;
            int gx = Mathf.FloorToInt((float)(eye.x + world.OriginX) / 5);
            int gz = Mathf.FloorToInt((float)(eye.z + world.OriginZ) / 5);
            float bearing = world.Sampler.Random01(gx + index, gz, 3601) * Mathf.PI * 2;
            float radius = index < 8 ? 1.8f + index * 0.45f : 8 + world.Sampler.Random01(gx, gz + index, 3607) * 30;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float angle = bearing + attempt * 2.399963f;
                Vector3 point = eye + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
                if (!TerrainAt(point, out RaycastHit ground)) continue;
                Quaternion rotation = Quaternion.FromToRotation(Vector3.up, ground.normal) * Quaternion.Euler(0, index * 71, 0);
                float supportY = float.NegativeInfinity; bool supported = true;
                var bounds = new Bounds(); bool first = true;
                foreach (Vector3 vertex in prop.ContactPoints)
                {
                    Vector3 offset = rotation * vertex;
                    if (!TerrainAt(point + offset, out RaycastHit contact)) { supported = false; break; }
                    supportY = Mathf.Max(supportY, contact.point.y - offset.y);
                    if (first) { bounds = new Bounds(offset, Vector3.zero); first = false; } else bounds.Encapsulate(offset);
                }
                if (!supported || first) continue;
                point.y = supportY + 0.004f;
                int count = Physics.OverlapBoxNonAlloc(point + bounds.center, bounds.extents + Vector3.one * 0.002f,
                    spawnContacts, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool clear = count < spawnContacts.Length;
                for (int i = 0; i < count; i++)
                    if (!(spawnContacts[i] is TerrainCollider) && spawnContacts[i].GetComponentInParent<CarryableProp>() != prop) clear = false;
                if (!clear) continue;
                prop.gameObject.SetActive(true);
                prop.Body.linearVelocity = Vector3.zero; prop.Body.angularVelocity = Vector3.zero;
                prop.Body.position = point; prop.Body.rotation = rotation; prop.Body.WakeUp();
                return true;
            }
            return false;
        }

        private bool TerrainAt(Vector3 point, out RaycastHit ground)
        {
            point.y = world.HeightAt(point) + 3;
            int count = Physics.RaycastNonAlloc(point, Vector3.down, groundHits, 6,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (groundHits[i].collider is TerrainCollider) { ground = groundHits[i]; return true; }
            ground = default; return false;
        }

        private void Update()
        {
            if (world == null || Time.time < nextRefresh) return;
            nextRefresh = Time.time + 2;
            for (int i = 0; i < props.Count; i++)
                if (!props[i].IsHeld && (!props[i].gameObject.activeSelf || (props[i].transform.position - explorer.transform.position).sqrMagnitude > 85 * 85))
                    Place(props[i], i);
        }

        private void ShiftOrigin(Vector3 shift)
        {
            foreach (var prop in props)
            {
                var body = prop.Body;
                Vector3 velocity = body.linearVelocity;
                Vector3 spin = body.angularVelocity;
                bool sleeping = body.IsSleeping();
                body.position -= shift;
                body.linearVelocity = velocity; body.angularVelocity = spin;
                if (sleeping) body.Sleep();
            }
        }

        private static Bounds BoundsOf(GameObject model)
        {
            var bounds = new Bounds(); bool initialized = false;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                var b = filter.sharedMesh.bounds;
                var matrix = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var p = matrix.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1)));
                    if (initialized) bounds.Encapsulate(p); else { bounds = new Bounds(p, Vector3.zero); initialized = true; }
                }
            }
            return bounds;
        }

        private void OnDestroy()
        {
            if (world != null) world.OriginShifted -= ShiftOrigin;
            if (stonePhysics != null) Destroy(stonePhysics);
            if (woodPhysics != null) Destroy(woodPhysics);
            foreach (Mesh mesh in stoneHulls.Values) Destroy(mesh);
            stoneHulls.Clear();
        }
    }

    /// <summary>Water displacement, drag, current and entry/impact feedback for loose rigidbodies.</summary>
    public sealed class WaterborneObject : MonoBehaviour
    {
        private ForestWorld world;
        private WorldImpactEffects effects;
        private Rigidbody body;
        private Collider shape;
        private bool buoyant, wasWet;
        private float nextImpact, dryAngularDamping;

        public void Initialize(ForestWorld forest, WorldImpactEffects impacts, bool floats)
        {
            world = forest; effects = impacts; buoyant = floats;
            body = GetComponent<Rigidbody>(); shape = GetComponentInChildren<Collider>();
            dryAngularDamping = body.angularDamping;
        }

        private void FixedUpdate()
        {
            if (world == null || body.isKinematic) return;
            Bounds bounds = shape.bounds;
            bool wet = bounds.min.y < WorldSampler.WaterLevel && world.HeightAt(body.position) < WorldSampler.WaterLevel - 0.05f;
            if (wet && (buoyant || !body.IsSleeping()))
            {
                float submergence = Mathf.Clamp01((WorldSampler.WaterLevel - bounds.min.y) / Mathf.Max(0.03f, bounds.size.y));
                body.AddForce(Vector3.up * (9.81f * (buoyant ? 1.65f : 0.4f) * submergence), ForceMode.Acceleration);
                body.AddForce((new Vector3(0.05f, 0, 0.14f) - body.linearVelocity) * (submergence * (buoyant ? 3.2f : 1.5f)), ForceMode.Acceleration);
                body.angularDamping = 1.8f;
                if (!wasWet && body.linearVelocity.sqrMagnitude > 1 && Time.time > nextImpact)
                {
                    nextImpact = Time.time + 0.5f;
                    effects.PlayImpact(new Vector3(body.position.x, 0, body.position.z), Vector3.up);
                }
            }
            else if (!wet && wasWet) body.angularDamping = dryAngularDamping;
            wasWet = wet;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (effects == null || Time.time < nextImpact || collision.relativeVelocity.sqrMagnitude < 4 || collision.contactCount == 0) return;
            nextImpact = Time.time + 0.3f;
            var contact = collision.GetContact(0);
            effects.PlayImpact(contact.point, contact.normal);
            var life = collision.collider.GetComponentInParent<LivingEntity>();
            if (life != null) life.ApplyDamage(Mathf.Min(25, collision.relativeVelocity.magnitude * body.mass * 2), contact.point, collision.relativeVelocity);
        }
    }
}

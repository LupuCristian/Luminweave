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
            stonePhysics = new PhysicsMaterial("Wet stone friction") { dynamicFriction = 0.55f, staticFriction = 0.68f, bounciness = 0.09f };
            woodPhysics = new PhysicsMaterial("Wet bark friction") { dynamicFriction = 0.5f, staticFriction = 0.65f, bounciness = 0.12f };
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
            if (wood)
            {
                visual.transform.localRotation = Quaternion.Euler(90, 0, 0);
                var capsule = node.AddComponent<CapsuleCollider>();
                capsule.direction = 2; capsule.radius = 0.026f; capsule.height = size;
                capsule.sharedMaterial = woodPhysics;
            }
            else
            {
                var collider = node.AddComponent<SphereCollider>(); collider.radius = size * 0.44f;
                collider.sharedMaterial = stonePhysics;
            }
            // Center after orientation: a base-pivoted branch otherwise rotates away from its capsule.
            visual.transform.localPosition = -(visual.transform.localRotation * Vector3.Scale(bounds.center, visual.transform.localScale));
            var body = node.AddComponent<Rigidbody>();
            body.mass = wood ? 0.65f : 0.45f + index % 5 * 0.3f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearDamping = 0.03f; body.angularDamping = 0.15f;
            var prop = node.AddComponent<CarryableProp>(); prop.Initialize(wood ? "Weathered branch" : "River stone");
            node.AddComponent<WaterborneObject>().Initialize(world, effects, wood);
            props.Add(prop);
            Place(prop, index);
        }

        private void Place(CarryableProp prop, int index)
        {
            Vector3 eye = explorer.transform.position;
            int gx = Mathf.FloorToInt((float)(eye.x + world.OriginX) / 5);
            int gz = Mathf.FloorToInt((float)(eye.z + world.OriginZ) / 5);
            float angle = world.Sampler.Random01(gx + index, gz, 3601) * Mathf.PI * 2;
            float radius = index < 8 ? 1.8f + index * 0.45f : 8 + world.Sampler.Random01(gx, gz + index, 3607) * 30;
            Vector3 point = eye + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
            point.y = world.HeightAt(point) + 0.45f;
            prop.Body.linearVelocity = Vector3.zero; prop.Body.angularVelocity = Vector3.zero;
            prop.Body.position = point;
            prop.Body.rotation = Quaternion.Euler(index * 13 % 40, index * 71, index * 5 % 20);
            prop.Body.WakeUp();
        }

        private void Update()
        {
            if (world == null || Time.time < nextRefresh) return;
            nextRefresh = Time.time + 2;
            for (int i = 0; i < props.Count; i++)
                if (!props[i].IsHeld && (props[i].transform.position - explorer.transform.position).sqrMagnitude > 85 * 85)
                    Place(props[i], i);
        }

        private void ShiftOrigin(Vector3 shift)
        {
            foreach (var prop in props)
            {
                var body = prop.Body;
                Vector3 velocity = body.linearVelocity;
                Vector3 spin = body.angularVelocity;
                body.position -= shift;
                body.linearVelocity = velocity; body.angularVelocity = spin;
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
        private float nextImpact;

        public void Initialize(ForestWorld forest, WorldImpactEffects impacts, bool floats)
        {
            world = forest; effects = impacts; buoyant = floats;
            body = GetComponent<Rigidbody>(); shape = GetComponent<Collider>();
        }

        private void FixedUpdate()
        {
            if (world == null || body.isKinematic) return;
            Bounds bounds = shape.bounds;
            bool wet = bounds.min.y < WorldSampler.WaterLevel && world.HeightAt(body.position) < WorldSampler.WaterLevel - 0.05f;
            if (wet)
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
            else body.angularDamping = 0.15f;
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

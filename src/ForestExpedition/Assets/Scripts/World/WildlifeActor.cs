using System.Collections.Generic;
using ForestExpedition.Player;
using UnityEngine;

namespace ForestExpedition.World
{
    public enum WildlifeKind { Trout, Raven, Deer }

    /// <summary>Small habitat-specific movement state machine with articulated animation and physical remains.</summary>
    public sealed class WildlifeActor : MonoBehaviour
    {
        private sealed class Joint
        {
            public Transform Transform;
            public Quaternion Rest;
            public void Pose(Vector3 angles) { if (Transform != null) Transform.localRotation = Rest * Quaternion.Euler(angles); }
        }

        private WildlifeKind kind;
        private int index;
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Transform visual;
        private CharacterController feet;
        private CapsuleCollider shape;
        private Rigidbody remains;
        private readonly Dictionary<string, Joint> joints = new Dictionary<string, Joint>();
        private Vector3 target;
        private Vector3 threat;
        private float frightenedUntil, nextDecision, phase, nextFlapSound;
        private float speed;
        private float wingExtension;
        private bool perched;
        private AudioSource voice;
        private AudioClip call;
        private System.Random random;
        public LivingEntity Life { get; private set; }
        public WildlifeKind Kind => kind;
        public bool IsFleeing => Time.time < frightenedUntil;

        public void Initialize(WildlifeKind species, int ordinal, Transform model, ForestWorld forest, FirstPersonExplorer player)
        {
            kind = species; index = ordinal; visual = model; world = forest; explorer = player;
            random = new System.Random(9713 + index * 31 + (int)kind * 739);
            phase = Next() * 10;
            foreach (var part in model.GetComponentsInChildren<Transform>())
                if (!joints.ContainsKey(part.name)) joints.Add(part.name, new Joint { Transform = part, Rest = part.localRotation });
            Life = gameObject.AddComponent<LivingEntity>();
            Life.Initialize(kind == WildlifeKind.Trout ? "Brown trout" : kind == WildlifeKind.Raven ? "Raven" : "Roe deer",
                kind == WildlifeKind.Deer ? 100 : kind == WildlifeKind.Raven ? 28 : 15);
            Life.Damaged += OnDamage;
            Life.Died += Die;
            if (kind == WildlifeKind.Deer)
            {
                feet = gameObject.AddComponent<CharacterController>();
                feet.center = new Vector3(0, 0.75f, 0);
                feet.height = 1.45f; feet.radius = 0.32f; feet.slopeLimit = 48; feet.stepOffset = 0.3f;
            }
            else
            {
                shape = gameObject.AddComponent<CapsuleCollider>();
                shape.direction = 2;
                shape.radius = kind == WildlifeKind.Trout ? 0.065f : 0.13f;
                shape.height = kind == WildlifeKind.Trout ? 0.42f : 0.48f;
                remains = gameObject.AddComponent<Rigidbody>();
                remains.isKinematic = true; remains.useGravity = false;
                remains.mass = kind == WildlifeKind.Trout ? 0.45f : 1.1f;
            }
            if (kind == WildlifeKind.Raven)
            {
                voice = gameObject.AddComponent<AudioSource>();
                voice.spatialBlend = 1; voice.minDistance = 4; voice.maxDistance = 80;
                voice.rolloffMode = AudioRolloffMode.Linear; voice.playOnAwake = false; voice.dopplerLevel = 0.3f;
                call = CreateRavenCall(); nextFlapSound = Time.time + 6 + index * 3;
            }
            Relocate();
        }

        public void Relocate()
        {
            if (remains != null)
            {
                if (!remains.isKinematic)
                {
                    remains.linearVelocity = Vector3.zero;
                    remains.angularVelocity = Vector3.zero;
                }
                remains.collisionDetectionMode = CollisionDetectionMode.Discrete;
                remains.isKinematic = true;
                remains.useGravity = false;
            }
            if (feet != null) feet.enabled = false;
            if (feet != null && shape != null) shape.enabled = false;
            Life.Initialize(kind == WildlifeKind.Trout ? "Brown trout" : kind == WildlifeKind.Raven ? "Raven" : "Roe deer",
                kind == WildlifeKind.Deer ? 100 : kind == WildlifeKind.Raven ? 28 : 15);
            Vector3 eye = explorer.transform.position;
            double absoluteZ = eye.z + world.OriginZ;
            Vector3 point;
            if (kind == WildlifeKind.Trout)
            {
                double z = absoluteZ + (index % 8 - 3.5) * 3.1 + Next() * 2;
                float x = (float)(world.Sampler.RiverCenter(z) - world.OriginX) + (Next() - 0.5f) * 10;
                point = new Vector3(x, -0.65f - Next() * 1.8f, (float)(z - world.OriginZ));
            }
            else if (kind == WildlifeKind.Deer)
            {
                // A small herd appears on the visible bank; subsequent placements stay in dry habitat.
                float z = eye.z + 8 + index * 6;
                double center = world.Sampler.RiverCenter(z + world.OriginZ) - world.OriginX;
                point = new Vector3((float)center + 31 + index * 2.5f, 0, z);
                point.y = world.HeightAt(point) + 0.07f;
            }
            else
            {
                perched = index < 3;
                point = eye + new Vector3((index - 2) * 7 + 4, 0, 10 + index * 5);
                if (world.HeightAt(point) < 0.3f) point.x = (float)(world.Sampler.RiverCenter(point.z + world.OriginZ) - world.OriginX) + 29;
                // The feet rotate down from the authored flight pose to reach the bank.
                point.y = world.HeightAt(point) + (perched ? 0.16f : 12 + index);
                wingExtension = perched ? 0 : 1;
            }
            transform.SetPositionAndRotation(point, Quaternion.Euler(0, Next() * 360, 0));
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            foreach (Joint joint in joints.Values)
                if (joint.Transform != null) joint.Transform.localRotation = joint.Rest;
            if (feet != null) feet.enabled = true;
            frightenedUntil = 0; target = point; nextDecision = 0; speed = 0;
        }

        private void Update()
        {
            if (world == null || explorer == null) return;
            if (!Life.IsAlive) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float playerDistance = (transform.position - explorer.transform.position).sqrMagnitude;
            float awareness = kind == WildlifeKind.Deer ? (explorer.IsSprinting ? 24 : 11) : kind == WildlifeKind.Raven ? 7 : 3.5f;
            if (playerDistance < awareness * awareness) Startle(explorer.transform.position, awareness);
            if (kind == WildlifeKind.Trout) Swim(dt);
            else if (kind == WildlifeKind.Raven) Fly(dt);
            else Browse(dt);
            Animate(dt);
        }

        private void FixedUpdate()
        {
            if (Life == null || Life.IsAlive || kind != WildlifeKind.Trout || remains == null) return;
            float submerged = Mathf.Clamp01((-0.04f - remains.position.y) / 0.18f);
            if (submerged <= 0) return;
            // Buoyancy belongs to the fixed physics step, independent of render rate.
            float lift = 12f * submerged - remains.linearVelocity.y * 2f;
            remains.AddForce(Vector3.up * lift, ForceMode.Acceleration);
        }

        public void Startle(Vector3 point, float radius)
        {
            if (!Life.IsAlive || (point - transform.position).sqrMagnitude > radius * radius) return;
            frightenedUntil = Time.time + 4.5f;
            threat = point;
            nextDecision = 0;
            if (kind == WildlifeKind.Raven) perched = false;
        }

        private void Swim(float dt)
        {
            if (Time.time > nextDecision || (target - transform.position).sqrMagnitude < 0.15f)
            {
                nextDecision = Time.time + 2 + Next() * 3;
                double z = transform.position.z + world.OriginZ + (Next() - 0.5f) * 10;
                if (IsFleeing) z += Mathf.Sign(transform.position.z - threat.z) * 7;
                float x = (float)(world.Sampler.RiverCenter(z) - world.OriginX) + (Next() - 0.5f) * 11;
                target = new Vector3(x, -0.7f - Next() * 1.9f, (float)(z - world.OriginZ));
            }
            speed = Mathf.Lerp(speed, IsFleeing ? 2.8f : 0.55f, dt * 4);
            Vector3 direction = target - transform.position;
            if (direction.sqrMagnitude > 0.02f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), dt * 2.8f);
            Vector3 next = transform.position + transform.forward * (speed * dt);
            float bottom = world.HeightAt(next) + 0.25f;
            if (bottom > -0.4f) { nextDecision = 0; return; }
            next.y = Mathf.Clamp(next.y, bottom, -0.3f);
            transform.position = next;
        }

        private void Browse(float dt)
        {
            if (Time.time > nextDecision)
            {
                nextDecision = Time.time + (IsFleeing ? 0.65f : 4 + Next() * 7);
                Vector3 direction = IsFleeing ? transform.position - threat : new Vector3(Next() - 0.5f, 0, Next() - 0.5f);
                direction.y = 0;
                target = transform.position + direction.normalized * (IsFleeing ? 13 : 2 + Next() * 4);
                if (world.HeightAt(target) < 1 || world.Sampler.Slope(target.x + world.OriginX, target.z + world.OriginZ) > 0.65f)
                    target = transform.position + Vector3.right * 6;
            }
            Vector3 delta = target - transform.position; delta.y = 0;
            float wantedSpeed = delta.sqrMagnitude > 0.4f ? IsFleeing ? 5.7f : 0.6f : 0;
            speed = Mathf.MoveTowards(speed, wantedSpeed, dt * 5);
            if (speed > 0.05f)
            {
                var heading = delta.normalized;
                if (Physics.SphereCast(transform.position + Vector3.up * 0.7f, 0.22f, heading, out RaycastHit hit, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && hit.collider.gameObject != gameObject && !(hit.collider is TerrainCollider))
                {
                    heading = Quaternion.Euler(0, 65, 0) * heading;
                    target = transform.position + heading * 4;
                }
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(heading), dt * 4);
            }
            feet.Move((transform.forward * speed + Vector3.down * 7) * dt);
        }

        private void Fly(float dt)
        {
            if (perched)
            {
                speed = 0;
                if (Time.time > nextDecision) { nextDecision = Time.time + 4 + Next() * 8; transform.Rotate(0, (Next() - 0.5f) * 90, 0); }
            }
            else
            {
                if (Time.time > nextDecision || (target - transform.position).sqrMagnitude < 9)
                {
                    nextDecision = Time.time + 4 + Next() * 4;
                    float angle = Next() * Mathf.PI * 2;
                    target = explorer.transform.position + new Vector3(Mathf.Cos(angle) * 35, 0, Mathf.Sin(angle) * 35);
                    target.y = Mathf.Max(world.HeightAt(target) + 15, explorer.transform.position.y + 12) + Next() * 9;
                }
                speed = Mathf.MoveTowards(speed, IsFleeing ? 10 : 6, dt * 6);
                Vector3 direction = target - transform.position;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), dt * 1.3f);
                transform.position += transform.forward * (speed * dt);
                float minimumHeight = world.HeightAt(transform.position) + 0.4f;
                if (transform.position.y < minimumHeight) transform.position += Vector3.up * (minimumHeight - transform.position.y);
            }
            if (Time.time > nextFlapSound && voice != null)
            {
                nextFlapSound = Time.time + 15 + Next() * 25;
                voice.pitch = 0.9f + Next() * 0.22f;
                voice.PlayOneShot(call, 0.2f);
            }
        }

        private void Animate(float dt)
        {
            phase += dt * (kind == WildlifeKind.Trout ? 7 + speed * 5 : kind == WildlifeKind.Raven ? 10 : 1 + speed * 3.5f);
            if (kind == WildlifeKind.Trout)
            {
                Pose("TroutTail", new Vector3(0, Mathf.Sin(phase) * 22, 0));
                Pose("TroutPectoral_L", new Vector3(0, 0, Mathf.Sin(phase * 0.7f) * 14));
                Pose("TroutPectoral_R", new Vector3(0, 0, -Mathf.Sin(phase * 0.7f) * 14));
                visual.localRotation = Quaternion.Euler(0, Mathf.Sin(phase) * 3, Mathf.Sin(phase * 0.4f) * 3);
            }
            else if (kind == WildlifeKind.Raven)
            {
                wingExtension = Mathf.MoveTowards(wingExtension, perched ? 0 : 1, dt * 2.4f);
                float flap = Mathf.Lerp(2, Mathf.Sin(phase) * 38, wingExtension);
                // Wings extend along local +/-X. Sweep them back about Y to fold;
                // a steep Z rotation would drive the feather tips through the ground.
                float fold = Mathf.Lerp(82, 0, wingExtension);
                Pose("RavenWing_L", new Vector3(0, -fold, flap));
                Pose("RavenWing_R", new Vector3(0, fold, -flap));
                Pose("RavenFeet", new Vector3(Mathf.Lerp(-48, 0, wingExtension), 0, 0));
                Pose("RavenHead", new Vector3(perched ? Mathf.Sin(Time.time * 1.2f + index) * 8 : 0, Mathf.Sin(Time.time * 0.7f + index) * 14, 0));
                Pose("RavenTail", new Vector3(Mathf.Sin(phase * 0.5f) * 7, 0, 0));
            }
            else
            {
                float stride = Mathf.Sin(phase) * Mathf.Min(speed * 21, 42);
                Pose("DeerLegFront_L", new Vector3(stride, 0, 0));
                Pose("DeerLegFront_R", new Vector3(-stride, 0, 0));
                Pose("DeerLegBack_L", new Vector3(-stride, 0, 0));
                Pose("DeerLegBack_R", new Vector3(stride, 0, 0));
                Pose("DeerHead", new Vector3(IsFleeing ? -8 : speed < 0.08f ? 24 + Mathf.Sin(Time.time) * 6 : 0,
                    Mathf.Sin(Time.time * 0.4f + index) * 12, 0));
                Pose("DeerTail", new Vector3(0, 0, Mathf.Sin(Time.time * 2 + index) * 14));
                visual.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(phase)) * Mathf.Min(speed * 0.008f, 0.035f), 0);
            }
        }

        private void Pose(string name, Vector3 angles) { if (joints.TryGetValue(name, out Joint joint)) joint.Pose(angles); }
        private float Next() { return (float)random.NextDouble(); }
        private void OnDamage(float damage, Vector3 point, Vector3 direction) { Startle(explorer.transform.position, 1000); }

        private void Die(Vector3 impulse)
        {
            if (feet != null)
            {
                feet.enabled = false;
                if (shape == null) shape = gameObject.AddComponent<CapsuleCollider>();
                shape.enabled = true;
                shape.center = new Vector3(0, 0.82f, 0); shape.direction = 2; shape.radius = 0.34f; shape.height = 1.35f;
                if (remains == null) remains = gameObject.AddComponent<Rigidbody>();
                remains.mass = 42;
            }
            remains.isKinematic = false; remains.useGravity = true;
            remains.interpolation = RigidbodyInterpolation.Interpolate;
            remains.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            remains.linearDamping = kind == WildlifeKind.Trout ? 2.5f : 0.1f;
            remains.angularDamping = 0.7f;
            remains.AddForce(impulse.normalized * (kind == WildlifeKind.Deer ? 45 : 1.5f), ForceMode.Impulse);
            remains.AddTorque(transform.forward * (kind == WildlifeKind.Deer ? 20 : 0.2f), ForceMode.Impulse);
        }

        public void ShiftOrigin(Vector3 shift)
        {
            if (feet != null) feet.enabled = false;
            transform.position -= shift; target -= shift; threat -= shift;
            if (remains != null) remains.position = transform.position;
            if (feet != null && Life.IsAlive) feet.enabled = true;
        }

        private static AudioClip CreateRavenCall()
        {
            const int rate = 16000;
            var samples = new float[rate];
            var noise = new System.Random(347);
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate;
                float local = t % 0.48f;
                if (local > 0.27f) continue;
                float envelope = Mathf.Sin(local / 0.27f * Mathf.PI);
                float rasp = Mathf.Sin(t * Mathf.PI * 2 * (510 - local * 210)) + Mathf.Sin(t * 6100) * 0.27f;
                samples[i] = (rasp * 0.32f + ((float)noise.NextDouble() - 0.5f) * 0.25f) * envelope;
            }
            var clip = AudioClip.Create("Distant raven", samples.Length, 1, rate, false); clip.SetData(samples, 0); return clip;
        }

        private void OnDestroy()
        {
            if (call != null) Destroy(call);
        }
    }
}

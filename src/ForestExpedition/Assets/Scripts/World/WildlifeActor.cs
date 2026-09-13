using ForestExpedition.Player;
using ForestExpedition.Rendering;
using UnityEngine;

namespace ForestExpedition.World
{
    public enum WildlifeKind { Trout, Raven, Deer, Rabbit }
    public enum WildlifeActivity { Swimming, Resting, Walking, Grazing, Drinking, Fleeing, Perched, TakingOff, Flying, Gliding, Landing, Foraging }

    /// <summary>Habitat movement and graded perception. Anatomy and physical remains have separate owners.</summary>
    public sealed class WildlifeActor : MonoBehaviour
    {
        private WildlifeKind kind;
        private int index, placements;
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private WildlifePopulation population;
        private Transform visual;
        private WildlifeRig rig;
        private WildlifeCorpse corpse;
        private CharacterController feet;
        private CapsuleCollider shape;
        private Rigidbody remains;
        private readonly WildlifeAwareness awareness = new WildlifeAwareness();
        private readonly RaycastHit[] sightHits = new RaycastHit[16];
        private readonly RaycastHit[] groundHits = new RaycastHit[12];
        private readonly Collider[] spawnContacts = new Collider[12];
        private readonly RaycastHit[] obstacleHits = new RaycastHit[16];
        private readonly RaycastHit[] overflowObstacleHits = new RaycastHit[64];
        private Vector3 home, target, threat;
        private float nextDecision, nextSense, evidence, phase, gait, speed, bank, flightStarted, nextCall;
        private float nextForageSearch, forageLandingTime, forageUntil;
        private Vector3 forageLandingPoint;
        private bool forageApproach, forageRetryPending;
        private int forageAttempts;
        private bool perched, drinkingTarget;
        private float achievedSpeed, stalledSeconds, flightAvoidUntil;
        private Vector3 flightAvoidDirection, diagnosticDestination;
        private bool hasDiagnosticDestination;
        private AudioSource voice;
        private AcousticEmitter acousticVoice;
        private readonly AudioClip[] calls = new AudioClip[3];
        private System.Random random;
        public LivingEntity Life { get; private set; }
        public WildlifeKind Kind => kind;
        public bool IsFleeing => awareness.IsFleeing;
        public WildlifeMood Mood => awareness.Mood;
        public WildlifeActivity Activity { get; private set; }
        public bool ShowcaseFrozen { get; set; }
        public int SpawnRevision => placements;
        public int PopulationSlot => index;
        public double HabitatGlobalX => home.x + world.OriginX;
        public double HabitatGlobalZ => home.z + world.OriginZ;
        public bool IsHarvested { get; private set; }
        public float DeathTime { get; private set; }
        public WildlifeActor ScavengingTarget { get; private set; }
        public float AchievedSpeed => achievedSpeed;
        public float GaitCycle => gait;
        public int ObstacleAvoidanceCount { get; private set; }
        public int FlightContactCount { get; private set; }
        public Collider LastAvoidedObstacle { get; private set; }
        public int ObstacleQueryRetries { get; private set; }
        public int SaturatedFlightStops { get; private set; }
        public int ScavengingLandingRetries { get; private set; }
        public int ScavengingLandingFailures { get; private set; }
        public Vector3 ScavengingLandingPoint => forageLandingPoint;
        public Vector3 MovementTarget => target;
        public Collider LastFlightObstacle { get; private set; }

        /// <summary>Controls intent for native movement witnesses; collision, steering and animation remain live.</summary>
        public void SetDiagnosticDestination(Vector3 destination)
        {
            diagnosticDestination = destination; hasDiagnosticDestination = true;
            awareness.Reset(); evidence = 0; ShowcaseFrozen = false;
            flightAvoidUntil = 0; stalledSeconds = 0;
        }

        public void ClearDiagnosticDestination() { hasDiagnosticDestination = false; nextDecision = 0; }

        public void MarkHarvested() => IsHarvested = true;

        public void Initialize(WildlifeKind species, int ordinal, Transform model, ForestWorld forest,
            FirstPersonExplorer player, WildlifePopulation owner = null)
        {
            kind = species; index = ordinal; visual = model; world = forest; explorer = player; population = owner;
            random = new System.Random(9713 + index * 31 + (int)kind * 739);
            phase = Next() * 10;
            rig = new WildlifeRig(transform, model, world);
            Life = gameObject.AddComponent<LivingEntity>();
            Life.Damaged += OnDamage; Life.Died += Die;
            if (kind == WildlifeKind.Deer || kind == WildlifeKind.Rabbit)
            {
                feet = gameObject.AddComponent<CharacterController>();
                bool rabbit = kind == WildlifeKind.Rabbit;
                feet.center = new Vector3(0, rabbit ? 0.15f : 0.48f, 0);
                feet.height = rabbit ? 0.30f : 0.95f; feet.radius = rabbit ? 0.10f : 0.20f;
                feet.slopeLimit = 42; feet.stepOffset = rabbit ? 0.10f : 0.20f;
                feet.skinWidth = rabbit ? 0.015f : 0.025f;
            }
            else
            {
                shape = gameObject.AddComponent<CapsuleCollider>(); shape.direction = 2;
                shape.radius = kind == WildlifeKind.Trout ? 0.083f : 0.095f; shape.height = kind == WildlifeKind.Trout ? 0.46f : 0.42f;
                remains = gameObject.AddComponent<Rigidbody>();
                remains.isKinematic = true; remains.useGravity = false;
                remains.mass = kind == WildlifeKind.Trout ? 0.85f : 1.1f;
            }
            if (kind == WildlifeKind.Raven)
            {
                voice = gameObject.AddComponent<AudioSource>();
                voice.spatialBlend = 1; voice.minDistance = 4; voice.maxDistance = 80;
                voice.rolloffMode = AudioRolloffMode.Linear; voice.playOnAwake = false; voice.dopplerLevel = 0.3f;
                acousticVoice = gameObject.AddComponent<AcousticEmitter>();
                acousticVoice.Initialize(voice, ignoredRoot: transform);
                for (int i = 0; i < calls.Length; i++) calls[i] = Resources.Load<AudioClip>("ForestWildlifeAudio/corvid0" + (i + 1));
                nextCall = Time.time + 6 + index * 3;
            }
            Relocate();
        }

        public void Relocate()
        {
            bool initial = placements == 0;
            if (!TryHabitat(initial, out Vector3 point)) return;
            placements++;
            IsHarvested = false; DeathTime = 0; ScavengingTarget = null;
            forageApproach = forageRetryPending = false; forageAttempts = 0;
            nextForageSearch = Time.time + 5 + index * 0.7f;
            corpse?.Reset();
            if (remains != null)
            {
                if (!remains.isKinematic) { remains.linearVelocity = Vector3.zero; remains.angularVelocity = Vector3.zero; }
                remains.collisionDetectionMode = CollisionDetectionMode.Discrete;
                remains.isKinematic = true; remains.useGravity = false;
            }
            if (feet != null) feet.enabled = false;
            if (feet != null && shape != null) shape.enabled = false;
            Life.Initialize(kind == WildlifeKind.Trout ? "River fish" : kind == WildlifeKind.Raven ? "Raven"
                : kind == WildlifeKind.Rabbit ? "Rabbit" : "Deer",
                kind == WildlifeKind.Deer ? 100 : kind == WildlifeKind.Rabbit ? 24 : kind == WildlifeKind.Raven ? 28 : 15);
            home = point;
            perched = kind == WildlifeKind.Raven && (initial ? index < 3 : Next() < 0.6f);
            if (kind == WildlifeKind.Raven && !perched) point.y += 10 + index;
            transform.SetPositionAndRotation(point, Quaternion.Euler(0, Next() * 360, 0));
            rig.Reset(perched);
            visual.gameObject.SetActive(true);
            if (feet != null) feet.enabled = true;
            awareness.Reset(); target = point; threat = point; nextDecision = 0; speed = 0;
            achievedSpeed = stalledSeconds = 0; hasDiagnosticDestination = false; flightAvoidUntil = 0;
            flightStarted = Time.time; ShowcaseFrozen = false; drinkingTarget = false;
            Activity = kind == WildlifeKind.Trout ? WildlifeActivity.Swimming : kind == WildlifeKind.Raven
                ? perched ? WildlifeActivity.Perched : WildlifeActivity.Flying : WildlifeActivity.Grazing;
        }

        private bool TryHabitat(bool initial, out Vector3 point)
        {
            Vector3 eye = explorer.transform.position;
            point = transform.position;
            for (int attempt = 0; attempt < 128; attempt++)
            {
                float offset = initial ? kind == WildlifeKind.Trout ? (index % 8 - 3.5f) * 3.1f : 13 + index * 6
                    : (Next() < 0.5f ? -1 : 1) * (95 + Next() * 65);
                float spread = initial && kind != WildlifeKind.Trout ? Mathf.Min(65, 5 + attempt * 2) : 3;
                Vector3 candidate = new Vector3(0, 0, eye.z + offset + (Next() - 0.5f) * spread);
                float river = (float)(world.Sampler.RiverCenter(candidate.z + world.OriginZ) - world.OriginX);
                candidate.x = river + (kind == WildlifeKind.Trout ? (Next() - 0.5f) * 10 : 25 + Next() * 35);
                float sampled = world.HeightAt(candidate);
                candidate.y = sampled;
                if (!initial && population != null && population.IsVisible(candidate + Vector3.up)) continue;
                if (kind == WildlifeKind.Trout)
                {
                    if (sampled > -0.7f) continue;
                    candidate.y = Mathf.Clamp(-0.65f - Next() * 1.7f, sampled + 0.23f, -0.28f);
                }
                else
                {
                    if (sampled < 0.45f || world.Sampler.Slope(candidate.x + world.OriginX, candidate.z + world.OriginZ) > 0.55f) continue;
                    if (!TryTerrainGround(candidate, out float height)) continue;
                    candidate.y = height;
                    int contacts = Physics.OverlapCapsuleNonAlloc(candidate + Vector3.up * 0.30f,
                        candidate + Vector3.up * 0.80f, 0.22f, spawnContacts, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    bool obstructed = false;
                    for (int i = 0; i < contacts; i++)
                        if (!(spawnContacts[i] is TerrainCollider) && spawnContacts[i].GetComponentInParent<WildlifeActor>() != this) obstructed = true;
                    if (obstructed) continue;
                    candidate.y += kind == WildlifeKind.Raven ? 0.195f : 0.025f;
                }
                point = candidate;
                return true;
            }
            // A distant tile may not have streamed yet. Keep the existing animal and retry later.
            return false;
        }

        private bool TryTerrainGround(Vector3 point, out float height)
        {
            height = world.HeightAt(point);
            Vector3 start = new Vector3(point.x, height + 4, point.z);
            int count = Physics.RaycastNonAlloc(start, Vector3.down, groundHits, 8,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (groundHits[i].collider is TerrainCollider) { height = groundHits[i].point.y; return true; }
            return false;
        }

        private void Update()
        {
            if (world == null || explorer == null) return;
            if (placements == 0)
            {
                visual.gameObject.SetActive(false);
                if (Time.time > nextDecision) { nextDecision = Time.time + 0.5f; Relocate(); }
                return;
            }
            if (!Life.IsAlive) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector3 beforeMovement = transform.position;
            if (!ShowcaseFrozen)
            {
                if (!hasDiagnosticDestination) Sense();
                bool fleeing = IsFleeing;
                awareness.Observe(dt, hasDiagnosticDestination ? 0 : evidence);
                if (!fleeing && IsFleeing) nextDecision = 0;
                if (kind == WildlifeKind.Trout) Swim(dt);
                else if (kind == WildlifeKind.Raven) Fly(dt);
                else Browse(dt);
            }
            else speed = 0;
            Vector3 travelled = transform.position - beforeMovement;
            if (feet != null) travelled.y = 0;
            achievedSpeed = dt > 0 ? travelled.magnitude / dt : 0;
            if (achievedSpeed < 0.01f) achievedSpeed = 0;
            float animationSpeed = feet != null ? achievedSpeed : speed;
            phase += dt * (kind == WildlifeKind.Trout ? 5 + speed * 5 : kind == WildlifeKind.Raven ? 13 : 1);
            gait += dt * animationSpeed / (IsFleeing ? 1.45f : 0.55f);
            rig.Tick(kind, Activity, Mood, animationSpeed, gait, phase, dt, perched, bank);
        }

        private void Sense()
        {
            if (Time.time < nextSense) return;
            nextSense = Time.time + 0.18f + index * 0.002f;
            Vector3 origin = transform.position + Vector3.up * (kind == WildlifeKind.Deer ? 0.98f : kind == WildlifeKind.Rabbit ? 0.22f : 0.04f);
            Vector3 player = explorer.transform.position + Vector3.up * (explorer.IsCrouching ? 0.65f : 1.0f);
            Vector3 direction = player - origin;
            float distance = direction.magnitude;
            float range = kind == WildlifeKind.Deer ? 34 : kind == WildlifeKind.Raven ? 30 : kind == WildlifeKind.Rabbit ? 23 : 7;
            evidence = WildlifeAwareness.SightEvidence(distance, Vector3.Dot(transform.forward, direction.normalized),
                range, kind == WildlifeKind.Trout ? -0.6f : -0.34f, false, explorer.IsCrouching, explorer.WorldSpeed);
            if (kind == WildlifeKind.Trout && !explorer.IsInWater) evidence = 0;
            if (evidence <= 0) return;
            int count = Physics.RaycastNonAlloc(origin, direction.normalized, sightHits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hit = sightHits[i].collider;
                if (hit.GetComponentInParent<WildlifeActor>() == this || hit.GetComponentInParent<FirstPersonExplorer>() == explorer) continue;
                evidence = 0; return;
            }
            threat = explorer.transform.position;
        }

        public void Startle(Vector3 point, float radius)
        {
            if (!Life.IsAlive || radius <= 0 || ShowcaseFrozen) return;
            float distance = Vector3.Distance(point, transform.position);
            if (distance >= radius) return;
            threat = point; bool wasFleeing = IsFleeing;
            awareness.Hear(1 - distance / radius);
            if (!wasFleeing && IsFleeing) nextDecision = 0;
        }

        private void Swim(float dt)
        {
            Activity = IsFleeing ? WildlifeActivity.Fleeing : WildlifeActivity.Swimming;
            if (Time.time > nextDecision || (target - transform.position).sqrMagnitude < 0.20f)
            {
                nextDecision = Time.time + 2 + Next() * 3;
                double z = home.z + world.OriginZ + (Next() - 0.5f) * 19;
                if (IsFleeing) z = transform.position.z + world.OriginZ + Mathf.Sign(transform.position.z - threat.z) * 7;
                float x = (float)(world.Sampler.RiverCenter(z) - world.OriginX) + (Next() - 0.5f) * 9;
                target = new Vector3(x, -0.65f - Next() * 1.7f, (float)(z - world.OriginZ));
                target.y = Mathf.Clamp(target.y, world.HeightAt(target) + 0.25f, -0.28f);
            }
            speed = Mathf.MoveTowards(speed, IsFleeing ? 2.7f : 0.36f + index % 3 * 0.06f, dt * 3);
            Vector3 direction = target - transform.position;
            if (population != null) direction += population.Separation(this, 0.7f) * 0.5f;
            Turn(direction, dt, 130);
            Vector3 next = transform.position + transform.forward * (speed * dt);
            float bottom = world.HeightAt(next) + 0.23f;
            if (bottom > -0.40f) { nextDecision = 0; transform.Rotate(0, 110 * dt, 0); return; }
            next.y = Mathf.Clamp(next.y, bottom, -0.28f); transform.position = next;
        }

        private void Browse(float dt)
        {
            if (!TryTerrainGround(transform.position, out float ground)) { speed = 0; return; }
            if (transform.position.y < ground - 0.12f)
            {
                feet.enabled = false;
                transform.position = new Vector3(transform.position.x, ground + 0.025f, transform.position.z);
                feet.enabled = true; rig.Reset(false);
            }
            if (kind == WildlifeKind.Rabbit) { BrowseRabbit(dt); return; }
            if (hasDiagnosticDestination) { Activity = WildlifeActivity.Walking; target = diagnosticDestination; }
            else if (IsFleeing)
            {
                Activity = WildlifeActivity.Fleeing;
                if (Time.time > nextDecision) { target = DryTarget(transform.position - threat, 14); nextDecision = Time.time + 0.9f; }
            }
            else if (Mood == WildlifeMood.Alert || Mood == WildlifeMood.Suspicious)
            {
                Activity = WildlifeActivity.Resting; speed = Mathf.MoveTowards(speed, 0, dt * 5);
                Vector3 look = threat - transform.position; look.y = 0;
                Turn(look, dt, Mood == WildlifeMood.Alert ? 80 : 32);
                feet.Move(Vector3.down * (5 * dt)); return;
            }
            else if (Time.time > nextDecision)
            {
                nextDecision = Time.time + 4 + Next() * 7;
                if (Next() < 0.57f) { Activity = WildlifeActivity.Grazing; target = transform.position; drinkingTarget = false; }
                else
                {
                    Activity = WildlifeActivity.Walking;
                    Vector3 direction = home - transform.position; direction.y = 0;
                    if (direction.sqrMagnitude < 100) direction = new Vector3(Next() - 0.5f, 0, Next() - 0.5f);
                    target = DryTarget(direction, 3 + Next() * 6);
                    drinkingTarget = Next() < 0.25f && FindDrinkingSpot(out target);
                }
            }
            Vector3 delta = target - transform.position; delta.y = 0;
            if (!IsFleeing && Activity == WildlifeActivity.Walking && delta.sqrMagnitude < 0.22f)
            {
                Activity = drinkingTarget ? WildlifeActivity.Drinking : WildlifeActivity.Grazing;
                nextDecision = Time.time + 5 + Next() * 5;
            }
            float wanted = (Activity == WildlifeActivity.Walking || IsFleeing) && delta.sqrMagnitude > 0.18f ? IsFleeing ? 5.2f : 0.55f : 0;
            speed = Mathf.MoveTowards(speed, wanted, dt * (IsFleeing ? 6 : 1.3f));
            if (speed > 0.03f)
            {
                Vector3 heading = delta.normalized;
                if (population != null) heading = (heading + population.Separation(this, 1.7f) * 0.8f).normalized;
                Turn(AvoidObstacle(heading), dt, IsFleeing ? 160 : 90);
            }
            MoveOnGround(dt);
        }

        private void BrowseRabbit(float dt)
        {
            if (hasDiagnosticDestination) { Activity = WildlifeActivity.Walking; target = diagnosticDestination; }
            else if (IsFleeing)
            {
                Activity = WildlifeActivity.Fleeing;
                if (Time.time > nextDecision)
                {
                    Vector3 away = transform.position - threat;
                    target = DryTarget(Quaternion.Euler(0, (Next() - 0.5f) * 46, 0) * away, 8);
                    nextDecision = Time.time + 0.8f;
                }
            }
            else if (Mood == WildlifeMood.Alert || Mood == WildlifeMood.Suspicious)
            {
                Activity = WildlifeActivity.Resting;
                speed = Mathf.MoveTowards(speed, 0, dt * 8);
                Vector3 look = threat - transform.position; look.y = 0; Turn(look, dt, 80);
                feet.Move(Vector3.down * (5 * dt)); return;
            }
            else if (Time.time > nextDecision)
            {
                nextDecision = Time.time + 4 + Next() * 8;
                if (Next() < 0.65f) { Activity = WildlifeActivity.Grazing; target = transform.position; }
                else
                {
                    Activity = WildlifeActivity.Walking;
                    Vector3 towardHome = home - transform.position; towardHome.y = 0;
                    if (towardHome.sqrMagnitude < 16) towardHome = new Vector3(Next() - 0.5f, 0, Next() - 0.5f);
                    target = DryTarget(towardHome, 1 + Next() * 2.5f);
                }
            }
            Vector3 direction = target - transform.position; direction.y = 0;
            if (!IsFleeing && direction.sqrMagnitude < 0.08f) Activity = WildlifeActivity.Grazing;
            bool moving = IsFleeing || Activity == WildlifeActivity.Walking;
            speed = Mathf.MoveTowards(speed, moving && direction.sqrMagnitude > 0.05f ? IsFleeing ? 3.8f : 1.25f : 0, dt * 7);
            if (speed > 0.02f)
            {
                if (population != null) direction = direction.normalized + population.Separation(this, 0.7f);
                Turn(AvoidObstacle(direction.normalized), dt, IsFleeing ? 260 : 160);
            }
            MoveOnGround(dt);
        }

        private void MoveOnGround(float dt)
        {
            Vector3 before = transform.position;
            feet.Move((transform.forward * speed + Vector3.down * 5) * dt);
            Vector3 moved = transform.position - before; moved.y = 0;
            stalledSeconds = speed > 0.2f && moved.magnitude < speed * dt * 0.15f ? stalledSeconds + dt : 0;
            if (stalledSeconds < 0.4f) return;
            stalledSeconds = 0;
            target = DryTarget(Quaternion.Euler(0, index % 2 == 0 ? 75 : -75, 0) * transform.forward, 3);
            nextDecision = Time.time + 0.6f;
        }

        private Vector3 DryTarget(Vector3 direction, float distance)
        {
            direction.y = 0;
            if (direction.sqrMagnitude < 0.01f) direction = transform.forward;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float angle = attempt == 0 ? 0 : (attempt % 2 == 0 ? 1 : -1) * ((attempt + 1) / 2) * 28;
                Vector3 point = transform.position + Quaternion.Euler(0, angle, 0) * direction.normalized * distance;
                if (world.HeightAt(point) > 0.45f && world.Sampler.Slope(point.x + world.OriginX, point.z + world.OriginZ) < 0.60f) return point;
            }
            return transform.position;
        }

        private bool FindDrinkingSpot(out Vector3 point)
        {
            point = target;
            double z = home.z + world.OriginZ + (Next() - 0.5f) * 12;
            float river = (float)(world.Sampler.RiverCenter(z) - world.OriginX), side = Mathf.Sign(home.x - river);
            for (float offset = 9; offset < 29; offset += 0.6f)
            {
                Vector3 candidate = new Vector3(river + side * offset, 0, (float)(z - world.OriginZ));
                float height = world.HeightAt(candidate);
                if (height < 0.12f || height > 0.45f || world.Sampler.Slope(candidate.x + world.OriginX, candidate.z + world.OriginZ) > 0.40f) continue;
                candidate.y = height; point = candidate; return true;
            }
            return false;
        }

        private Vector3 AvoidObstacle(Vector3 heading)
        {
            Vector3 center = transform.TransformPoint(feet.center);
            float radius = feet.radius * 0.9f;
            float distance = Mathf.Max(kind == WildlifeKind.Rabbit ? 0.7f : 1.2f, speed * 0.45f);
            RaycastHit[] hits = obstacleHits;
            int count = Physics.SphereCastNonAlloc(center, radius, heading, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = overflowObstacleHits; ObstacleQueryRetries++;
                count = Physics.SphereCastNonAlloc(center, radius, heading, hits, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            }
            if (count == hits.Length)
            {
                // Saturated queries do not guarantee that the nearest obstacle was returned.
                speed = 0; nextDecision = Time.time + 0.4f;
                target = DryTarget(Quaternion.Euler(0, 100, 0) * heading, 3);
                return target - transform.position;
            }
            if (TryNearestObstacle(hits, count, true, out RaycastHit hit))
            {
                ObstacleAvoidanceCount++;
                LastAvoidedObstacle = hit.collider;
                Vector3 normal = hit.normal; normal.y = 0;
                Vector3 tangent = Vector3.Cross(Vector3.up, normal).normalized;
                if (Vector3.Dot(tangent, heading) < 0) tangent = -tangent;
                heading = (tangent + normal * 0.7f).normalized;
                target = DryTarget(heading, IsFleeing ? 8 : 3);
            }
            Vector3 ahead = transform.position + heading * 1.4f;
            if (world.HeightAt(ahead) < 0.08f || world.Sampler.Slope(ahead.x + world.OriginX, ahead.z + world.OriginZ) > 0.75f)
            {
                target = DryTarget(Quaternion.Euler(0, 70, 0) * heading, 4);
                heading = target - transform.position; heading.y = 0; heading.Normalize();
            }
            return heading;
        }

        private bool TryNearestObstacle(RaycastHit[] hits, int count, bool ignoreTerrain, out RaycastHit nearest)
        {
            nearest = default; float distance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider.GetComponentInParent<WildlifeActor>() == this
                    || (ignoreTerrain && hit.collider is TerrainCollider) || hit.distance >= distance) continue;
                nearest = hit; distance = hit.distance;
            }
            return distance < float.MaxValue;
        }

        private void Fly(float dt)
        {
            if (hasDiagnosticDestination)
            {
                perched = false; Activity = WildlifeActivity.Flying; target = diagnosticDestination;
                nextDecision = Time.time + 1;
            }
            else if (Forage(dt)) return;
            if (perched)
            {
                Activity = WildlifeActivity.Perched; speed = 0;
                if (IsFleeing || Time.time > nextDecision)
                {
                    if (!IsFleeing && (nextDecision == 0 || Next() < 0.75f)) nextDecision = Time.time + 12 + Next() * 18;
                    else
                    {
                        perched = false; Activity = WildlifeActivity.TakingOff; flightStarted = Time.time;
                        Vector3 away = IsFleeing ? transform.position - threat : transform.forward; away.y = 0;
                        target = transform.position + away.normalized * 14 + Vector3.up * 8; nextDecision = Time.time + 3;
                    }
                }
            }
            if (!perched)
            {
                if (IsFleeing && Activity == WildlifeActivity.Landing) nextDecision = 0;
                if (ScavengingTarget == null && (Time.time > nextDecision
                    || (Activity != WildlifeActivity.Landing && (target - transform.position).sqrMagnitude < 1)))
                {
                    if (!IsFleeing && Time.time - flightStarted > 18 && Next() < 0.45f)
                    {
                        target = home + new Vector3((Next() - 0.5f) * 10, 0, (Next() - 0.5f) * 10);
                        if (TryLandingPoint(target, out Vector3 landingPoint))
                        { target = landingPoint; Activity = WildlifeActivity.Landing; nextDecision = Time.time + 18; }
                        else { target.y = world.HeightAt(target) + 6; Activity = WildlifeActivity.Flying; nextDecision = Time.time + 2; }
                    }
                    else
                    {
                        Vector3 away = IsFleeing ? (transform.position - threat).normalized * 30 : new Vector3((Next() - 0.5f) * 65, 0, (Next() - 0.5f) * 65);
                        target = (IsFleeing ? transform.position : home) + away;
                        target.y = Mathf.Max(world.HeightAt(target) + 10, home.y + 9) + Next() * 10;
                        Activity = !IsFleeing && Next() < 0.35f ? WildlifeActivity.Gliding : WildlifeActivity.Flying;
                        nextDecision = Time.time + 5 + Next() * 4;
                    }
                }
                Vector3 direction = target - transform.position;
                if (Time.time < flightAvoidUntil) direction = flightAvoidDirection;
                bool landing = Activity == WildlifeActivity.Landing;
                bool approachingFood = ScavengingTarget != null && forageApproach;
                speed = Mathf.MoveTowards(speed, landing || approachingFood
                    ? Mathf.Clamp(direction.magnitude * 1.2f, 0.5f, landing ? 5 : 6) : IsFleeing ? 10 : 6, dt * 5);
                Turn(direction, dt, landing || approachingFood ? 120 : 70);
                Vector3 step = transform.forward * (speed * dt);
                if (Activity == WildlifeActivity.TakingOff && Time.time - flightStarted < 1) step += Vector3.up * (2.8f * dt);
                if ((landing || approachingFood) && direction.magnitude < 1.5f) step = Vector3.ClampMagnitude(direction, speed * dt);
                if (landing && direction.magnitude < 0.65f)
                {
                    Vector3 level = transform.forward; level.y = 0;
                    if (level.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(level);
                }
                MoveInFlight(step, direction);
                float minimum = world.HeightAt(transform.position) + 0.185f;
                if (transform.position.y < minimum) transform.position += Vector3.up * (minimum - transform.position.y);
                if (Activity == WildlifeActivity.Landing && direction.magnitude < 0.12f)
                {
                    Vector3 forward = transform.forward; forward.y = 0;
                    if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
                    transform.rotation = Quaternion.LookRotation(forward.normalized);
                    // Settle the horizontal body onto its validated contact point through the
                    // same sweep. The pitched approach capsule can touch soil before the feet.
                    Vector3 settle = target - transform.position;
                    MoveInFlight(settle, settle);
                    if (Activity == WildlifeActivity.Landing && (target - transform.position).sqrMagnitude < 0.0012f)
                    { perched = true; Activity = WildlifeActivity.Perched; nextDecision = Time.time + 15 + Next() * 20; }
                }
            }
            if (Time.time > nextCall && voice != null)
            {
                nextCall = Time.time + 15 + Next() * 25; voice.pitch = 0.96f + Next() * 0.08f;
                AudioClip recording = calls[random.Next(calls.Length)];
                if (recording != null) acousticVoice.Play(recording, 0.24f, voice.pitch);
            }
        }

        private bool Forage(float dt)
        {
            if (ScavengingTarget != null)
            {
                if (ScavengingTarget.Life.IsAlive || ScavengingTarget.IsHarvested
                    || Mood == WildlifeMood.Alert || IsFleeing || Time.time > forageUntil)
                {
                    ScavengingTarget = null; forageApproach = forageRetryPending = false;
                    nextForageSearch = Time.time + 25;
                    if (perched)
                    {
                        perched = false; Activity = WildlifeActivity.TakingOff; flightStarted = Time.time;
                        Vector3 away = IsFleeing ? transform.position - threat : transform.forward;
                        away.y = 0; target = transform.position + away.normalized * 14 + Vector3.up * 7;
                        nextDecision = Time.time + 3;
                    }
                }
                else if (perched)
                {
                    speed = 0;
                    Activity = Mood == WildlifeMood.Calm ? WildlifeActivity.Foraging : WildlifeActivity.Perched;
                    Vector3 look = ScavengingTarget.transform.position - transform.position; look.y = 0;
                    Turn(look, dt, 50);
                    return true;
                }
                else if (forageRetryPending && Time.time > forageLandingTime)
                {
                    if (!BeginForageApproach()) AbandonForage();
                }
                else if (forageApproach && Time.time > forageLandingTime
                    && (target - transform.position).sqrMagnitude < 0.8f * 0.8f)
                {
                    // Reach the clear approach waypoint before descending. A timer
                    // alone previously sent distant birds through trees to the food.
                    target = forageLandingPoint; Activity = WildlifeActivity.Landing; nextDecision = Time.time + 20;
                    forageApproach = false;
                }
            }
            if (ScavengingTarget == null && Time.time > nextForageSearch)
            {
                nextForageSearch = Time.time + 9 + Next() * 7;
                if (Mood != WildlifeMood.Calm || population == null
                    || !population.TryFindCarrion(this, 65, out WildlifeActor food)) return false;
                ScavengingTarget = food; forageAttempts = 0; forageUntil = Time.time + 40;
                if (!BeginForageApproach()) AbandonForage();
            }
            return false;
        }

        private bool BeginForageApproach()
        {
            if (ScavengingTarget == null || forageAttempts >= 4) return false;
            float angle = (index * 137.5f + forageAttempts++ * 97 + Next() * 30) * Mathf.Deg2Rad;
            Vector3 desired = ScavengingTarget.transform.position
                + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 1.05f;
            if (!TryLandingPoint(desired, out forageLandingPoint))
            { ScavengingLandingFailures++; return false; }
            target = forageLandingPoint + Vector3.up * 3.5f;
            Activity = perched ? WildlifeActivity.TakingOff : WildlifeActivity.Flying;
            perched = false; flightStarted = Time.time;
            forageApproach = true; forageRetryPending = false; forageLandingTime = Time.time + 0.7f;
            nextDecision = Time.time + 6;
            return true;
        }

        private void AbandonForage()
        {
            ScavengingTarget = null; forageApproach = forageRetryPending = false;
            nextForageSearch = Time.time + 15; nextDecision = 0;
        }

        private void AbortLanding()
        {
            if (Activity != WildlifeActivity.Landing) return;
            Activity = WildlifeActivity.Flying; nextDecision = 0;
            if (ScavengingTarget == null) return;
            // An interrupted descent retains its food intent, then tries a different
            // clear side. Random flight must not silently replace an active visit.
            ScavengingLandingRetries++;
            forageApproach = false; forageRetryPending = true;
            forageLandingTime = Time.time + 0.8f;
            target = transform.position + Vector3.up * 3.5f;
        }

        private bool TryLandingPoint(Vector3 desired, out Vector3 point)
        {
            for (int attempt = 0; attempt < 9; attempt++)
            {
                Vector3 candidate = desired;
                if (attempt > 0) candidate += Quaternion.Euler(0, attempt * 45, 0) * Vector3.forward * 0.65f;
                if (!TryTerrainGround(candidate, out float ground) || ground < 0.2f
                    || world.Sampler.Slope(candidate.x + world.OriginX, candidate.z + world.OriginZ) > 0.65f) continue;
                candidate.y = ground + 0.185f;
                int count = Physics.OverlapSphereNonAlloc(candidate, 0.25f, spawnContacts,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool clear = count < spawnContacts.Length;
                for (int i = 0; i < count; i++)
                    if (!(spawnContacts[i] is TerrainCollider) && spawnContacts[i].GetComponentInParent<WildlifeActor>() != this) clear = false;
                if (clear) { point = candidate; return true; }
            }
            point = desired; return false;
        }

        private void MoveInFlight(Vector3 step, Vector3 desiredHeading)
        {
            float distance = step.magnitude;
            if (distance < 0.0001f) return;
            float radius = shape.radius + 0.015f;
            Vector3 half = transform.forward * Mathf.Max(0, shape.height * 0.5f - shape.radius);
            RaycastHit[] hits = obstacleHits;
            int count = Physics.CapsuleCastNonAlloc(transform.position - half, transform.position + half,
                radius, step / distance, hits, distance + 0.02f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = overflowObstacleHits; ObstacleQueryRetries++;
                count = Physics.CapsuleCastNonAlloc(transform.position - half, transform.position + half,
                    radius, step / distance, hits, distance + 0.02f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            }
            if (count == hits.Length)
            {
                // Even the bounded retry is incomplete: preserve the current body position
                // and reverse/climb before trying again, never trust a truncated nearest hit.
                flightAvoidDirection = (-step / distance + Vector3.up * 0.6f).normalized;
                flightAvoidUntil = Time.time + 0.6f;
                AbortLanding();
                SaturatedFlightStops++;
                return;
            }
            if (TryNearestObstacle(hits, count, false, out RaycastHit hit))
            {
                step = step / distance * Mathf.Min(distance, Mathf.Max(0, hit.distance - 0.02f));
                flightAvoidDirection = (Vector3.ProjectOnPlane(desiredHeading.normalized, hit.normal)
                    + hit.normal * 0.8f + Vector3.up * 1.4f).normalized;
                flightAvoidUntil = Time.time + 0.6f;
                LastFlightObstacle = hit.collider;
                AbortLanding();
                FlightContactCount++;
            }
            transform.position += step;
        }

        private void Turn(Vector3 direction, float dt, float degreesPerSecond)
        {
            if (direction.sqrMagnitude < 0.001f) return;
            float angle = Vector3.SignedAngle(transform.forward, direction.normalized, Vector3.up);
            bank = Mathf.Lerp(bank, Mathf.Clamp(-angle * 0.28f, -22, 22), dt * 3);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), degreesPerSecond * dt);
        }

        private void FixedUpdate()
        {
            if (Life == null || Life.IsAlive || kind != WildlifeKind.Trout || remains == null) return;
            float submerged = Mathf.Clamp01((-0.04f - remains.position.y) / 0.18f);
            if (submerged > 0) remains.AddForce(Vector3.up * (12 * submerged - remains.linearVelocity.y * 2), ForceMode.Acceleration);
        }

        private void OnDamage(float damage, Vector3 point, Vector3 direction)
        {
            threat = point - direction.normalized * 8; awareness.Flee(); nextDecision = 0; ShowcaseFrozen = false;
        }

        private void Die(Vector3 impulse)
        {
            DeathTime = Time.time; ScavengingTarget = null;
            if (kind == WildlifeKind.Rabbit)
            {
                feet.enabled = false; rig.FreezeRabbitDeath();
                if (shape == null) shape = gameObject.AddComponent<CapsuleCollider>();
                shape.enabled = true; shape.direction = 2; shape.center = new Vector3(0, 0.12f, 0);
                shape.height = 0.38f; shape.radius = 0.10f;
                if (remains == null) remains = gameObject.AddComponent<Rigidbody>();
                remains.mass = 2; remains.isKinematic = false; remains.useGravity = true;
                remains.linearDamping = 2.5f; remains.angularDamping = 3;
                remains.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                remains.AddForce(impulse.normalized * 0.3f, ForceMode.Impulse); return;
            }
            if (feet != null)
            {
                feet.enabled = false;
                if (shape == null) shape = gameObject.AddComponent<CapsuleCollider>();
                if (remains == null) remains = gameObject.AddComponent<Rigidbody>();
                if (corpse == null) corpse = new WildlifeCorpse(transform, remains, shape, rig);
                corpse.Activate(transform.forward * Mathf.Min(speed * 0.5f, 2.2f), impulse); return;
            }
            remains.isKinematic = false; remains.useGravity = true;
            remains.interpolation = RigidbodyInterpolation.Interpolate;
            remains.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            remains.linearDamping = kind == WildlifeKind.Trout ? 2.5f : 0.8f; remains.angularDamping = 1.5f;
            remains.AddForce(impulse.normalized * 0.7f, ForceMode.Impulse);
            remains.AddTorque(transform.forward * 0.05f, ForceMode.Impulse);
        }

        public void ShiftOrigin(Vector3 shift)
        {
            if (feet != null) feet.enabled = false;
            if (corpse != null) corpse.ShiftOrigin(shift);
            else { transform.position -= shift; if (remains != null) remains.position = transform.position; }
            home -= shift; target -= shift; threat -= shift; diagnosticDestination -= shift;
            forageLandingPoint -= shift; rig.ShiftOrigin(shift);
            if (feet != null && Life.IsAlive) feet.enabled = true;
        }

        public bool TryGetFootContact(int foot, out Vector3 sole, out float clearance, out bool planted)
        {
            return rig.TryGetFootContact(foot, out sole, out clearance, out planted);
        }

        public WildlifeRig.FootContact GetFootDiagnostics(int foot) => rig.GetFootDiagnostics(foot);

        private float Next() => (float)random.NextDouble();
        private void OnDestroy() { corpse?.Dispose(); }
    }
}

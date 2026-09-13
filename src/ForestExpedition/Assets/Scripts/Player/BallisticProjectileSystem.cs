using System;
using ForestExpedition.World;
using ForestExpedition.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using NumericsVector = System.Numerics.Vector3;

namespace ForestExpedition.Player
{
    public enum BallisticSurface { Soil, Wood, Stone, Water, Flesh }

    public readonly struct BallisticHit
    {
        public readonly int ProjectileId;
        public readonly Vector3 Point, Normal, Direction;
        public readonly float Age, Speed, Damage;
        public readonly Collider Collider;
        public readonly BallisticSurface Surface;
        public float EnergyScale => Mathf.Clamp01(Speed * Speed / (BallisticProjectileSystem.RifleSpeed * BallisticProjectileSystem.RifleSpeed));
        public float Incidence => Mathf.Clamp01(Vector3.Dot(-Direction.normalized, Normal.normalized));

        public BallisticHit(int id, Vector3 point, Vector3 normal, Vector3 direction, float age, float speed,
            float damage, Collider collider, BallisticSurface surface)
        {
            ProjectileId = id; Point = point; Normal = normal; Direction = direction;
            Age = age; Speed = speed; Damage = damage; Collider = collider; Surface = surface;
        }
    }

    /// <summary>Bounded swept flight. Each physics segment is collision-tested before its position advances.</summary>
    public sealed class BallisticProjectileSystem : MonoBehaviour
    {
        public const int Capacity = 64;
        public const float RifleSpeed = 240;
        public const float RifleDamage = 65;
        public const float Gravity = 9.81f;
        public const float AirDrag = 0.11f;
        public const float MaximumTracerLength = 2.4f;
        public const int TraceHistoryCapacity = 6;
        public const int TracerLayer = 29;
        private const float Lifetime = 2.8f;
        private const float MaximumStep = 0.01f;

        private sealed class Projectile
        {
            public bool Active, Tracer;
            public int Id;
            public Vector3 Position, Previous, Velocity;
            public float Age, Damage, InitialSpeed;
            public BallisticAtmosphere Atmosphere;
            public LineRenderer Line;
            public readonly Vector3[] History = new Vector3[TraceHistoryCapacity];
            public int HistoryCount;
            public float TraceExpires;
        }

        private readonly Projectile[] projectiles = new Projectile[Capacity];
        private FirstPersonExplorer explorer;
        private BallisticImpactEffects effects;
        private Material tracerMaterial;
        private int cursor, sequence;
        private bool initialized;
        public int ActiveCount { get; private set; }
        public int ActiveTracers { get; private set; }
        public int TotalLaunched { get; private set; }
        public int TotalImpacts { get; private set; }
        public int TotalTracers { get; private set; }
        public int VisibleTracerCount { get; private set; }
        public event Action<BallisticHit> Hit;

        public static BallisticAtmosphere CurrentAtmosphere => new BallisticAtmosphere(ToNumerics(ForestWeather.WindVelocity),
            (float)ForestWeather.Conditions.AirTemperatureC, (float)ForestWeather.Conditions.RelativeHumidity);

        public void Initialize(FirstPersonExplorer player, BallisticImpactEffects impactEffects)
        {
            if (initialized) throw new InvalidOperationException("Projectile simulation is already initialized.");
            explorer = player;
            effects = impactEffects;
            tracerMaterial = new Material(Shader.Find("HDRP/Unlit")) { name = "Short projectile tracer" };
            tracerMaterial.SetColor("_UnlitColor", new Color(4.5f, 2.4f, 0.8f));
            for (var i = 0; i < Capacity; i++)
            {
                var node = new GameObject("Flight tracer " + i);
                node.transform.SetParent(transform, false);
                node.layer = TracerLayer; // World effects, independently observable in native diagnostics.
                var line = node.AddComponent<LineRenderer>();
                line.sharedMaterial = tracerMaterial;
                line.positionCount = 2;
                line.useWorldSpace = true;
                line.startWidth = 0.026f;
                line.endWidth = 0.003f;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                projectiles[i] = new Projectile { Line = line };
            }
            initialized = true;
        }

        public int Launch(Vector3 origin, Vector3 velocity, float damage, bool tracer)
        {
            if (!initialized || !Finite(origin) || !Finite(velocity) || velocity.sqrMagnitude < 0.01f
                || float.IsNaN(damage) || float.IsInfinity(damage) || damage < 0) return -1;
            var projectile = projectiles[cursor];
            cursor = (cursor + 1) % Capacity;
            Retire(projectile);
            projectile.Active = true;
            projectile.Id = ++sequence;
            projectile.Position = projectile.Previous = origin;
            projectile.Velocity = velocity;
            projectile.Age = 0;
            projectile.Damage = damage;
            projectile.InitialSpeed = velocity.magnitude;
            projectile.Atmosphere = CurrentAtmosphere.AtAltitude(origin.y);
            projectile.Tracer = tracer;
            projectile.HistoryCount = 1; projectile.History[0] = origin; projectile.TraceExpires = 0;
            ActiveCount++;
            TotalLaunched++;
            if (tracer) { ActiveTracers++; TotalTracers++; }
            return projectile.Id;
        }

        public bool TryGetState(int id, out Vector3 position, out Vector3 velocity, out float age)
        {
            foreach (var projectile in projectiles)
            {
                if (projectile == null || !projectile.Active || projectile.Id != id) continue;
                position = projectile.Position; velocity = projectile.Velocity; age = projectile.Age;
                return true;
            }
            position = velocity = Vector3.zero; age = 0;
            return false;
        }

        public bool TryGetAtmosphere(int id, out BallisticAtmosphere atmosphere)
        {
            foreach (Projectile projectile in projectiles)
                if (projectile != null && projectile.Active && projectile.Id == id)
                { atmosphere = projectile.Atmosphere; return true; }
            atmosphere = default; return false;
        }

        public void ResolveMuzzleObstruction(RaycastHit obstruction, Vector3 direction, float damage, BallisticSurface? surface = null)
        {
            if (!initialized) return;
            Publish(new BallisticHit(++sequence, obstruction.point, obstruction.normal, direction, 0, RifleSpeed,
                damage, obstruction.collider, surface ?? Classify(obstruction.collider)));
        }

        private void FixedUpdate()
        {
            if (!initialized) return;
            foreach (var projectile in projectiles)
            {
                if (!projectile.Active) continue;
                var remaining = Time.fixedDeltaTime;
                while (remaining > 0.00001f && projectile.Active)
                {
                    var step = Mathf.Min(MaximumStep, remaining);
                    Advance(projectile, step);
                    remaining -= step;
                }
            }
        }

        private void Advance(Projectile projectile, float seconds)
        {
            var from = projectile.Position;
            var position = ToNumerics(from);
            var velocity = ToNumerics(projectile.Velocity);
            projectile.Atmosphere.Advance(ref position, ref velocity, seconds, new NumericsVector(0, -Gravity, 0), AirDrag);
            var to = ToUnity(position);
            var displacement = to - from;
            var distance = displacement.magnitude;
            if (distance < 0.00001f) { Retire(projectile); return; }
            var direction = displacement / distance;
            var physical = Physics.Raycast(from, direction, out var contact, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var waterDistance = float.PositiveInfinity;
            var waterPoint = Vector3.zero;
            if (explorer.IsWaterAtPosition != null && Mathf.Abs(direction.y) > 0.00001f)
            {
                var crossing = (explorer.WaterSurfaceLevel - from.y) / direction.y;
                if (crossing > 0.0001f && crossing <= distance)
                {
                    var point = from + direction * crossing;
                    if (explorer.IsWaterAtPosition(point)) { waterDistance = crossing; waterPoint = point; }
                }
            }
            if (physical || waterDistance <= distance)
            {
                var water = waterDistance < (physical ? contact.distance : float.PositiveInfinity);
                var fraction = (water ? waterDistance : contact.distance) / distance;
                var impactSpeed = Vector3.Lerp(projectile.Velocity, ToUnity(velocity), fraction).magnitude;
                var retainedSpeed = impactSpeed / projectile.InitialSpeed;
                var damage = projectile.Damage * Mathf.Clamp01(retainedSpeed * retainedSpeed);
                var hit = new BallisticHit(projectile.Id, water ? waterPoint : contact.point,
                    water ? Vector3.up : contact.normal, direction, projectile.Age + seconds * fraction,
                    impactSpeed, damage, water ? null : contact.collider, water ? BallisticSurface.Water : Classify(contact.collider));
                projectile.Position = hit.Point;
                RecordPosition(projectile, hit.Point);
                Retire(projectile);
                if (projectile.Tracer) projectile.TraceExpires = Time.time + .055f;
                Publish(hit);
                return;
            }
            projectile.Previous = from;
            projectile.Position = to;
            RecordPosition(projectile, to);
            projectile.Velocity = ToUnity(velocity);
            projectile.Age += seconds;
            if (projectile.Age >= Lifetime) Retire(projectile);
        }

        private void Publish(BallisticHit hit)
        {
            TotalImpacts++;
            if (hit.Collider != null)
            {
                hit.Collider.GetComponentInParent<LivingEntity>()?.ApplyDamage(hit.Damage, hit.Point, hit.Direction);
                var body = hit.Collider.attachedRigidbody;
                if (body != null && !body.isKinematic)
                {
                    float transfer = hit.Surface == BallisticSurface.Flesh ? 0.45f : hit.Surface == BallisticSurface.Wood ? 0.65f : 0.8f;
                    float impulse = 7 * hit.EnergyScale * transfer * Mathf.Lerp(0.3f, 1, hit.Incidence);
                    body.AddForceAtPosition(hit.Direction * impulse, hit.Point, ForceMode.Impulse);
                }
            }
            effects?.Play(hit);
            explorer.ReportBallisticImpact(hit.Point, hit.Normal);
            Hit?.Invoke(hit);
        }

        private void LateUpdate()
        {
            if (!initialized) return;
            VisibleTracerCount = 0;
            foreach (var projectile in projectiles)
            {
                var visible = projectile.Tracer && projectile.HistoryCount > 1
                    && (projectile.Active || Time.time < projectile.TraceExpires);
                projectile.Line.enabled = visible;
                if (!visible) continue;
                VisibleTracerCount++;
                float remaining = MaximumTracerLength;
                projectile.Line.positionCount = projectile.HistoryCount;
                projectile.Line.SetPosition(0, projectile.History[0]);
                for (int i = 1; i < projectile.HistoryCount; i++)
                {
                    Vector3 from = projectile.History[i - 1], to = projectile.History[i];
                    float length = Vector3.Distance(from, to);
                    if (length >= remaining)
                    {
                        projectile.Line.SetPosition(i, Vector3.Lerp(from, to, remaining / Mathf.Max(length, .00001f)));
                        projectile.Line.positionCount = i + 1; break;
                    }
                    projectile.Line.SetPosition(i, to); remaining -= length;
                }
            }
        }

        private static void RecordPosition(Projectile projectile, Vector3 point)
        {
            int count = Mathf.Min(projectile.HistoryCount, TraceHistoryCapacity - 1);
            Array.Copy(projectile.History, 0, projectile.History, 1, count);
            projectile.History[0] = point; projectile.HistoryCount = count + 1;
        }

        public void ShiftOrigin(Vector3 shift)
        {
            foreach (var projectile in projectiles)
            {
                if (projectile == null || (!projectile.Active && Time.time >= projectile.TraceExpires)) continue;
                projectile.Position -= shift;
                projectile.Previous -= shift;
                for (int i = 0; i < projectile.HistoryCount; i++) projectile.History[i] -= shift;
            }
        }

        public void Clear()
        {
            foreach (var projectile in projectiles) if (projectile != null)
            { Retire(projectile); projectile.TraceExpires = 0; projectile.Line.enabled = false; }
            VisibleTracerCount = 0;
        }

        private void Retire(Projectile projectile)
        {
            projectile.TraceExpires = 0;
            if (!projectile.Active) return;
            projectile.Active = false;
            projectile.Line.enabled = false;
            ActiveCount--;
            if (projectile.Tracer) ActiveTracers--;
        }

        public static BallisticSurface Classify(Collider collider)
        {
            if (collider == null) return BallisticSurface.Soil;
            if (collider.GetComponentInParent<WildlifeActor>() != null) return BallisticSurface.Flesh;
            if (collider.GetComponentInParent<TreeResponse>() != null) return BallisticSurface.Wood;
            if (collider is TerrainCollider) return BallisticSurface.Soil;
            for (var node = collider.transform; node != null; node = node.parent)
            {
                var name = node.name.ToLowerInvariant();
                if (name.Contains("rock") || name.Contains("stone")) return BallisticSurface.Stone;
                if (name.Contains("tree") || name.Contains("log") || name.Contains("branch") || name.Contains("trunk")) return BallisticSurface.Wood;
            }
            return BallisticSurface.Soil;
        }

        private static NumericsVector ToNumerics(Vector3 v) => new NumericsVector(v.x, v.y, v.z);
        private static Vector3 ToUnity(NumericsVector v) => new Vector3(v.X, v.Y, v.Z);
        private static bool Finite(Vector3 v) => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z)
            && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);

        private void OnDestroy()
        {
            if (tracerMaterial != null) Destroy(tracerMaterial);
        }
    }
}

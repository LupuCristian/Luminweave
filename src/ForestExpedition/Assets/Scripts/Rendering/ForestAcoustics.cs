using System;
using UnityEngine;

namespace ForestExpedition.Rendering
{
    /// <summary>Bounded listener-path sampling shared by world emitters; no scene scans or per-frame allocations.</summary>
    [DefaultExecutionOrder(150)]
    public sealed class ForestAcoustics : MonoBehaviour
    {
        public const int EmitterCapacity = 96;
        public const int MaximumRaycastsPerFrame = 9;
        public const float SoundSpeed = 343;
        public const int ReflectionRequestCapacity = 4, ReflectionRaysPerRequest = 3;
        public const float MaximumReflectionDistance = 220;
        private sealed class ReflectionRequest
        {
            public UnityEngine.Object Owner;
            public Vector3 Source, Right;
            public double EmittedAt;
            public Action<AcousticReflection, AcousticReflection> Receiver;
        }
        private readonly ReflectionRequest[] reflectionRequests = new ReflectionRequest[ReflectionRequestCapacity];
        private readonly AcousticEmitter[] emitters = new AcousticEmitter[EmitterCapacity];
        private readonly RaycastHit[] contacts = new RaycastHit[16];
        private readonly Collider[] classifiedSurfaces = new Collider[64];
        private readonly float[] surfaceObstruction = new float[64];
        private Transform listener;
        private int cursor, surfaceCursor;
        public static ForestAcoustics Current { get; private set; }
        public int RegisteredEmitters { get; private set; }
        public int RaycastsLastFrame { get; private set; }
        public int PeakRaycastsPerFrame { get; private set; }
        public int RegistryOverflows { get; private set; }
        public int TotalPathSamples { get; private set; }
        public int TotalReflectionProbes { get; private set; }
        public int ReflectionQueueOverflows { get; private set; }
        public int SaturatedReflectionProbes { get; private set; }
        public Transform Listener => listener;
        public event Action<float> SuddenSoundHeard;

        public void Initialize(Transform observer)
        {
            if (Current != null && Current != this) throw new InvalidOperationException("Only one acoustic listener is supported.");
            listener = observer != null ? observer : throw new ArgumentNullException(nameof(observer));
            for (int i = 0; i < reflectionRequests.Length; i++) reflectionRequests[i] = new ReflectionRequest();
            Current = this;
        }

        public bool RequestReflection(UnityEngine.Object owner, Vector3 source, Vector3 right, double emittedAt,
            Action<AcousticReflection, AcousticReflection> receiver)
        {
            if (owner == null || receiver == null || listener == null) return false;
            ReflectionRequest available = null;
            foreach (ReflectionRequest request in reflectionRequests)
            {
                if (request.Owner == owner) { available = request; break; }
                if (request.Owner == null && available == null) available = request;
            }
            if (available == null) { ReflectionQueueOverflows++; return false; }
            available.Owner = owner; available.Source = source; available.Right = right;
            available.EmittedAt = emittedAt; available.Receiver = receiver;
            return true;
        }

        public void CancelReflection(UnityEngine.Object owner)
        {
            foreach (ReflectionRequest request in reflectionRequests)
                if (request != null && request.Owner == owner) { request.Owner = null; request.Receiver = null; }
        }

        public void ShiftReflectionRequest(UnityEngine.Object owner, Vector3 shift)
        {
            foreach (ReflectionRequest request in reflectionRequests)
                if (request != null && request.Owner == owner) request.Source -= shift;
        }

        public bool Register(AcousticEmitter emitter)
        {
            foreach (AcousticEmitter item in emitters) if (item == emitter) return true;
            for (int i = 0; i < emitters.Length; i++)
            {
                if (emitters[i] != null) continue;
                emitters[i] = emitter; RegisteredEmitters++; return true;
            }
            RegistryOverflows++; return false;
        }

        public void Unregister(AcousticEmitter emitter)
        {
            for (int i = 0; i < emitters.Length; i++)
            {
                if (emitters[i] != emitter) continue;
                emitters[i] = null; RegisteredEmitters--; return;
            }
        }

        public float DistanceTo(Vector3 point) => listener != null ? Vector3.Distance(listener.position, point) : 0;

        internal void ReportSuddenArrival(float audibleGain) { SuddenSoundHeard?.Invoke(Mathf.Clamp01(audibleGain)); }

        private void LateUpdate()
        {
            if (listener == null) return;
            RaycastsLastFrame = 0;
            SampleReflections();
            float now = Time.unscaledTime;
            for (int scanned = 0; scanned < emitters.Length; scanned++)
            {
                AcousticEmitter emitter = emitters[cursor]; cursor = (cursor + 1) % emitters.Length;
                if (emitter == null || !emitter.isActiveAndEnabled || !emitter.HasSignal || now < emitter.NextProbe) continue;
                if (RaycastsLastFrame + 3 > MaximumRaycastsPerFrame) break;
                Vector3 point = emitter.transform.position;
                float distance = DistanceTo(point), occlusion = 0;
                if (distance > .3f && distance < emitter.Source.maxDistance * 1.2f)
                {
                    Vector3 side = listener.right * .20f;
                    occlusion = (Blocked(listener.position, point, emitter.IgnoredRoot)
                        + Blocked(listener.position + side, point, emitter.IgnoredRoot)
                        + Blocked(listener.position - side, point, emitter.IgnoredRoot)) / 3;
                }
                emitter.SetPath(occlusion, distance);
                emitter.NextProbe = now + .16f;
                TotalPathSamples++;
            }
            PeakRaycastsPerFrame = Mathf.Max(PeakRaycastsPerFrame, RaycastsLastFrame);
            foreach (AcousticEmitter emitter in emitters)
                if (emitter != null && emitter.isActiveAndEnabled) emitter.ApplyPath(Time.unscaledDeltaTime);
        }

        private void SampleReflections()
        {
            foreach (ReflectionRequest request in reflectionRequests)
            {
                if (request.Owner == null || request.Receiver == null) { request.Receiver = null; continue; }
                if (RaycastsLastFrame + ReflectionRaysPerRequest > MaximumRaycastsPerFrame) break;
                Vector3 right = Vector3.ProjectOnPlane(request.Right, Vector3.up).normalized;
                if (right.sqrMagnitude < .1f) right = Vector3.right;
                Vector3 forward = Vector3.Cross(right, Vector3.up);
                AcousticReflection first = default, second = default;
                for (int ray = 0; ray < ReflectionRaysPerRequest; ray++)
                {
                    Vector3 direction = (ray == 0 ? right : ray == 1 ? -right : forward) + Vector3.up * .035f;
                    AcousticReflection candidate = ProbeReflection(request.Source, direction.normalized, request.EmittedAt);
                    if (!candidate.Valid) continue;
                    if (!first.Valid || candidate.Strength > first.Strength) { second = first; first = candidate; }
                    else if (!second.Valid || candidate.Strength > second.Strength) second = candidate;
                }
                if (first.Valid && second.Valid && Vector3.SqrMagnitude(first.Point - second.Point) < 25) second = default;
                Action<AcousticReflection, AcousticReflection> callback = request.Receiver;
                request.Owner = null; request.Receiver = null;
                callback(first, second);
            }
        }

        private AcousticReflection ProbeReflection(Vector3 source, Vector3 direction, double emittedAt)
        {
            RaycastsLastFrame++; TotalReflectionProbes++;
            int count = Physics.RaycastNonAlloc(source, direction, contacts, MaximumReflectionDistance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            // NonAlloc results are unordered. A full buffer cannot prove the nearest
            // surface or its outgoing occlusion, so it produces no invented echo.
            if (count == contacts.Length) { SaturatedReflectionProbes++; return default; }
            int selected = -1; float nearest = MaximumReflectionDistance;
            for (int i = 0; i < count; i++)
            {
                RaycastHit contact = contacts[i]; Collider surface = contact.collider;
                if (surface == null || contact.distance < 12 || contact.distance >= nearest) continue;
                if (!(surface is TerrainCollider))
                {
                    Vector3 size = surface.bounds.size;
                    float middle = size.x + size.y + size.z - Mathf.Max(size.x, size.y, size.z) - Mathf.Min(size.x, size.y, size.z);
                    if (middle < 2 || SurfaceObstruction(surface) < .8f) continue;
                }
                if (Vector3.Dot(-direction, contact.normal) < .12f) continue;
                selected = i; nearest = contact.distance;
            }
            if (selected < 0) return default;
            RaycastHit hit = contacts[selected];
            float obstruction = 0;
            for (int i = 0; i < count; i++)
                if (contacts[i].collider != hit.collider && contacts[i].distance < nearest)
                    obstruction = Mathf.Max(obstruction, SurfaceObstruction(contacts[i].collider));
            bool soil = hit.collider is TerrainCollider;
            float incidence = Mathf.Clamp01(Vector3.Dot(-direction, hit.normal));
            float strength = (soil ? .66f : 1) * Mathf.Lerp(.4f, 1, incidence)
                * Mathf.Lerp(1, .30f, obstruction) / (1 + nearest / 130);
            return new AcousticReflection(hit.collider, source, hit.point + hit.normal * .07f, hit.normal,
                nearest, strength, soil ? 3900 : 6900, emittedAt);
        }

        private float Blocked(Vector3 origin, Vector3 destination, Transform ignored)
        {
            Vector3 offset = destination - origin; float distance = offset.magnitude;
            if (distance < .3f) return 0;
            Vector3 direction = offset / distance;
            RaycastsLastFrame++;
            int count = Physics.RaycastNonAlloc(origin + direction * .06f, direction, contacts, distance - .18f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float obstruction = 0;
            for (int i = 0; i < count; i++)
            {
                Collider collider = contacts[i].collider;
                if (collider == null || (ignored != null && collider.transform.IsChildOf(ignored))) continue;
                obstruction = Mathf.Max(obstruction, SurfaceObstruction(collider));
            }
            return obstruction;
        }

        private float SurfaceObstruction(Collider collider)
        {
            if (collider is TerrainCollider) return 1;
            for (int i = 0; i < classifiedSurfaces.Length; i++)
                if (ReferenceEquals(classifiedSurfaces[i], collider)) return surfaceObstruction[i];
            float strength = .94f;
            if (collider.GetComponentInParent<World.TreeResponse>() != null) strength = .62f;
            else
            {
                // Object.name crosses the native boundary and creates a managed string.
                // Read it once per cached surface rather than on every sound-path ray.
                string surfaceName = collider.name;
                if (surfaceName.StartsWith("Camp ", StringComparison.Ordinal)
                    || surfaceName == "Tent pitched roof collider") strength = .30f;
            }
            classifiedSurfaces[surfaceCursor] = collider; surfaceObstruction[surfaceCursor] = strength;
            surfaceCursor = (surfaceCursor + 1) % classifiedSurfaces.Length;
            return strength;
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
            foreach (AcousticEmitter emitter in emitters) if (emitter != null) emitter.ClearPath();
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using ForestExpedition.Player;
using ForestExpedition.Rendering;
using ForestExpedition.World;
using UnityEngine;

namespace ForestExpedition.Diagnostics
{
    [Serializable]
    internal sealed class ReflectionSmokeResult
    {
        public bool passed, openSpaceQuiet, physicalSurfaces, delayedSurfaceReturns, occludedReturn,
            cancelledArrival, queuedRebase, scheduledRebase, cyclingPauseCancelled, cyclingHolsterCancelled;
        public int reflectionCount, outboundProbes, originShifts;
        public float nearPathMetres, farPathMetres, nearExpectedDelay, farExpectedDelay,
            nearHeardSeconds, farHeardSeconds, openReturnRms, blockedReturnRms, maximumRebaseError;
        public Vector3 nearPoint, farPoint;
    }

    /// <summary>Real production rifle reflections measured at their post-filter voices against physical fixtures.</summary>
    internal sealed class ReflectionSmokeChecks : IDisposable
    {
        public readonly ReflectionSmokeResult Result = new ReflectionSmokeResult();
        private readonly ForestWorld world;
        private readonly FirstPersonExplorer explorer;
        private readonly Camera view;
        private readonly ForestAcoustics acoustics;
        private readonly RifleAudio sound;
        private readonly AcousticEmitter[] tails;
        private readonly List<GameObject> fixtures = new List<GameObject>();
        private readonly List<AcousticOutputProbe> probes = new List<AcousticOutputProbe>();
        private readonly bool initiallyPaused, initiallyRifle;
        private readonly Vector3 initial;
        private readonly double initialWorldX, initialWorldZ;
        private bool disposed;

        public ReflectionSmokeChecks(ForestWorld forest, FirstPersonExplorer player, Camera camera, ForestAcoustics service)
        {
            world = forest; explorer = player; view = camera; acoustics = service; sound = player.Rifle.Sound;
            tails = sound.GetComponentsInChildren<AcousticEmitter>();
            initial = player.transform.position; initialWorldX = initial.x + world.OriginX; initialWorldZ = initial.z + world.OriginZ;
            initiallyPaused = player.IsPaused; initiallyRifle = player.RifleSelected;
            world.OriginShifted += ShiftFixtures;
        }

        public IEnumerator Run()
        {
            explorer.SetPaused(true); explorer.SelectWeapon(true);
            explorer.Teleport(explorer.transform.position + Vector3.up * 300);
            yield return null;
            Vector3 origin = view.transform.position;
            Vector3 right = Vector3.ProjectOnPlane(view.transform.right, Vector3.up).normalized;
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            int initialProbes = acoustics.TotalReflectionProbes;
            BeginTailProbes(); sound.PlayShot(origin, right);
            float until = Time.realtimeSinceStartup + .45f;
            while (Time.realtimeSinceStartup < until) yield return null;
            FinishProbes();
            Result.openSpaceQuiet = sound.LastReflectionCount == 0 && !AnyHeard();

            BoxCollider nearWall = Wall("Reflection stone near wall", origin + right * 40, right, new Vector3(16, 16, .5f));
            BoxCollider farWall = Wall("Reflection stone far wall", origin - right * 85, right, new Vector3(16, 16, .5f));
            Physics.SyncTransforms();
            BeginTailProbes(); sound.PlayShot(origin, right);
            until = Time.realtimeSinceStartup + 1.35f;
            while (Time.realtimeSinceStartup < until) yield return null;
            FinishProbes();
            AcousticReflection near = sound.PrimaryReflection, far = sound.SecondaryReflection;
            Result.reflectionCount = sound.LastReflectionCount;
            Result.nearPoint = near.Point; Result.farPoint = far.Point;
            Result.nearPathMetres = near.OutboundDistance + Vector3.Distance(near.Point, origin);
            Result.farPathMetres = far.OutboundDistance + Vector3.Distance(far.Point, origin);
            Result.nearExpectedDelay = near.TravelSeconds(origin); Result.farExpectedDelay = far.TravelSeconds(origin);
            Result.physicalSurfaces = near.Surface == nearWall && far.Surface == farWall && Result.reflectionCount == 2;
            int nearIndex = VoiceAt(near.Point), farIndex = VoiceAt(far.Point);
            Result.nearHeardSeconds = nearIndex >= 0 ? probes[nearIndex].FirstSignalSeconds : -1;
            Result.farHeardSeconds = farIndex >= 0 ? probes[farIndex].FirstSignalSeconds : -1;
            Result.openReturnRms = nearIndex >= 0 ? probes[nearIndex].Rms : 0;
            AudioSettings.GetDSPBufferSize(out int buffer, out _);
            float tolerance = buffer * 2f / AudioSettings.outputSampleRate + .085f;
            Result.delayedSurfaceReturns = Result.nearHeardSeconds > .15f && Result.farHeardSeconds > Result.nearHeardSeconds + .13f
                && Mathf.Abs(Result.nearHeardSeconds - Result.nearExpectedDelay) < tolerance
                && Mathf.Abs(Result.farHeardSeconds - Result.farExpectedDelay) < tolerance;

            // Keep the outgoing ray clear: put the listener five metres behind the
            // source, then place a narrow screen only across the return segment.
            Vector3 listenerOffset = -forward * 5;
            explorer.Teleport(explorer.transform.position + listenerOffset);
            BoxCollider screen = Wall("Reflection return path screen", origin + listenerOffset * .5f + right * 20,
                right, new Vector3(1.2f, 12, .4f));
            Physics.SyncTransforms();
            BeginTailProbes(); sound.PlayShot(origin, right);
            until = Time.realtimeSinceStartup + 1.35f;
            while (Time.realtimeSinceStartup < until) yield return null;
            FinishProbes();
            nearIndex = VoiceAt(sound.PrimaryReflection.Point);
            Result.blockedReturnRms = nearIndex >= 0 ? probes[nearIndex].Rms : 0;
            Result.occludedReturn = sound.PrimaryReflection.Surface == nearWall && nearIndex >= 0
                && probes[nearIndex].HeardSignal && Result.blockedReturnRms < Result.openReturnRms * .75f
                && tails[nearIndex].Occlusion > .7f;
            screen.enabled = false; explorer.Teleport(explorer.transform.position - listenerOffset); Physics.SyncTransforms();

            BeginTailProbes(); sound.PlayShot(view.transform.position, right);
            until = Time.realtimeSinceStartup + .15f;
            while (sound.ReflectionPending && Time.realtimeSinceStartup < until) yield return null;
            sound.CancelEnvironmentalReflections();
            until = Time.realtimeSinceStartup + .7f;
            while (Time.realtimeSinceStartup < until) yield return null;
            FinishProbes(); Result.cancelledArrival = !AnyHeard();

            // Queue a real request just before the normal world's rebase trigger.
            // Move the fixtures with this deliberate diagnostic relocation; the
            // subsequent origin shift itself must preserve their absolute positions.
            Vector3 relocation = Vector3.right * 1100;
            foreach (GameObject fixture in fixtures) if (fixture != null) fixture.transform.position += relocation;
            Vector3 movedPlayer = explorer.transform.position + relocation;
            world.EnsureAt(movedPlayer); explorer.Teleport(movedPlayer); Physics.SyncTransforms();
            Vector3 beforeSource = view.transform.position;
            double sourceX = beforeSource.x + world.OriginX, sourceZ = beforeSource.z + world.OriginZ;
            int shiftsBefore = Result.originShifts;
            BeginTailProbes(); sound.PlayShot(beforeSource, right);
            until = Time.realtimeSinceStartup + .15f;
            while ((Result.originShifts == shiftsBefore || sound.ReflectionPending) && Time.realtimeSinceStartup < until) yield return null;
            near = sound.PrimaryReflection;
            Result.maximumRebaseError = new Vector2((float)(near.Source.x + world.OriginX - sourceX),
                (float)(near.Source.z + world.OriginZ - sourceZ)).magnitude;
            Result.queuedRebase = Result.originShifts > shiftsBefore && near.Surface == nearWall && Result.maximumRebaseError < .035f;
            nearIndex = VoiceAt(near.Point);
            if (nearIndex >= 0)
            {
                AcousticEmitter emitter = tails[nearIndex];
                double absoluteX = emitter.transform.position.x + world.OriginX;
                double absoluteZ = emitter.transform.position.z + world.OriginZ;
                double scheduled = emitter.LastScheduledTime;
                shiftsBefore = Result.originShifts;
                movedPlayer = explorer.transform.position + Vector3.right * 1100;
                world.EnsureAt(movedPlayer); explorer.Teleport(movedPlayer);
                until = Time.realtimeSinceStartup + .15f;
                while (Result.originShifts == shiftsBefore && Time.realtimeSinceStartup < until) yield return null;
                float positionError = new Vector2((float)(emitter.transform.position.x + world.OriginX - absoluteX),
                    (float)(emitter.transform.position.z + world.OriginZ - absoluteZ)).magnitude;
                Result.maximumRebaseError = Mathf.Max(Result.maximumRebaseError, positionError);
                Result.scheduledRebase = Result.originShifts > shiftsBefore && positionError < .035f
                    && Math.Abs(emitter.LastScheduledTime - scheduled) < .00001;
            }
            sound.CancelEnvironmentalReflections(); FinishProbes();
            Result.outboundProbes = acoustics.TotalReflectionProbes - initialProbes;

            BeginCycleProbes(); explorer.SetPaused(false);
            sound.PlayShot(view.transform.position, right); explorer.SetPaused(true); sound.CancelEnvironmentalReflections();
            until = Time.realtimeSinceStartup + .2f; while (Time.realtimeSinceStartup < until) yield return null;
            FinishProbes(); Result.cyclingPauseCancelled = !AnyHeard() && sound.ActiveCyclingVoices == 0;
            BeginCycleProbes(); sound.PlayShot(view.transform.position, right); explorer.SelectWeapon(false); sound.CancelEnvironmentalReflections();
            until = Time.realtimeSinceStartup + .2f; while (Time.realtimeSinceStartup < until) yield return null;
            FinishProbes(); Result.cyclingHolsterCancelled = !AnyHeard() && sound.ActiveCyclingVoices == 0;

            Result.passed = Result.openSpaceQuiet && Result.physicalSurfaces && Result.delayedSurfaceReturns
                && Result.occludedReturn && Result.cancelledArrival && Result.queuedRebase && Result.scheduledRebase
                && Result.cyclingPauseCancelled && Result.cyclingHolsterCancelled
                && Result.outboundProbes == 5 * ForestAcoustics.ReflectionRaysPerRequest;
        }

        private BoxCollider Wall(string name, Vector3 position, Vector3 normal, Vector3 size)
        {
            var node = new GameObject(name); fixtures.Add(node);
            node.transform.SetPositionAndRotation(position, Quaternion.LookRotation(normal));
            var shape = node.AddComponent<BoxCollider>(); shape.size = size; return shape;
        }

        private void BeginTailProbes()
        {
            sound.CancelEnvironmentalReflections(); ClearProbes();
            foreach (AcousticEmitter emitter in tails)
            { var probe = emitter.gameObject.AddComponent<AcousticOutputProbe>(); probes.Add(probe); probe.Begin(); }
        }

        private void BeginCycleProbes()
        {
            sound.CancelCycling(); ClearProbes();
            foreach (AudioSource source in sound.GetComponentsInChildren<AudioSource>())
                if (source.name.StartsWith("Recorded receiver cycle", StringComparison.Ordinal))
                { var probe = source.gameObject.AddComponent<AcousticOutputProbe>(); probes.Add(probe); probe.Begin(); }
            if (probes.Count != 2) throw new InvalidOperationException("The two real receiver-cycle voices were not found.");
        }

        private int VoiceAt(Vector3 point)
        {
            for (int i = 0; i < tails.Length; i++)
                if (Vector3.Distance(tails[i].transform.position, point) < .03f
                    && tails[i].LastScheduledTime >= sound.PrimaryReflection.EmittedAt) return i;
            return -1;
        }

        private bool AnyHeard() { foreach (AcousticOutputProbe probe in probes) if (probe.HeardSignal) return true; return false; }
        private void FinishProbes() { foreach (AcousticOutputProbe probe in probes) probe.Finish(); }
        private void ClearProbes()
        {
            foreach (AcousticOutputProbe probe in probes) if (probe != null) UnityEngine.Object.Destroy(probe);
            probes.Clear();
        }

        private void ShiftFixtures(Vector3 shift)
        {
            Result.originShifts++;
            foreach (GameObject fixture in fixtures) if (fixture != null) fixture.transform.position -= shift;
        }

        public void Dispose()
        {
            if (disposed) return; disposed = true;
            if (world != null) world.OriginShifted -= ShiftFixtures;
            if (sound != null) { sound.CancelEnvironmentalReflections(); sound.CancelCycling(); }
            ClearProbes(); foreach (GameObject fixture in fixtures) if (fixture != null) UnityEngine.Object.Destroy(fixture);
            if (world != null && explorer != null)
            {
                Vector3 restore = new Vector3((float)(initialWorldX - world.OriginX), initial.y, (float)(initialWorldZ - world.OriginZ));
                world.EnsureAt(restore); explorer.Teleport(restore); explorer.SelectWeapon(initiallyRifle); explorer.SetPaused(initiallyPaused);
            }
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ForestExpedition.Player;
using ForestExpedition.UI;
using ForestExpedition.World;
using UnityEngine;
using NumericsVector = System.Numerics.Vector3;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Opt-in flight and impact checks against actual physics colliders, renderer pools and a world rebase.</summary>
    public sealed class BallisticSmokeTest : MonoBehaviour
    {
        [Serializable]
        private sealed class Report
        {
            public bool passed;
            public string error, utc, graphicsDevice;
            public float elapsedSeconds;
            public bool delayedHit, thinColliderHit, rearTargetProtected;
            public float flightSeconds, measuredDrop, damage;
            public bool stoneEffect, woodEffect, waterEffect;
            public bool muzzleObstruction;
            public int recordedWeaponClips, playedReports, playedHandlingCues;
            public float shotVoicePeak, shotVoiceRms, handlingVoicePeak, handlingVoiceRms;
            public bool recordedWeaponAudio;
            public bool carryReloadCancelled, holsterReloadCancelled, cancelledReloadStayedSilent;
            public bool pausedHandlingVoice, reloadResumedAfterPause;
            public int delayedHandlingCues, resumedReloadCues;
            public int visibleTracers, peakProjectiles;
            public float longestTracer;
            public bool boundedPool, clearedPool;
            public bool originChanged, projectileSurvivedRebase;
            public float rebasePositionError, rebaseVelocityError;
            public bool weatherFlightObserved, launchAtmosphereMatched, energyScaledEffects, energyScaledImpulse;
            public Vector3 launchWind;
            public float launchTemperatureC, launchRelativeHumidity, launchAirDensity, launchAltitude;
            public float weatherPositionError, observedWindDrift, weatherFlightDrop;
            public int slowFragments, fastFragments;
            public float slowMarkSize, fastMarkSize, slowBodySpeed, fastBodySpeed;
            public bool restoredPosition, restoredPause;
            public bool waterVisualHit, woodVisualHit, impactCapturesWritten;
            public string[] impactCaptures;
            public float waterVisualSpeed, woodVisualSpeed, waterCaptureAge, woodCaptureAge;
            public Vector3 waterVisualPoint, woodVisualPoint;
        }

        private readonly List<GameObject> witnesses = new List<GameObject>();
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Camera view;
        private BallisticProjectileSystem projectiles;
        private BallisticImpactEffects effects;
        private Report report;
        private BallisticHit lastHit;
        private int hitCount, rebaseProbe;
        private Vector3 probeStart, probeVelocity;
        private BallisticAtmosphere probeAtmosphere;
        private double probeOriginX, probeOriginZ;
        private string outputPath;
        private bool quit;
        private float lastHitTime;
        private IEnumerator activeVisualChecks;
        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--ballistic-test") >= 0;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player, Camera camera)
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "--ballistic-test");
            if (index < 0) return;
            if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("--ballistic-test requires a report path.");
            outputPath = Path.GetFullPath(args[index + 1]);
            quit = Array.IndexOf(args, "--ballistic-test-quit") >= 0;
            world = forest; explorer = player; view = camera;
            projectiles = explorer.Rifle.Projectiles;
            effects = explorer.Rifle.BallisticEffects;
            projectiles.Hit += OnHit;
            world.OriginShifted += OnShift;
            StartCoroutine(RunGuarded());
        }

        private IEnumerator RunGuarded()
        {
            var started = Time.realtimeSinceStartup;
            var initial = explorer.transform.position;
            var absoluteX = initial.x + world.OriginX;
            var absoluteZ = initial.z + world.OriginZ;
            var initialPause = explorer.IsPaused;
            var initialRifle = explorer.RifleSelected;
            var initialAmmo = explorer.Rifle.CaptureAmmoState();
            var initialYaw = explorer.transform.eulerAngles.y;
            var initialPitch = Mathf.DeltaAngle(0, view.transform.localEulerAngles.x);
            report = new Report { utc = DateTime.UtcNow.ToString("O"), graphicsDevice = SystemInfo.graphicsDeviceName };
            explorer.SetPaused(true);
            var checks = RunChecks();
            while (true)
            {
                bool advanced;
                try { advanced = checks.MoveNext(); }
                catch (Exception exception) { report.error = exception.ToString(); Debug.LogException(exception); break; }
                if (!advanced) break;
                yield return checks.Current;
            }
            (checks as IDisposable)?.Dispose();
            explorer.SetPaused(true);
            ExplorerInput.ClearDiagnosticInput();
            explorer.ReleaseCarried(false);
            projectiles.Clear();
            foreach (var witness in witnesses) if (witness != null) Destroy(witness);
            witnesses.Clear();
            var restored = new Vector3((float)(absoluteX - world.OriginX), initial.y, (float)(absoluteZ - world.OriginZ));
            world.EnsureAt(restored);
            explorer.Teleport(restored);
            explorer.SetViewAngles(initialYaw, initialPitch);
            explorer.SelectWeapon(initialRifle);
            explorer.Rifle.RestoreAmmoState(initialAmmo);
            yield return null;
            yield return null;
            activeVisualChecks = CaptureImpactVisuals();
            while (true)
            {
                bool advanced;
                try { advanced = activeVisualChecks.MoveNext(); }
                catch (Exception exception) { report.error = (report.error ?? string.Empty) + "\nVisuals: " + exception; break; }
                if (!advanced) break;
                yield return activeVisualChecks.Current;
            }
            (activeVisualChecks as IDisposable)?.Dispose(); activeVisualChecks = null;
            explorer.SetPaused(initialPause);
            report.restoredPosition = Math.Abs(explorer.transform.position.x + world.OriginX - absoluteX) < 0.03
                && Math.Abs(explorer.transform.position.z + world.OriginZ - absoluteZ) < 0.03
                && Mathf.Abs(explorer.transform.position.y - initial.y) < 0.03f;
            report.restoredPause = explorer.IsPaused == initialPause;
            report.elapsedSeconds = Time.realtimeSinceStartup - started;
            report.passed = string.IsNullOrEmpty(report.error) && report.delayedHit && report.thinColliderHit
                && report.rearTargetProtected && report.flightSeconds > 0.23f && report.flightSeconds < 0.29f
                && report.measuredDrop > 0.28f && report.measuredDrop < 0.55f && report.damage > 60 && report.damage <= 65
                && report.stoneEffect && report.woodEffect && report.waterEffect && report.muzzleObstruction && report.recordedWeaponAudio
                && report.carryReloadCancelled && report.holsterReloadCancelled && report.cancelledReloadStayedSilent
                && report.pausedHandlingVoice && report.reloadResumedAfterPause
                && report.visibleTracers == 2 && report.longestTracer <= BallisticProjectileSystem.MaximumTracerLength + .02f
                && report.boundedPool && report.clearedPool && report.originChanged && report.projectileSurvivedRebase
                && report.weatherFlightObserved && report.launchAtmosphereMatched && report.energyScaledEffects && report.energyScaledImpulse
                && report.waterVisualHit && report.woodVisualHit && report.impactCapturesWritten
                && report.restoredPosition && report.restoredPause;
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            File.WriteAllText(outputPath, JsonUtility.ToJson(report, true));
            Debug.Log("FOREST_BALLISTICS completed passed=" + report.passed + " report=" + outputPath);
            if (quit) Application.Quit(report.passed ? 0 : 1);
            enabled = false;
        }

        private IEnumerator RunChecks()
        {
            var deadline = Time.realtimeSinceStartup + 30;
            while ((!world.IsReady || world.PendingChunks > 0) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!world.IsReady) throw new InvalidOperationException("Ballistic world did not become ready.");
            var launch = explorer.transform.position + Vector3.up * 75;
            var stone = CreateWitness("Ballistic stone witness", launch + Vector3.forward * 60, new Vector3(8, 8, 0.003f));
            var frontLife = stone.gameObject.AddComponent<LivingEntity>(); frontLife.Initialize("Stone witness", 500);
            var rear = CreateWitness("Protected rear witness", launch + Vector3.forward * 62, new Vector3(8, 8, 0.03f));
            var rearLife = rear.gameObject.AddComponent<LivingEntity>(); rearLife.Initialize("Rear witness", 500);
            Physics.SyncTransforms();
            var stoneEffectsBefore = effects.ImpactsFor(BallisticSurface.Stone);
            hitCount = 0;
            var id = projectiles.Launch(launch, Vector3.forward * BallisticProjectileSystem.RifleSpeed, 65, false);
            report.delayedHit = frontLife.Health == 500 && projectiles.TryGetState(id, out _, out _, out _);
            deadline = Time.realtimeSinceStartup + 3;
            while ((hitCount == 0 || lastHit.ProjectileId != id) && Time.realtimeSinceStartup < deadline) yield return null;
            report.thinColliderHit = lastHit.ProjectileId == id && lastHit.Collider == stone;
            report.flightSeconds = lastHit.Age;
            report.measuredDrop = launch.y - lastHit.Point.y;
            report.damage = 500 - frontLife.Health;
            report.rearTargetProtected = rearLife.Health == 500;
            report.stoneEffect = effects.ImpactsFor(BallisticSurface.Stone) == stoneEffectsBefore + 1;
            Debug.Log("FOREST_BALLISTICS flight=" + report.flightSeconds + " drop=" + report.measuredDrop + " thin=" + report.thinColliderHit);

            var woodOrigin = launch + Vector3.right * 12;
            var wood = CreateWitness("Ballistic wood log witness", woodOrigin + Vector3.forward * 4, new Vector3(1, 1, 0.12f));
            Physics.SyncTransforms();
            var woodEffectsBefore = effects.ImpactsFor(BallisticSurface.Wood);
            id = projectiles.Launch(woodOrigin, Vector3.forward * 100, 65, false);
            deadline = Time.realtimeSinceStartup + 2;
            while (projectiles.TryGetState(id, out _, out _, out _) && Time.realtimeSinceStartup < deadline) yield return null;
            report.woodEffect = lastHit.ProjectileId == id && lastHit.Collider == wood
                && effects.ImpactsFor(BallisticSurface.Wood) == woodEffectsBefore + 1;

            var riverZ = explorer.transform.position.z + world.OriginZ;
            var waterPoint = new Vector3((float)(world.Sampler.RiverCenter(riverZ) - world.OriginX), 0, explorer.transform.position.z);
            world.EnsureAt(waterPoint);
            var waterEffectsBefore = effects.ImpactsFor(BallisticSurface.Water);
            id = projectiles.Launch(waterPoint + Vector3.up * 3, Vector3.down * 80, 65, false);
            deadline = Time.realtimeSinceStartup + 2;
            while (projectiles.TryGetState(id, out _, out _, out _) && Time.realtimeSinceStartup < deadline) yield return null;
            report.waterEffect = lastHit.ProjectileId == id && lastHit.Surface == BallisticSurface.Water
                && Mathf.Abs(lastHit.Point.y) < 0.01f && effects.ImpactsFor(BallisticSurface.Water) == waterEffectsBefore + 1;

            var weatherChecks = CheckWeatherFlight(launch);
            while (weatherChecks.MoveNext()) yield return weatherChecks.Current;
            var energyChecks = CheckImpactEnergy(launch);
            while (energyChecks.MoveNext()) yield return energyChecks.Current;

            explorer.SelectWeapon(true);
            var barrelPath = explorer.Rifle.MuzzlePosition - view.transform.position;
            var blocked = CreateWitness("Muzzle wood obstruction", view.transform.position + barrelPath * 0.56f, Vector3.one * 0.14f);
            Physics.SyncTransforms();
            hitCount = 0;
            explorer.SetPaused(false);
            var fired = explorer.Rifle.TryFire();
            report.muzzleObstruction = fired && hitCount == 1 && lastHit.Collider == blocked && lastHit.Age == 0;
            explorer.SetPaused(true);
            blocked.enabled = false;
            projectiles.Clear();

            // Listen to the actual rifle voices, not the ambient listener mix. Let the real controller
            // advance reload cues so this also catches silent or missing mechanical recording imports.
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            explorer.SetPaused(false);
            var reloading = explorer.Rifle.BeginReload();
            deadline = Time.realtimeSinceStartup + 3;
            while (explorer.Rifle.IsReloading && Time.realtimeSinceStartup < deadline) yield return null;
            deadline = Time.realtimeSinceStartup + 0.3f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            explorer.SetPaused(true);
            ExplorerInput.ClearDiagnosticInput();
            var sound = explorer.Rifle.Sound;
            report.recordedWeaponClips = sound.RecordedClipCount;
            report.playedReports = sound.PlayedReports;
            report.playedHandlingCues = sound.PlayedHandlingCues;
            report.shotVoicePeak = sound.ShotPeak; report.shotVoiceRms = sound.ShotRms;
            report.handlingVoicePeak = sound.HandlingPeak; report.handlingVoiceRms = sound.HandlingRms;
            report.recordedWeaponAudio = reloading && sound.RecordedClipCount == RifleAudio.ExpectedRecordedClipCount && sound.PlayedReports > 0
                && sound.PlayedHandlingCues >= 4 && sound.ShotPeak > 0.01f && sound.ShotPeak <= 1
                && sound.ShotRms > 0.001f && sound.HandlingPeak > 0.01f && sound.HandlingPeak <= 1
                && sound.HandlingRms > 0.001f;

            var transitions = RunTransitionChecks();
            while (transitions.MoveNext()) yield return transitions.Current;

            for (var i = 0; i < 8; i++) projectiles.Launch(launch + Vector3.up * 15 + Vector3.right * i,
                Vector3.up * 80, 0, i % 4 == 3);
            deadline = Time.realtimeSinceStartup + 0.1f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            foreach (var line in projectiles.GetComponentsInChildren<LineRenderer>())
            {
                if (!line.enabled) continue;
                report.visibleTracers++;
                float length = 0;
                for (int point = 1; point < line.positionCount; point++)
                    length += Vector3.Distance(line.GetPosition(point - 1), line.GetPosition(point));
                report.longestTracer = Mathf.Max(report.longestTracer, length);
            }
            for (var i = 0; i < BallisticProjectileSystem.Capacity + 12; i++)
                projectiles.Launch(launch + Vector3.up * 20, Vector3.up * 60, 0, false);
            report.peakProjectiles = projectiles.ActiveCount;
            report.boundedPool = report.peakProjectiles == BallisticProjectileSystem.Capacity
                && projectiles.GetComponentsInChildren<LineRenderer>().Length == BallisticProjectileSystem.Capacity;
            projectiles.Clear();
            report.clearedPool = projectiles.ActiveCount == 0 && projectiles.ActiveTracers == 0;

            probeStart = launch + Vector3.up * 30;
            probeVelocity = new Vector3(30, 3, 0);
            probeOriginX = world.OriginX; probeOriginZ = world.OriginZ;
            rebaseProbe = projectiles.Launch(probeStart, probeVelocity, 0, true);
            if (!projectiles.TryGetAtmosphere(rebaseProbe, out probeAtmosphere))
                throw new InvalidOperationException("Rebase projectile has no launch atmosphere.");
            var far = explorer.transform.position + Vector3.right * 1056;
            far.y = world.HeightAt(far) + 0.2f;
            world.EnsureAt(far);
            explorer.Teleport(far);
            deadline = Time.realtimeSinceStartup + 2;
            while (!report.originChanged && Time.realtimeSinceStartup < deadline) yield return null;
            Debug.Log("FOREST_BALLISTICS rebase=" + report.projectileSurvivedRebase + " error=" + report.rebasePositionError);
        }

        private IEnumerator CheckWeatherFlight(Vector3 origin)
        {
            origin += Vector3.right * 26 + Vector3.up * 30;
            var expectedAir = BallisticProjectileSystem.CurrentAtmosphere.AtAltitude(origin.y);
            int id = projectiles.Launch(origin, Vector3.forward * BallisticProjectileSystem.RifleSpeed, 0, false);
            if (!projectiles.TryGetAtmosphere(id, out BallisticAtmosphere air))
                throw new InvalidOperationException("Weather flight projectile has no launch atmosphere.");
            report.launchWind = new Vector3(air.Wind.X, air.Wind.Y, air.Wind.Z);
            report.launchTemperatureC = air.TemperatureC; report.launchRelativeHumidity = air.RelativeHumidity;
            report.launchAirDensity = air.RelativeDensity; report.launchAltitude = air.AltitudeMetres;
            report.launchAtmosphereMatched = air.Wind == expectedAir.Wind && air.RelativeDensity == expectedAir.RelativeDensity
                && air.RelativeHumidity > 0.6f && report.launchWind.magnitude > 1;
            float deadline = Time.realtimeSinceStartup + 2;
            Vector3 actual = origin; float age = 0;
            while (age < 1 && Time.realtimeSinceStartup < deadline)
            {
                if (!projectiles.TryGetState(id, out actual, out _, out age))
                    throw new InvalidOperationException("Clear-sky weather projectile retired before its one-second witness.");
                yield return null;
            }
            var expected = new NumericsVector(origin.x, origin.y, origin.z);
            var expectedVelocity = new NumericsVector(0, 0, BallisticProjectileSystem.RifleSpeed);
            var calm = expected; var calmVelocity = expectedVelocity;
            var gravity = new NumericsVector(0, -BallisticProjectileSystem.Gravity, 0);
            air.Advance(ref expected, ref expectedVelocity, age, gravity, BallisticProjectileSystem.AirDrag);
            BallisticMotion.Advance(ref calm, ref calmVelocity, age, gravity, BallisticProjectileSystem.AirDrag * air.RelativeDensity);
            report.weatherPositionError = Vector3.Distance(actual, new Vector3(expected.X, expected.Y, expected.Z));
            report.observedWindDrift = new Vector2(actual.x - calm.X, actual.z - calm.Z).magnitude;
            report.weatherFlightDrop = origin.y - actual.y;
            report.weatherFlightObserved = age >= 1 && report.weatherPositionError < 0.015f
                && report.observedWindDrift > 0.15f && report.weatherFlightDrop > 3.5f;
            projectiles.Clear();
        }

        private IEnumerator CheckImpactEnergy(Vector3 origin)
        {
            // Two independent, equally massive physical props receive actual swept impacts.
            // Observe emitted debris/mark sizes and resulting Rigidbody motion.
            for (int sample = 0; sample < 2; sample++)
            {
                Vector3 start = origin + Vector3.right * (40 + sample * 5);
                BoxCollider surface = CreateWitness("Energy stone witness", start + Vector3.forward * 4, new Vector3(2, 2, 0.06f));
                var body = surface.gameObject.AddComponent<Rigidbody>();
                body.mass = 2; body.useGravity = false; body.linearDamping = 0.5f;
                Physics.SyncTransforms();
                int id = projectiles.Launch(start, Vector3.forward * (sample == 0 ? 80 : BallisticProjectileSystem.RifleSpeed), 65, false);
                float deadline = Time.realtimeSinceStartup + 2;
                while (projectiles.TryGetState(id, out _, out _, out _) && Time.realtimeSinceStartup < deadline) yield return null;
                if (lastHit.ProjectileId != id || lastHit.Collider != surface)
                    throw new InvalidOperationException("Energy witness did not receive its real projectile impact.");
                if (sample == 0) { report.slowFragments = effects.LastFragmentCount; report.slowMarkSize = effects.LastMarkSize; }
                else { report.fastFragments = effects.LastFragmentCount; report.fastMarkSize = effects.LastMarkSize; }
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                if (sample == 0) report.slowBodySpeed = body.linearVelocity.magnitude;
                else report.fastBodySpeed = body.linearVelocity.magnitude;
                surface.enabled = false;
            }
            report.energyScaledEffects = report.slowFragments >= 2 && report.fastFragments > report.slowFragments * 1.5f
                && report.slowMarkSize > 0 && report.fastMarkSize > report.slowMarkSize * 1.5f;
            report.energyScaledImpulse = report.slowBodySpeed > 0.05f && report.fastBodySpeed > report.slowBodySpeed * 3;
        }

        private IEnumerator RunTransitionChecks()
        {
            var rifle = explorer.Rifle;
            var sound = rifle.Sound;
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            explorer.SetPaused(false);
            explorer.SetViewAngles(explorer.transform.eulerAngles.y, -55);
            explorer.SelectWeapon(true);
            var fired = rifle.TryFire();
            var ammunition = rifle.Ammunition;
            var reserve = rifle.Reserve;

            var cueStart = sound.PlayedHandlingCues;
            var reloadStarted = rifle.BeginReload();
            var deadline = Time.realtimeSinceStartup + 1;
            while (sound.PlayedHandlingCues == cueStart && Time.realtimeSinceStartup < deadline) yield return null;
            var propNode = new GameObject("Reload transition carry witness");
            witnesses.Add(propNode);
            propNode.transform.position = view.transform.position + view.transform.forward;
            propNode.AddComponent<SphereCollider>().radius = 0.09f;
            var body = propNode.AddComponent<Rigidbody>();
            body.mass = 0.6f;
            var prop = propNode.AddComponent<CarryableProp>();
            prop.Initialize("Reload test stone");
            Physics.SyncTransforms();
            var grabbed = explorer.TryGrab(prop);
            yield return null;
            yield return null;
            report.carryReloadCancelled = fired && reloadStarted && grabbed && explorer.Carrying == prop
                && prop.IsHeld && !body.isKinematic && !rifle.IsReloading
                && rifle.Ammunition == ammunition && rifle.Reserve == reserve && sound.ActiveHandlingVoices == 0;
            var cancelledAt = sound.PlayedHandlingCues;
            explorer.ReleaseCarried(false);
            Destroy(propNode);
            // This exceeds the entire reload duration, with the weapon visible and its controller ticking.
            deadline = Time.realtimeSinceStartup + 2.2f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            report.delayedHandlingCues += sound.PlayedHandlingCues - cancelledAt;
            report.carryReloadCancelled &= !rifle.IsReloading && rifle.Ammunition == ammunition && rifle.Reserve == reserve;

            cueStart = sound.PlayedHandlingCues;
            reloadStarted = rifle.BeginReload();
            deadline = Time.realtimeSinceStartup + 1;
            while (sound.PlayedHandlingCues == cueStart && Time.realtimeSinceStartup < deadline) yield return null;
            explorer.SelectWeapon(false);
            report.holsterReloadCancelled = reloadStarted && !rifle.IsReloading && !explorer.RifleSelected
                && sound.ActiveHandlingVoices == 0;
            cancelledAt = sound.PlayedHandlingCues;
            yield return null;
            explorer.SelectWeapon(true);
            deadline = Time.realtimeSinceStartup + 2.2f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            report.delayedHandlingCues += sound.PlayedHandlingCues - cancelledAt;
            report.holsterReloadCancelled &= !rifle.IsReloading && rifle.Ammunition == ammunition && rifle.Reserve == reserve;
            report.cancelledReloadStayedSilent = report.delayedHandlingCues == 0 && sound.ActiveHandlingVoices == 0;

            cueStart = sound.PlayedHandlingCues;
            reloadStarted = rifle.BeginReload();
            deadline = Time.realtimeSinceStartup + 1;
            while (sound.PlayedHandlingCues == cueStart && Time.realtimeSinceStartup < deadline) yield return null;
            var handlingWasPlaying = sound.ActiveHandlingVoices > 0;
            explorer.SetPaused(true);
            var pausedAt = sound.PlayedHandlingCues;
            deadline = Time.realtimeSinceStartup + 0.2f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            report.pausedHandlingVoice = reloadStarted && handlingWasPlaying && sound.ActiveHandlingVoices == 0
                && rifle.IsReloading && sound.PlayedHandlingCues == pausedAt
                && rifle.Ammunition == ammunition && rifle.Reserve == reserve;
            explorer.SetPaused(false);
            var handlingResumed = sound.ActiveHandlingVoices > 0;
            deadline = Time.realtimeSinceStartup + 3;
            while (rifle.IsReloading && Time.realtimeSinceStartup < deadline) yield return null;
            report.resumedReloadCues = sound.PlayedHandlingCues - cueStart;
            report.reloadResumedAfterPause = handlingResumed && !rifle.IsReloading && report.resumedReloadCues == 4
                && rifle.Ammunition == RifleWeapon.MagazineCapacity && rifle.Reserve == reserve - (rifle.InfiniteReserve ? 0 : 1);
            explorer.SetPaused(true);
            ExplorerInput.ClearDiagnosticInput();
            Debug.Log("FOREST_BALLISTICS transitions carry=" + report.carryReloadCancelled
                + " holster=" + report.holsterReloadCancelled + " pause=" + report.pausedHandlingVoice
                + " resume=" + report.reloadResumedAfterPause + " delayedCues=" + report.delayedHandlingCues);
        }

        private BoxCollider CreateWitness(string name, Vector3 point, Vector3 size)
        {
            var node = new GameObject(name);
            node.transform.position = point;
            var collider = node.AddComponent<BoxCollider>();
            collider.size = size;
            witnesses.Add(node);
            return collider;
        }

        private IEnumerator CaptureImpactVisuals()
        {
            Vector3 cameraLocal = view.transform.localPosition;
            Quaternion cameraRotation = view.transform.localRotation;
            float fieldOfView = view.fieldOfView; int mask = view.cullingMask;
            ExplorerHud hud = FindFirstObjectByType<ExplorerHud>();
            ExpeditionInterface journal = FindFirstObjectByType<ExpeditionInterface>();
            bool hudEnabled = hud != null && hud.enabled, journalEnabled = journal != null && journal.enabled;
            string directory = Path.GetDirectoryName(outputPath), stem = Path.GetFileNameWithoutExtension(outputPath);
            Directory.CreateDirectory(directory);
            report.impactCaptures = new[] { Path.Combine(directory, stem + "-water-impact.png"), Path.Combine(directory, stem + "-wood-impact.png") };
            foreach (string capture in report.impactCaptures)
                if (File.Exists(capture)) File.Delete(capture);
            try
            {
                if (hud != null) hud.enabled = false;
                if (journal != null) journal.enabled = false;
                view.cullingMask &= ~(1 << 2); view.fieldOfView = 50;
                projectiles.Clear(); rebaseProbe = 0;
                float deadline = Time.realtimeSinceStartup + 20;
                while (world.PendingChunks > 0 && Time.realtimeSinceStartup < deadline) yield return null;
                double z = explorer.transform.position.z + world.OriginZ;
                Vector3 waterPoint = new Vector3((float)(world.Sampler.RiverCenter(z) - world.OriginX), 0, explorer.transform.position.z);
                world.EnsureAt(waterPoint);
                view.transform.position = waterPoint + new Vector3(3.2f, 2.3f, -3.4f);
                view.transform.rotation = Quaternion.LookRotation(waterPoint - view.transform.position, Vector3.up);
                for (int frame = 0; frame < 12; frame++) yield return null;
                Vector3 direction = (waterPoint - view.transform.position).normalized;
                int id = projectiles.Launch(view.transform.position + direction * 0.25f,
                    direction * BallisticProjectileSystem.RifleSpeed, 0, false);
                deadline = Time.realtimeSinceStartup + 2;
                while (lastHit.ProjectileId != id && Time.realtimeSinceStartup < deadline) yield return null;
                report.waterVisualHit = lastHit.ProjectileId == id && lastHit.Surface == BallisticSurface.Water;
                if (!report.waterVisualHit) throw new InvalidOperationException("Visible water shot did not reach the actual water surface.");
                report.waterVisualSpeed = lastHit.Speed; report.waterVisualPoint = lastHit.Point;
                while (Time.time < lastHitTime + 0.08f) yield return null;
                report.waterCaptureAge = Time.time - lastHitTime;
                ScreenCapture.CaptureScreenshot(report.impactCaptures[0]);
                yield return new WaitForEndOfFrame(); yield return null;

                if (!FindVisibleTree(out Vector3 cameraPosition, out RaycastHit woodContact))
                    throw new InvalidOperationException("No clear view of a real standing trunk for the wood impact capture.");
                view.transform.position = cameraPosition;
                view.transform.rotation = Quaternion.LookRotation(woodContact.point - cameraPosition, Vector3.up);
                for (int frame = 0; frame < 12; frame++) yield return null;
                direction = (woodContact.point - cameraPosition).normalized;
                // The same full-speed swept projectile/effect path is used; zero diagnostic damage
                // preserves the standing tree while velocity still supplies its full impact energy.
                id = projectiles.Launch(cameraPosition + direction * 0.25f, direction * BallisticProjectileSystem.RifleSpeed, 0, false);
                deadline = Time.realtimeSinceStartup + 2;
                while (lastHit.ProjectileId != id && Time.realtimeSinceStartup < deadline) yield return null;
                report.woodVisualHit = lastHit.ProjectileId == id && lastHit.Surface == BallisticSurface.Wood
                    && lastHit.Collider == woodContact.collider;
                if (!report.woodVisualHit) throw new InvalidOperationException("Visible wood shot missed the selected standing trunk.");
                report.woodVisualSpeed = lastHit.Speed; report.woodVisualPoint = lastHit.Point;
                while (Time.time < lastHitTime + 0.075f) yield return null;
                report.woodCaptureAge = Time.time - lastHitTime;
                ScreenCapture.CaptureScreenshot(report.impactCaptures[1]);
                yield return new WaitForEndOfFrame(); yield return null;
                deadline = Time.realtimeSinceStartup + 3;
                do
                {
                    report.impactCapturesWritten = true;
                    foreach (string path in report.impactCaptures)
                        report.impactCapturesWritten &= File.Exists(path) && new FileInfo(path).Length > 4096;
                    if (!report.impactCapturesWritten) yield return null;
                }
                while (!report.impactCapturesWritten && Time.realtimeSinceStartup < deadline);
            }
            finally
            {
                if (view != null)
                {
                    view.transform.localPosition = cameraLocal; view.transform.localRotation = cameraRotation;
                    view.fieldOfView = fieldOfView; view.cullingMask = mask;
                }
                if (hud != null) hud.enabled = hudEnabled;
                if (journal != null) journal.enabled = journalEnabled;
                if (projectiles != null) projectiles.Clear();
            }
        }

        private bool FindVisibleTree(out Vector3 cameraPosition, out RaycastHit contact)
        {
            cameraPosition = default; contact = default;
            float best = float.MaxValue;
            foreach (TreeResponse tree in FindObjectsByType<TreeResponse>(FindObjectsSortMode.None))
            {
                if (tree.IsFelled || tree.transform.lossyScale.y < 0.6f) continue;
                float distance = Vector3.Distance(explorer.transform.position, tree.transform.position);
                if (distance > 55 || distance >= best) continue;
                Vector3 target = tree.transform.position + Vector3.up * 1.35f;
                Vector3 outward = explorer.transform.position - tree.transform.position; outward.y = 0;
                if (outward.sqrMagnitude < 0.01f) outward = Vector3.right;
                Vector3 candidate = target + outward.normalized * 4.4f + Vector3.up * 0.35f;
                candidate.y = Mathf.Max(candidate.y, world.HeightAt(candidate) + 1.5f);
                Vector3 ray = target - candidate;
                if (ray.magnitude > 6 || Physics.CheckSphere(candidate, 0.15f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (!Physics.Raycast(candidate, ray.normalized, out RaycastHit hit, ray.magnitude + 0.5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<TreeResponse>() != tree) continue;
                best = distance; cameraPosition = candidate; contact = hit;
            }
            return best < float.MaxValue;
        }

        private void OnHit(BallisticHit hit) { lastHit = hit; lastHitTime = Time.time; hitCount++; }

        private void OnShift(Vector3 shift)
        {
            if (rebaseProbe <= 0 || report == null) return;
            report.originChanged = true;
            if (!projectiles.TryGetState(rebaseProbe, out var position, out var velocity, out var age)) return;
            var expected = new NumericsVector(probeStart.x, probeStart.y, probeStart.z);
            var expectedVelocity = new NumericsVector(probeVelocity.x, probeVelocity.y, probeVelocity.z);
            probeAtmosphere.Advance(ref expected, ref expectedVelocity, age,
                new NumericsVector(0, -BallisticProjectileSystem.Gravity, 0), BallisticProjectileSystem.AirDrag);
            expected.X += (float)(probeOriginX - world.OriginX);
            expected.Z += (float)(probeOriginZ - world.OriginZ);
            report.rebasePositionError = Vector3.Distance(position, new Vector3(expected.X, expected.Y, expected.Z));
            report.rebaseVelocityError = Vector3.Distance(velocity, new Vector3(expectedVelocity.X, expectedVelocity.Y, expectedVelocity.Z));
            report.projectileSurvivedRebase = report.rebasePositionError < 0.01f && report.rebaseVelocityError < 0.001f;
        }

        private void OnDestroy()
        {
            (activeVisualChecks as IDisposable)?.Dispose(); activeVisualChecks = null;
            if (projectiles != null) projectiles.Hit -= OnHit;
            if (world != null) world.OriginShifted -= OnShift;
            foreach (var witness in witnesses) if (witness != null) Destroy(witness);
        }
    }
}

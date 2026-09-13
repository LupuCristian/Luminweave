using System;
using System.Collections.Generic;
using System.IO;
using ForestExpedition.Player;
using ForestExpedition.Survival;
using ForestExpedition.World;
using UnityEngine;

namespace ForestExpedition.Persistence
{
    [Serializable]
    public sealed class ExplorerPreferences
    {
        public int Version = 1;
        public float Sensitivity = 0.105f, AimSensitivity = 0.55f, FieldOfView = 65, FlashlightPower = 3, Volume = 1;
        public int TracerInterval = 1;
        public float BodySoundVolume = 0.65f;
        public void Validate()
        {
            if (Version != 1 || !Range(Sensitivity, 0.02f, 0.5f) || !Range(AimSensitivity, 0.15f, 1)
                || !Range(FieldOfView, 50, 95) || !Range(FlashlightPower, 1, 4) || !Range(Volume, 0, 1)
                || !Range(BodySoundVolume, 0, 1)
                || (TracerInterval != 0 && TracerInterval != 1 && TracerInterval != 4)) throw new ArgumentException("Invalid control preferences.");
        }
        private static bool Range(float value, float min, float max) => float.IsFinite(value) && value >= min && value <= max;
    }

    [Serializable]
    public sealed class ExpeditionSnapshot
    {
        public int Version = 1, Seed;
        public WorldGenerationSnapshot Generation;
        public string SavedUtc;
        public double GlobalX, GlobalZ, SafeGlobalX, SafeGlobalZ;
        public float Height, Heading, Pitch;
        public bool RifleSelected, FlashlightEnabled;
        public ExplorerVitalsSnapshot Vitals;
        public RifleAmmoState Ammunition;
        public SurvivalSnapshot Survival;
        public ExplorationSnapshot Discovery;
        public ExplorerStressSnapshot Stress;
    }

    /// <summary>Coordinates consistent local snapshots; diagnostics never read or overwrite the player's expedition.</summary>
    public sealed class ExpeditionProgress : MonoBehaviour
    {
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private SurvivalController survival;
        private Camera view;
        private AtomicSaveFile store, preferencesStore;
        private bool persistent, initialized, saveBlocked;
        private float nextSave, nextReveal;
        public ExplorationMap Discovery { get; } = new ExplorationMap();
        public ExplorerPreferences Preferences { get; private set; } = new ExplorerPreferences();
        public string Status { get; private set; } = "New expedition";
        public bool Loaded { get; private set; }
        public int SavesCompleted { get; private set; }
        public bool CanSave => initialized && persistent && !saveBlocked;
        public ExplorerStressPresentation Stress { get; private set; }
        public static string SaveDirectory => Path.Combine(Application.persistentDataPath, "Expedition");
        public static bool IsInspection
        {
            get
            {
                foreach (string argument in Environment.GetCommandLineArgs())
                    if (argument == "--capture" || argument.EndsWith("-report", StringComparison.Ordinal)
                        || argument == "--smoke-test" || argument == "--ballistic-test") return true;
                return false;
            }
        }

        public static ExpeditionSnapshot ReadSaved(int seed, out string status)
        {
            status = "New expedition · autosave ready";
            var file = new AtomicSaveFile(Path.Combine(SaveDirectory, "progress.save"));
            if (!file.TryRead(out string payload, out bool backup, out string error))
            {
                if (file.Exists) status = "Could not load progress; original files kept. " + error;
                return null;
            }
            try
            {
                var snapshot = JsonUtility.FromJson<ExpeditionSnapshot>(payload); ValidateSnapshot(snapshot, seed);
                ResolveGeneration(snapshot);
                status = backup ? "Recovered the previous save" : "Expedition restored"; return snapshot;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is FormatException || exception is OverflowException)
            { status = "Could not load progress; original files kept. " + exception.Message; return null; }
        }

        /// <summary>Choose terrain once, before any chunk or map is sampled. Old expeditions keep their known ground.</summary>
        public static WorldGenerationSnapshot ResolveGeneration(ExpeditionSnapshot saved)
        {
            if (saved?.Generation != null) return saved.Generation.Copy();
            var generation = new WorldGenerationSnapshot();
            var reservations = new List<WorldGroundReservation>
            {
                new WorldGroundReservation { X = 18, Z = -19, Radius = 3 },
                new WorldGroundReservation { X = 31, Z = -19, Radius = 5 }
            };
            if (saved != null)
            {
                double minZ = Math.Min(saved.GlobalZ, saved.SafeGlobalZ), maxZ = Math.Max(saved.GlobalZ, saved.SafeGlobalZ);
                var discovery = new ExplorationMap();
                discovery.RestoreSnapshot(saved.Discovery);
                if (discovery.TryGetDiscoveredBounds(out DiscoveredBounds bounds))
                {
                    // Older chart files allow a wider address range than the playable saved world.
                    // Keep their bits, while protecting every coordinate a valid player/camp can reach.
                    minZ = Math.Min(minZ, Math.Max(-1e9, bounds.MinZ));
                    maxZ = Math.Max(maxZ, Math.Min(1e9, bounds.MaxZ));
                }
                reservations.Add(new WorldGroundReservation { X = saved.GlobalX, Z = saved.GlobalZ, Radius = 1.5 });
                reservations.Add(new WorldGroundReservation { X = saved.SafeGlobalX, Z = saved.SafeGlobalZ, Radius = 4 });
                foreach (CampSnapshot camp in saved.Survival.Camps)
                {
                    minZ = Math.Min(minZ, camp.GlobalZ); maxZ = Math.Max(maxZ, camp.GlobalZ);
                    reservations.Add(new WorldGroundReservation { X = camp.GlobalX, Z = camp.GlobalZ, Radius = 8 });
                }
                generation.LegacyMinZ = Math.Min(generation.LegacyMinZ, minZ - 192);
                generation.LegacyMaxZ = Math.Max(generation.LegacyMaxZ, maxZ + 192);
            }
            generation.Reservations = reservations.ToArray();
            generation.Validate();
            return generation;
        }

        public void Initialize(ForestWorld forest, FirstPersonExplorer player, SurvivalController controller,
            ExpeditionSnapshot loaded, string loadStatus, bool usePersistence)
        {
            world = forest; explorer = player; survival = controller; view = player.GetComponentInChildren<Camera>();
            Stress = GetComponent<ExplorerStressPresentation>();
            persistent = usePersistence;
            store = new AtomicSaveFile(Path.Combine(SaveDirectory, "progress.save"));
            preferencesStore = new AtomicSaveFile(Path.Combine(SaveDirectory, "controls.save"));
            Preferences.FieldOfView = Mathf.Clamp(explorer.BaseFieldOfView, 50, 95);
            if (persistent && preferencesStore.TryRead(out string settings, out _, out _))
            {
                try { var candidate = JsonUtility.FromJson<ExplorerPreferences>(settings); candidate.Validate(); Preferences = candidate; }
                catch (Exception exception) when (exception is ArgumentException || exception is NullReferenceException)
                { Debug.LogWarning("FOREST_PREFERENCES " + exception.Message); }
            }
            ApplyPreferences(false);
            Status = loadStatus ?? "Inspection session · progress isolated";
            saveBlocked = persistent && loaded == null && store.Exists;
            if (loaded != null) { ApplySnapshot(loaded); Loaded = true; }
            Reveal(); initialized = true; nextSave = Time.unscaledTime + 30;
            explorer.PauseChanged += OnPause;
            Debug.Log("FOREST_PROGRESS persistent=" + persistent + " loaded=" + Loaded
                + " discoveredCells=" + Discovery.DiscoveredCells + " status=" + Status);
        }

        private void Update()
        {
            if (!initialized || !explorer.HasStarted || explorer.IsPaused) return;
            if (Time.unscaledTime >= nextReveal) { Reveal(); nextReveal = Time.unscaledTime + 0.5f; }
            if (persistent && Time.unscaledTime >= nextSave) { SaveNow(); nextSave = Time.unscaledTime + 30; }
        }

        public void Reveal() => Discovery.Reveal(explorer.transform.position.x + world.OriginX, explorer.transform.position.z + world.OriginZ);

        public ExpeditionSnapshot CaptureSnapshot()
        {
            Vector3 player = explorer.transform.position, safe = explorer.SafeGroundPosition;
            return new ExpeditionSnapshot
            {
                Seed = world.Sampler.Seed, Generation = world.Sampler.CaptureGeneration(), SavedUtc = DateTime.UtcNow.ToString("O"),
                GlobalX = player.x + world.OriginX, GlobalZ = player.z + world.OriginZ, Height = player.y,
                SafeGlobalX = safe.x + world.OriginX, SafeGlobalZ = safe.z + world.OriginZ,
                Heading = explorer.transform.eulerAngles.y, Pitch = Mathf.DeltaAngle(0, view.transform.localEulerAngles.x),
                RifleSelected = explorer.RifleSelected, FlashlightEnabled = explorer.Flashlight.enabled,
                Vitals = explorer.Vitals.CaptureSnapshot(), Ammunition = explorer.Rifle.CaptureAmmoState(),
                Survival = survival.CaptureSnapshot(), Discovery = Discovery.CaptureSnapshot(), Stress = Stress?.State.CaptureSnapshot()
            };
        }

        public static void ValidateSnapshot(ExpeditionSnapshot snapshot, int seed)
        {
            if (snapshot == null || snapshot.Version != 1 || snapshot.Seed != seed) throw new ArgumentException("Unsupported expedition version or world seed.");
            snapshot.Generation?.Validate();
            if (!Coordinate(snapshot.GlobalX) || !Coordinate(snapshot.GlobalZ) || !Coordinate(snapshot.SafeGlobalX) || !Coordinate(snapshot.SafeGlobalZ)
                || !float.IsFinite(snapshot.Height) || snapshot.Height < -100 || snapshot.Height > 1000
                || !float.IsFinite(snapshot.Heading) || !float.IsFinite(snapshot.Pitch) || Math.Abs(snapshot.Pitch) > 85)
                throw new ArgumentException("Invalid saved position.");
            if (snapshot.Ammunition.ammunition < 0 || snapshot.Ammunition.ammunition > RifleWeapon.MagazineCapacity || snapshot.Ammunition.reserve < 0)
                throw new ArgumentException("Invalid saved magazine.");
            new ExplorerVitals().RestoreSnapshot(snapshot.Vitals);
            SurvivalSession.Restore(snapshot.Survival);
            new ExplorationMap().RestoreSnapshot(snapshot.Discovery);
            if (snapshot.Stress != null) new ExplorerStress().RestoreSnapshot(snapshot.Stress);
        }

        public void ApplySnapshot(ExpeditionSnapshot snapshot)
        {
            ValidateSnapshot(snapshot, world.Sampler.Seed);
            // Replacing an active sampler would move terrain underneath existing objects. A load must use its original profile.
            if (JsonUtility.ToJson(ResolveGeneration(snapshot)) != JsonUtility.ToJson(world.Sampler.CaptureGeneration()))
                throw new ArgumentException("Restore requires the saved terrain generation profile.");
            Vector3 local = new Vector3((float)(snapshot.GlobalX - world.OriginX), snapshot.Height, (float)(snapshot.GlobalZ - world.OriginZ));
            if (Mathf.Abs(local.x) > 200000 || Mathf.Abs(local.z) > 200000) throw new ArgumentException("Restore requires a nearby global origin.");
            world.EnsureAt(local); explorer.Teleport(local); explorer.SetViewAngles(snapshot.Heading, snapshot.Pitch);
            explorer.Vitals.RestoreSnapshot(snapshot.Vitals); explorer.SelectWeapon(snapshot.RifleSelected);
            explorer.Rifle.RestoreAmmoState(snapshot.Ammunition); explorer.Flashlight.enabled = snapshot.FlashlightEnabled;
            Vector3 safe = new Vector3((float)(snapshot.SafeGlobalX - world.OriginX), 0, (float)(snapshot.SafeGlobalZ - world.OriginZ));
            safe.y = world.HeightAt(safe) + 0.12f; explorer.RestoreSafeGround(safe);
            survival.RestoreSnapshot(snapshot.Survival); Discovery.RestoreSnapshot(snapshot.Discovery);
            if (Stress != null) Stress.RestoreSnapshot(snapshot.Stress ?? new ExplorerStressSnapshot());
        }

        public bool SaveNow()
        {
            if (!CanSave) return false;
            try
            {
                ExpeditionSnapshot snapshot = CaptureSnapshot(); ValidateSnapshot(snapshot, world.Sampler.Seed);
                store.Write(JsonUtility.ToJson(snapshot)); SavesCompleted++;
                Status = "Saved " + DateTime.Now.ToString("HH:mm:ss"); return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException)
            { Status = "Save failed · " + exception.Message; Debug.LogWarning("FOREST_SAVE " + exception.Message); return false; }
        }

        public void ApplyPreferences(bool save = true)
        {
            Preferences.Validate();
            explorer.ConfigureControls(Preferences.Sensitivity, Preferences.AimSensitivity, Preferences.FieldOfView, Preferences.FlashlightPower);
            explorer.Rifle.TracerInterval = Preferences.TracerInterval; AudioListener.volume = Preferences.Volume;
            if (Stress != null) Stress.EffectsVolume = Preferences.BodySoundVolume;
            if (!save || !persistent) return;
            try { preferencesStore.Write(JsonUtility.ToJson(Preferences)); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            { Status = "Settings could not be saved · " + exception.Message; }
        }

        private static bool Coordinate(double value) => double.IsFinite(value) && Math.Abs(value) < 1e9;
        private void OnPause(bool paused) { if (paused && explorer.HasStarted) SaveNow(); }
        private void OnApplicationQuit() { if (initialized) SaveNow(); }
        private void OnDestroy() { if (explorer != null) explorer.PauseChanged -= OnPause; }
    }
}

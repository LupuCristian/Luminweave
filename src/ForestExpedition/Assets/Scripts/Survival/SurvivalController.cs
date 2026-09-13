using System;
using System.Collections.Generic;
using System.Globalization;
using ForestExpedition.Player;
using ForestExpedition.Rendering;
using ForestExpedition.World;
using UnityEngine;

namespace ForestExpedition.Survival
{
    /// <summary>Application boundary for survival actions. Input/UI invoke actions; this component reads no input.</summary>
    public sealed class SurvivalController : MonoBehaviour
    {
        private enum Work { None, Gather, Cook, Fish }
        private sealed class Identity { public int Revision; public string Key; }
        private readonly Dictionary<WildlifeActor, Identity> identities = new Dictionary<WildlifeActor, Identity>(35);
        private WildlifeActor[] actors;
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Camera view;
        private ForestWeather weather;
        private SurvivalSession session = new SurvivalSession();
        private bool initialized, simulationEnabled = true, wasAlive = true;
        private double previousX, previousZ, workX, workZ;
        private Work work;
        private float workSeconds, workDuration, nextContext;
        private int workCamp, workRevision;
        private string workKey;
        private WildlifeActor workFish;
        public SurvivalState State => session.State;
        public SurvivalInventory Inventory => session.Inventory;
        public SurvivalMetrics Metrics => session.Metrics;
        public bool ScopeAttached => session.ScopeAttached;
        public CampSystem Camps { get; private set; }
        public double AirTemperatureC { get; private set; } = 7;
        public float Rain { get; private set; } = 0.85f;
        public float Wind { get; private set; }
        public bool IsSheltered { get; private set; }
        public float HeatExposure { get; private set; }
        public string WorkLabel => work == Work.Gather ? "Gathering fallen wood" : work == Work.Cook ? "Cooking food" : work == Work.Fish ? "Fishing" : string.Empty;
        public float WorkProgress => work == Work.None ? 0 : Mathf.Clamp01(workSeconds / workDuration);
        public bool IsWorking => work != Work.None;
        public string LastAction { get; private set; } = "Find dry ground, pitch your tent, gather wood and light a fire.";
        public string InteractionPrompt { get; private set; } = string.Empty;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player)
        {
            if (initialized) throw new InvalidOperationException("Survival was already initialized.");
            world = forest != null ? forest : throw new ArgumentNullException(nameof(forest));
            explorer = player != null ? player : throw new ArgumentNullException(nameof(player));
            view = explorer.GetComponentInChildren<Camera>();
            weather = FindFirstObjectByType<ForestWeather>();
            actors = FindObjectsByType<WildlifeActor>(FindObjectsSortMode.None);
            foreach (WildlifeActor actor in actors) ClaimIdentity(actor);
            Camps = gameObject.AddComponent<CampSystem>(); Camps.Initialize(world, session);
            explorer.Respawning += OnRespawn;
            string[] args = Environment.GetCommandLineArgs(); int rainArgument = Array.IndexOf(args, "--rain");
            if (rainArgument >= 0 && rainArgument + 1 < args.Length
                && float.TryParse(args[rainArgument + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float rainfall) && float.IsFinite(rainfall)) Rain = Mathf.Clamp01(rainfall);
            ResetDistance(); initialized = true; RefreshEnvironment(); RefreshContext();
            explorer.Rifle.SetOpticAttached(session.ScopeAttached);
        }

        public void SetSimulationEnabled(bool enabled) { simulationEnabled = enabled; ResetDistance(); }
        public SurvivalSnapshot CaptureSnapshot() => session.CaptureSnapshot();
        public void RestoreSnapshot(SurvivalSnapshot snapshot)
        {
            SurvivalSession candidate = SurvivalSession.Restore(snapshot);
            CancelWork(); session = candidate; Camps.SetSession(candidate); ResetDistance(); RefreshEnvironment(); RefreshContext();
            wasAlive = explorer.Vitals.IsAlive;
            explorer.Rifle.SetOpticAttached(session.ScopeAttached);
            foreach (WildlifeActor actor in actors)
                if (actor != null && session.IsClaimed(ClaimIdentity(actor))) actor.MarkHarvested();
        }

        private void Update()
        {
            if (!initialized) return;
            RefreshEnvironment(); Camps.Synchronize();
            if (!simulationEnabled || explorer.IsPaused || !explorer.HasStarted) { ResetDistance(); return; }
            if (!explorer.Vitals.IsAlive)
            {
                if (wasAlive) Metrics.Record(SurvivalMetricEvent.Deaths);
                wasAlive = false; CancelWork(); ResetDistance(); return;
            }
            wasAlive = true;
            double x = explorer.transform.position.x + world.OriginX, z = explorer.transform.position.z + world.OriginZ;
            double travelled = Math.Sqrt((x - previousX) * (x - previousX) + (z - previousZ) * (z - previousZ));
            previousX = x; previousZ = z;
            double dt = Time.deltaTime;
            var environment = new SurvivalEnvironment(AirTemperatureC, Rain, Wind, IsSheltered, HeatExposure,
                explorer.IsSwimming, explorer.IsSprinting ? 1.5 : explorer.WorldSpeed > 0.2f ? 0.4 : 0);
            double plausibleMovement = Math.Max(0.15, explorer.WorldSpeed * dt * 2 + 0.1);
            SurvivalDamage damage = session.Tick(dt, environment, travelled <= plausibleMovement ? travelled : 0);
            if (damage.Total > 0) explorer.Vitals.Damage((float)damage.Total);
            TickWork((float)dt);
            if (Time.unscaledTime >= nextContext) { nextContext = Time.unscaledTime + 0.2f; RefreshContext(); }
        }

        private void RefreshEnvironment()
        {
            if (weather != null)
            {
                weather.SetSimulationTime(State.ElapsedSeconds);
                AirTemperatureC = weather.AirTemperatureC; Rain = weather.RainIntensity;
            }
            Wind = Mathf.Clamp(ForestWeather.WindVelocity.magnitude, 0, 50);
            IsSheltered = Camps.IsSheltered(view.transform.position);
            if (weather != null) weather.SetShelter(IsSheltered);
            HeatExposure = Camps.HeatAt(explorer.transform.position + Vector3.up * 0.8f);
        }
        private void ResetDistance()
        {
            if (explorer == null || world == null) return;
            previousX = explorer.transform.position.x + world.OriginX; previousZ = explorer.transform.position.z + world.OriginZ;
        }
        private bool CanAct() => initialized && explorer.Vitals.IsAlive;
        private SurvivalActionResult Finish(SurvivalActionResult result) { LastAction = result.Message; RefreshContext(); return result; }
        private SurvivalActionResult Unavailable() => Finish(SurvivalActionResult.Fail("Resume a living expedition before using survival actions."));

        public SurvivalActionResult PlaceCamp()
        {
            if (!CanAct()) return Unavailable();
            Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.1f) forward = explorer.transform.forward;
            return PlaceCampAt(explorer.transform.position + forward * 3.4f, Quaternion.LookRotation(forward).eulerAngles.y);
        }
        public SurvivalActionResult PlaceCampAt(Vector3 position, float heading)
        {
            if (!CanAct()) return Unavailable();
            if ((position - explorer.transform.position).sqrMagnitude > 12 * 12) return Finish(SurvivalActionResult.Fail("Choose a camp site within reach."));
            SurvivalActionResult placement = Camps.ValidatePlacement(position, heading);
            if (!placement.Success) return Finish(placement);
            position.y = world.HeightAt(position) + 0.035f;
            SurvivalActionResult result = session.PlaceCamp(position.x + world.OriginX, position.y, position.z + world.OriginZ, heading, out _);
            Camps.Synchronize(); return Finish(result);
        }
        public SurvivalActionResult RecoverNearestCamp() => CampAction(session.RecoverCamp);
        public SurvivalActionResult LightNearestFire() => CampAction(session.LightFire);
        public SurvivalActionResult RefuelNearestFire() => CampAction(session.RefuelFire);
        public SurvivalActionResult ExtinguishNearestFire() => CampAction(session.ExtinguishFire);
        private SurvivalActionResult CampAction(Func<int, SurvivalActionResult> action)
        {
            if (!CanAct()) return Unavailable();
            SurvivalCamp camp = Camps.Nearest(explorer.transform.position, 4);
            if (camp == null) return Finish(SurvivalActionResult.Fail("Move closer to your camp."));
            SurvivalActionResult result = action(camp.Id); Camps.Synchronize(); return Finish(result);
        }

        public SurvivalActionResult GatherWood()
        {
            if (!CanAct()) return Unavailable();
            if (IsWorking) return Finish(SurvivalActionResult.Fail("Finish or cancel the current task first."));
            if (explorer.IsSwimming || world.HeightAt(explorer.transform.position) < WorldSampler.WaterLevel + 0.3f)
                return Finish(SurvivalActionResult.Fail("Search dry forest floor for fallen wood."));
            string key = WoodKey();
            if (session.IsClaimed(key)) return Finish(SurvivalActionResult.Fail("This patch is gathered. Search a little farther away."));
            workKey = key; return StartWork(Work.Gather, 3);
        }
        public SurvivalActionResult HarvestNearest()
        {
            if (!CanAct()) return Unavailable();
            WildlifeActor actor = FindAnimal(false, 3);
            if (actor == null) return Finish(SurvivalActionResult.Fail("Move close to unharvested animal remains."));
            SurvivalActionResult result = session.Harvest(ClaimIdentity(actor), actor.Kind == WildlifeKind.Deer ? 4 : 1, false);
            if (result.Success) actor.MarkHarvested();
            return Finish(result);
        }
        public SurvivalActionResult FishAtRiver()
        {
            if (!CanAct()) return Unavailable();
            if (explorer.IsSwimming || world.HeightAt(explorer.transform.position) < WorldSampler.WaterLevel + 0.15f)
                return Finish(SurvivalActionResult.Fail("Fish from dry ground on the riverbank."));
            WildlifeActor fish = FindAnimal(true, 34);
            if (fish == null) return Finish(SurvivalActionResult.Fail("No nearby living fish. Try another stretch of river."));
            if (IsWorking) return Finish(SurvivalActionResult.Fail("Finish or cancel the current task first."));
            workFish = fish; workRevision = fish.SpawnRevision; workKey = ClaimIdentity(fish);
            return StartWork(Work.Fish, 7);
        }
        public SurvivalActionResult CookFood()
        {
            if (!CanAct()) return Unavailable();
            if (IsWorking) return Finish(SurvivalActionResult.Fail("Finish or cancel the current task first."));
            SurvivalCamp camp = Camps.Nearest(explorer.transform.position, 4);
            if (camp == null || !camp.IsLit) return Finish(SurvivalActionResult.Fail("Move beside a burning campfire to cook."));
            if (Inventory.Count(SurvivalItem.RawMeat) == 0) return Finish(SurvivalActionResult.Fail("Hunt or catch fish for raw food first."));
            workCamp = camp.Id; return StartWork(Work.Cook, 6);
        }
        public SurvivalActionResult EatFood() => CanAct() ? Finish(session.EatFood()) : Unavailable();
        public SurvivalActionResult ToggleScope()
        {
            if (!CanAct()) return Unavailable();
            SurvivalActionResult result = session.ToggleScopeAttached();
            if (result.Success) explorer.Rifle.SetOpticAttached(session.ScopeAttached);
            return Finish(result);
        }
        private SurvivalActionResult StartWork(Work kind, float duration)
        {
            if (IsWorking) return Finish(SurvivalActionResult.Fail("Finish or cancel the current task first."));
            work = kind; workDuration = duration; workSeconds = 0;
            workX = explorer.transform.position.x + world.OriginX; workZ = explorer.transform.position.z + world.OriginZ;
            return Finish(SurvivalActionResult.Ok(WorkLabel + ". Stay nearby until it finishes."));
        }
        public void CancelWork() { work = Work.None; workSeconds = 0; workFish = null; }
        private void TickWork(float dt)
        {
            if (!IsWorking) return;
            double dx = explorer.transform.position.x + world.OriginX - workX, dz = explorer.transform.position.z + world.OriginZ - workZ;
            if (dx * dx + dz * dz > 2.5 * 2.5) { CancelWork(); LastAction = "Task cancelled because you moved away."; return; }
            workSeconds += dt;
            if (workSeconds < workDuration) return;
            SurvivalActionResult result;
            if (work == Work.Gather) result = session.GatherWood(workKey);
            else if (work == Work.Cook)
            {
                SurvivalCamp camp = session.FindCamp(workCamp);
                result = camp != null && Vector3.Distance(explorer.transform.position, Camps.FirePosition(camp)) < 4
                    ? session.CookFood(workCamp) : SurvivalActionResult.Fail("You moved too far from the fire.");
            }
            else if (workFish == null || workFish.SpawnRevision != workRevision || !workFish.Life.IsAlive
                || Vector3.Distance(explorer.transform.position, workFish.transform.position) > 38)
                result = SurvivalActionResult.Fail("The fish got away. Try again near another fish.");
            else
            {
                result = session.Harvest(workKey, 1, true);
                if (result.Success)
                {
                    workFish.Life.ApplyDamage(workFish.Life.MaxHealth, workFish.transform.position, Vector3.up);
                    workFish.MarkHarvested();
                }
            }
            CancelWork(); Finish(result);
        }
        public bool TryInteract()
        {
            if (!CanAct() || IsWorking) return false;
            if (FindAnimal(false, 3) != null) return HarvestNearest().Success;
            SurvivalCamp camp = Camps.Nearest(explorer.transform.position, 3);
            if (camp != null) return (!camp.IsLit ? LightNearestFire() : Inventory.Count(SurvivalItem.RawMeat) > 0 ? CookFood() : RefuelNearestFire()).Success;
            if (world.HeightAt(explorer.transform.position) > 0.3f && !session.IsClaimed(WoodKey())) return GatherWood().Success;
            return false;
        }
        private void RefreshContext()
        {
            if (!initialized) return;
            if (IsWorking) { InteractionPrompt = WorkLabel + "..."; return; }
            if (FindAnimal(false, 3) != null) { InteractionPrompt = "Harvest animal remains"; return; }
            SurvivalCamp camp = Camps.Nearest(explorer.transform.position, 3);
            if (camp != null) { InteractionPrompt = !camp.IsLit ? "Light campfire" : Inventory.Count(SurvivalItem.RawMeat) > 0 ? "Cook food" : "Add wood to campfire"; return; }
            InteractionPrompt = !explorer.IsSwimming && world.HeightAt(explorer.transform.position) > 0.3f && !session.IsClaimed(WoodKey())
                ? "Gather fallen wood (3 seconds)" : string.Empty;
        }
        private string WoodKey() => "wood:" + Math.Floor((explorer.transform.position.x + world.OriginX) / 16).ToString(CultureInfo.InvariantCulture)
            + ":" + Math.Floor((explorer.transform.position.z + world.OriginZ) / 16).ToString(CultureInfo.InvariantCulture);
        private WildlifeActor FindAnimal(bool livingFish, float radius)
        {
            WildlifeActor nearest = null; float best = radius * radius;
            foreach (WildlifeActor actor in actors)
            {
                if (actor == null || actor.Life == null || (livingFish ? actor.Kind != WildlifeKind.Trout || !actor.Life.IsAlive : actor.Life.IsAlive)) continue;
                if (actor.IsHarvested) continue;
                if (session.IsClaimed(ClaimIdentity(actor))) { actor.MarkHarvested(); continue; }
                float distance = (actor.transform.position - explorer.transform.position).sqrMagnitude;
                if (distance < best) { best = distance; nearest = actor; }
            }
            return nearest;
        }
        private string ClaimIdentity(WildlifeActor actor)
        {
            if (identities.TryGetValue(actor, out Identity identity) && identity.Revision == actor.SpawnRevision) return identity.Key;
            string key = HabitatHarvestIdentity.Create(actor.Kind.ToString(), actor.PopulationSlot, actor.HabitatGlobalX, actor.HabitatGlobalZ);
            identities[actor] = new Identity { Revision = actor.SpawnRevision, Key = key }; return key;
        }
        private void OnRespawn(Vector3 position) { CancelWork(); session.Respawn(); ResetDistance(); wasAlive = true; }
        private void OnDestroy() { if (explorer != null) explorer.Respawning -= OnRespawn; }
    }
}

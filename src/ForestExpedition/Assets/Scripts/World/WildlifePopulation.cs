using System;
using System.Collections.Generic;
using ForestExpedition.Player;
using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>Owns a bounded local population. Distant wildlife is recycled; origin shifts preserve every actor.</summary>
    public sealed class WildlifePopulation : MonoBehaviour
    {
        private readonly List<WildlifeActor> animals = new List<WildlifeActor>();
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private ForestAssets assets;
        private float nextUpdate;
        private Camera view;
        public int FishCount { get; private set; }
        public int BirdCount { get; private set; }
        public int DeerCount { get; private set; }
        public int RabbitCount { get; private set; }
        public int LivingCount { get { int count = 0; foreach (var actor in animals) if (actor.Life.IsAlive) count++; return count; } }

        public void Initialize(ForestAssets library, ForestWorld forest, FirstPersonExplorer player)
        {
            world = forest;
            explorer = player;
            assets = library;
            world.OriginShifted += ShiftOrigin;
            explorer.Impact += Disturb;
            explorer.Footstep += HearFootstep;
            view = Camera.main;
            for (int i = 0; i < 24; i++) Spawn(WildlifeKind.Trout, i);
            for (int i = 0; i < 7; i++) Spawn(WildlifeKind.Raven, i);
            for (int i = 0; i < 4; i++) Spawn(WildlifeKind.Deer, i);
            for (int i = 0; i < 4; i++) Spawn(WildlifeKind.Rabbit, i);
        }

        private void Spawn(WildlifeKind kind, int index)
        {
            GameObject model = kind == WildlifeKind.Trout ? assets.Trout : kind == WildlifeKind.Raven ? assets.Raven
                : kind == WildlifeKind.Rabbit ? assets.Rabbit : assets.Deer;
            if (model == null) return;
            var root = new GameObject(kind.ToString());
            root.transform.SetParent(transform, false);
            var visual = Instantiate(model, root.transform);
            assets.ApplyWildlifeMaterials(visual);
            var actor = root.AddComponent<WildlifeActor>();
            actor.Initialize(kind, index, visual.transform, world, explorer, this);
            animals.Add(actor);
            if (kind == WildlifeKind.Trout) FishCount++;
            else if (kind == WildlifeKind.Raven) BirdCount++;
            else if (kind == WildlifeKind.Rabbit) RabbitCount++;
            else DeerCount++;
        }

        private void Update()
        {
            if (world == null || Time.time < nextUpdate) return;
            nextUpdate = Time.time + 2;
            foreach (var actor in animals)
                if (!actor.ShowcaseFrozen && (actor.transform.position - explorer.transform.position).sqrMagnitude > 220 * 220
                    && !IsVisible(actor.transform.position + Vector3.up * 0.5f))
                    actor.Relocate();
        }

        public bool IsVisible(Vector3 point)
        {
            if (view == null) view = Camera.main;
            if (view == null) return false;
            Vector3 viewport = view.WorldToViewportPoint(point);
            return viewport.z > 0 && viewport.x > -0.15f && viewport.x < 1.15f && viewport.y > -0.15f && viewport.y < 1.15f;
        }

        public Vector3 Separation(WildlifeActor actor, float radius)
        {
            Vector3 result = Vector3.zero;
            foreach (WildlifeActor neighbor in animals)
            {
                if (neighbor == actor || neighbor.Kind != actor.Kind || !neighbor.Life.IsAlive) continue;
                Vector3 delta = actor.transform.position - neighbor.transform.position;
                float distance = delta.magnitude;
                if (distance < 0.01f || distance >= radius) continue;
                result += delta / distance * (1 - distance / radius);
            }
            if (actor.Kind == WildlifeKind.Deer || actor.Kind == WildlifeKind.Rabbit) result.y = 0;
            return Vector3.ClampMagnitude(result, 1);
        }

        public bool TryFindCarrion(WildlifeActor observer, float radius, out WildlifeActor carrion)
        {
            carrion = null;
            float nearest = radius * radius;
            foreach (var candidate in animals)
            {
                if (candidate.Kind != WildlifeKind.Deer || candidate.Life.IsAlive || candidate.IsHarvested
                    || Time.time - candidate.DeathTime < 4) continue;
                float distance = (candidate.transform.position - observer.transform.position).sqrMagnitude;
                if (distance >= nearest) continue;
                int visitors = 0;
                foreach (var bird in animals)
                    if (bird != observer && bird.Life.IsAlive && bird.ScavengingTarget == candidate) visitors++;
                if (visitors >= 2) continue;
                nearest = distance; carrion = candidate;
            }
            return carrion != null;
        }

        /// <summary>Diagnostic closeup of a real actor, without spawning or moving wildlife to the camera.</summary>
        public bool TryGetShowcase(WildlifeKind kind, out Vector3 focus, out Vector3 viewPosition)
        {
            WildlifeActor selected = null;
            float best = float.MaxValue;
            foreach (WildlifeActor actor in animals)
            {
                actor.ShowcaseFrozen = false;
                if (actor.Kind != kind || !actor.Life.IsAlive) continue;
                float distance = Vector3.Distance(actor.transform.position, explorer.transform.position);
                if (kind == WildlifeKind.Raven && actor.Activity != WildlifeActivity.Perched) distance += 1000;
                if (distance < best) { best = distance; selected = actor; }
            }
            focus = viewPosition = Vector3.zero;
            if (selected == null) return false;
            // Keep the existing habitat arrangement stable while the diagnostic
            // camera takes its closeup; normal gameplay resumes through ReleaseShowcase.
            foreach (WildlifeActor actor in animals) actor.ShowcaseFrozen = true;
            float height = kind == WildlifeKind.Deer ? 0.64f : kind == WildlifeKind.Rabbit ? 0.17f : 0;
            float distanceFromAnimal = kind == WildlifeKind.Deer ? 2.7f : kind == WildlifeKind.Raven ? 1.35f
                : kind == WildlifeKind.Rabbit ? 0.85f : 0.72f;
            focus = selected.transform.position + Vector3.up * height;
            Vector3 side = (selected.transform.right + selected.transform.forward * 0.48f).normalized;
            viewPosition = focus + side * distanceFromAnimal + Vector3.up * (kind == WildlifeKind.Deer ? 0.25f : 0.09f);
            if (kind != WildlifeKind.Trout) viewPosition.y = Mathf.Max(viewPosition.y, world.HeightAt(viewPosition) + 0.32f);
            return true;
        }

        public void ReleaseShowcase()
        {
            foreach (WildlifeActor actor in animals) actor.ShowcaseFrozen = false;
        }

        private void HearFootstep(Vector3 point, bool water)
        {
            float radius = explorer.IsCrouching ? 3 : explorer.IsSprinting ? 17 : 8;
            if (water) radius *= 1.3f;
            foreach (WildlifeActor actor in animals)
                if (actor.Kind != WildlifeKind.Trout || water) actor.Startle(point, radius);
        }

        private void Disturb(Vector3 point, Vector3 normal)
        {
            Startle(point, 28);
        }

        public void Startle(Vector3 point, float radius) { foreach (var actor in animals) actor.Startle(point, radius); }

        private void ShiftOrigin(Vector3 shift)
        {
            foreach (var actor in animals) actor.ShiftOrigin(shift);
        }

        private void OnDestroy()
        {
            if (world != null) world.OriginShifted -= ShiftOrigin;
            if (explorer != null) explorer.Impact -= Disturb;
            if (explorer != null) explorer.Footstep -= HearFootstep;
        }
    }

}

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
        public int FishCount { get; private set; }
        public int BirdCount { get; private set; }
        public int DeerCount { get; private set; }
        public int LivingCount { get { int count = 0; foreach (var actor in animals) if (actor.Life.IsAlive) count++; return count; } }

        public void Initialize(ForestAssets library, ForestWorld forest, FirstPersonExplorer player)
        {
            world = forest;
            explorer = player;
            assets = library;
            world.OriginShifted += ShiftOrigin;
            explorer.Impact += Disturb;
            for (int i = 0; i < 24; i++) Spawn(WildlifeKind.Trout, i);
            for (int i = 0; i < 7; i++) Spawn(WildlifeKind.Raven, i);
            for (int i = 0; i < 4; i++) Spawn(WildlifeKind.Deer, i);
        }

        private void Spawn(WildlifeKind kind, int index)
        {
            GameObject model = kind == WildlifeKind.Trout ? assets.Trout : kind == WildlifeKind.Raven ? assets.Raven : assets.Deer;
            if (model == null) return;
            var root = new GameObject(kind.ToString());
            root.transform.SetParent(transform, false);
            var visual = Instantiate(model, root.transform);
            assets.ApplyWildlifeMaterials(visual);
            var actor = root.AddComponent<WildlifeActor>();
            actor.Initialize(kind, index, visual.transform, world, explorer);
            animals.Add(actor);
            if (kind == WildlifeKind.Trout) FishCount++;
            else if (kind == WildlifeKind.Raven) BirdCount++;
            else DeerCount++;
        }

        private void Update()
        {
            if (world == null || Time.time < nextUpdate) return;
            nextUpdate = Time.time + 2;
            foreach (var actor in animals)
                if ((actor.transform.position - explorer.transform.position).sqrMagnitude > 180 * 180)
                    actor.Relocate();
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
        }
    }

}

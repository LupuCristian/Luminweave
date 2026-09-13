using UnityEngine;

namespace ForestExpedition.World
{
    public sealed class ForestAssets : ScriptableObject
    {
        public GameObject PineA;
        public GameObject PineB;
        public GameObject PineALod;
        public GameObject PineBLod;
        public GameObject Birch;
        public GameObject BirchLod;
        public GameObject RockA;
        public GameObject RockB;
        public GameObject Fern;
        public GameObject Grass;
        public GameObject Stick;
        public GameObject FallenLog;
        public GameObject Trout;
        public GameObject Raven;
        public GameObject Deer;
        public GameObject ExplorerBody;
        public GameObject Rifle;
        public Material[] WildlifeMaterials;
        public Material BarkMaterial;
        public Material NeedleMaterial;
        public Material BirchBarkMaterial;
        public Material BirchLeafMaterial;
        public Material RockMaterial;
        public Material FernMaterial;
        public Material GrassMaterial;
        public Material TerrainMaterial;
        public Material RippleMaterial;
        public TerrainLayer ForestFloor;
        public TerrainLayer Moss;
        public TerrainLayer Stone;

        public void ApplyWildlifeMaterials(GameObject model)
        {
            // Import remaps retain material slots, including eyes/hooves in a shared mesh.
            // Instances share the prepared materials and never allocate material copies.
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == null) continue;
                    foreach (var prepared in WildlifeMaterials)
                        if (prepared != null && slots[i].name == prepared.name) { slots[i] = prepared; break; }
                }
                renderer.sharedMaterials = slots;
            }
        }

        public Material ResolveMaterial(string partName, Material fallback)
        {
            string name = partName.ToLowerInvariant();
            if (name.Contains("birchleav")) return BirchLeafMaterial;
            if (name.Contains("birchbark")) return BirchBarkMaterial;
            if (name.Contains("needle") || name.Contains("twig") || name.Contains("leaf")) return NeedleMaterial;
            if (name.Contains("bark") || name.Contains("trunk") || name.Contains("wood")) return BarkMaterial;
            return fallback;
        }
    }
}

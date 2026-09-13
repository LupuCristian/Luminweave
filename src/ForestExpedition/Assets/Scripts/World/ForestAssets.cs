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

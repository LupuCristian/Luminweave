using System.Collections.Generic;
using UnityEngine;

namespace ForestExpedition.World
{
    public sealed class ForestAssets : ScriptableObject
    {
        private readonly Dictionary<GameObject, float> modelHeights = new Dictionary<GameObject, float>();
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
        public GameObject Rabbit;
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
        public TerrainLayer ForestLitter;

        public float ModelHeight(GameObject model)
        {
            if (modelHeights.TryGetValue(model, out float height)) return height;
            float minimum = float.MaxValue, maximum = float.MinValue;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                Bounds bounds = filter.sharedMesh.bounds;
                Matrix4x4 local = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
                    float y = local.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents, sign)).y;
                    minimum = Mathf.Min(minimum, y); maximum = Mathf.Max(maximum, y);
                }
            }
            height = maximum > minimum ? maximum - minimum : 1;
            modelHeights.Add(model, height);
            return height;
        }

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

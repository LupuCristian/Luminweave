using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ForestExpedition.World
{
    /// <summary>Owns the generated terrain/colliders for one cell; render assets remain shared.</summary>
    public sealed class TerrainChunk : MonoBehaviour
    {
        public Vector2Int Coordinate { get; private set; }
        public Terrain Terrain { get; private set; }
        public int TreeCount { get; private set; }
        private TerrainData data;

        public void Initialize(Vector2Int coordinate, WorldSettings settings, WorldSampler sampler,
            ForestAssets assets, Camera camera, double originX, double originZ)
        {
            Coordinate = coordinate;
            double baseX = (double)coordinate.x * settings.ChunkSize;
            double baseZ = (double)coordinate.y * settings.ChunkSize;
            transform.position = new Vector3((float)(baseX - originX), 0, (float)(baseZ - originZ));
            gameObject.name = "Forest tile " + coordinate.x + ", " + coordinate.y;
            BuildTerrain(settings, sampler, assets, baseX, baseZ);
            BuildVegetation(settings, sampler, assets, camera, baseX, baseZ);
        }

        private void BuildTerrain(WorldSettings settings, WorldSampler sampler, ForestAssets assets, double baseX, double baseZ)
        {
            int resolution = settings.HeightResolution;
            data = new TerrainData { name = gameObject.name, heightmapResolution = resolution,
                alphamapResolution = settings.TextureResolution, baseMapResolution = 256,
                size = new Vector3(settings.ChunkSize, settings.TerrainHeight, settings.ChunkSize) };
            var heights = sampler.SampleChunk(Coordinate.x, Coordinate.y, settings.ChunkSize,
                resolution, settings.TerrainBase, settings.TerrainHeight);
            data.SetHeights(0, 0, heights);
            data.terrainLayers = new[] { assets.ForestFloor, assets.Moss, assets.Stone, assets.ForestLitter };
            int textureResolution = settings.TextureResolution;
            var weights = new float[textureResolution, textureResolution, 4];
            for (int z = 0; z < textureResolution; z++)
                for (int x = 0; x < textureResolution; x++)
                {
                    double wx = baseX + x * settings.ChunkSize / (double)(textureResolution - 1);
                    double wz = baseZ + z * settings.ChunkSize / (double)(textureResolution - 1);
                    float h = sampler.Height(wx, wz);
                    float stone = Mathf.Clamp01((sampler.Slope(wx, wz) - 0.65f) * 1.4f);
                    stone = Mathf.Max(stone, Mathf.Clamp01((0.9f - h) * 0.65f));
                    float moss = Mathf.Clamp01((float)sampler.Noise(wx * 0.053, wz * 0.053, 801) * 1.4f - 0.35f) * (1 - stone) * 0.12f;
                    float cover = Mathf.SmoothStep(0, 1, Mathf.Clamp01((float)sampler.Noise(wx * 0.047, wz * 0.047, 809) * 3.5f - 0.85f
                        + (sampler.ForestDensity(wx, wz) - 0.42f) * 0.45f));
                    float litter = (1 - stone - moss) * cover;
                    weights[z, x, 0] = 1 - stone - moss - litter;
                    weights[z, x, 1] = moss;
                    weights[z, x, 2] = stone;
                    weights[z, x, 3] = litter;
                }
            data.SetAlphamaps(0, 0, weights);
            GameObject ground = Terrain.CreateTerrainGameObject(data);
            ground.name = "Ground";
            ground.transform.SetParent(transform, false);
            ground.transform.localPosition = Vector3.up * settings.TerrainBase;
            Terrain = ground.GetComponent<Terrain>();
            Terrain.materialTemplate = assets.TerrainMaterial;
            Terrain.drawInstanced = true;
            Terrain.heightmapPixelError = 1f;
            Terrain.basemapDistance = 260;
            Terrain.shadowCastingMode = ShadowCastingMode.On;
            Terrain.allowAutoConnect = true;
            Terrain.groupingID = 1;
            Terrain.Flush();
        }

        private void BuildVegetation(WorldSettings settings, WorldSampler sampler, ForestAssets assets, Camera camera,
            double baseX, double baseZ)
        {
            var pineA = new List<Matrix4x4>();
            var pineB = new List<Matrix4x4>();
            var birch = new List<Matrix4x4>();
            var rocksA = new List<Matrix4x4>();
            var rocksB = new List<Matrix4x4>();
            var ferns = new List<Matrix4x4>();
            var grass = new List<Matrix4x4>();
            var closeGrass = new List<Matrix4x4>();
            var treeResponses = new List<TreeResponse>();
            int cells = Mathf.RoundToInt(settings.ChunkSize / settings.TreeSpacing);
            float step = settings.ChunkSize / (float)cells;
            for (int z = 0; z < cells; z++)
                for (int x = 0; x < cells; x++)
                {
                    int gx = Coordinate.x * cells + x, gz = Coordinate.y * cells + z;
                    double wx = baseX + (x + 0.12 + sampler.Random01(gx, gz, 109) * 0.76) * step;
                    double wz = baseZ + (z + 0.12 + sampler.Random01(gx, gz, 119) * 0.76) * step;
                    float h = sampler.Height(wx, wz);
                    if (h < 1.2f || sampler.Slope(wx, wz) > 0.72f) continue;
                    if (sampler.Random01(gx, gz, 181) > sampler.ForestDensity(wx, wz)) continue;
                    if ((wx - 31) * (wx - 31) + (wz + 19) * (wz + 19) < 20) continue;
                    Vector3 point = new Vector3((float)(wx - baseX), h - 0.08f, (float)(wz - baseZ));
                    float scale = 0.72f + sampler.Random01(gx, gz, 191) * 0.66f;
                    Quaternion rotation = Quaternion.Euler(sampler.Random01(gx, gz, 193) * 3 - 1.5f,
                        sampler.Random01(gx, gz, 199) * 360, sampler.Random01(gx, gz, 197) * 3 - 1.5f);
                    float species = sampler.Random01(gx, gz, 211);
                    bool broadleaf = assets.Birch != null && species < 0.24f;
                    (broadleaf ? birch : species < 0.64f ? pineA : pineB).Add(Matrix4x4.TRS(point, rotation, Vector3.one * scale));
                    AddTreeResponse(broadleaf ? assets.Birch : species < 0.64f ? assets.PineA : assets.PineB,
                        point, rotation, scale, broadleaf, assets, treeResponses);
                }

            // Young trees break up the uniform mature canopy and retain the same damage/physics contract.
            for (int i = 0; i < 18; i++)
            {
                int gx = Coordinate.x * 31 + i, gz = Coordinate.y * 37 - i;
                double wx = baseX + sampler.Random01(gx, gz, 227) * settings.ChunkSize;
                double wz = baseZ + sampler.Random01(gx, gz, 229) * settings.ChunkSize;
                float h = sampler.Height(wx, wz);
                if (h < 1.2f || sampler.Slope(wx, wz) > 0.55f) continue;
                Vector3 point = new Vector3((float)(wx - baseX), h - 0.04f, (float)(wz - baseZ));
                bool crowded = false;
                foreach (TreeResponse established in treeResponses)
                    if ((established.transform.localPosition - point).sqrMagnitude < 1.8f * 1.8f) { crowded = true; break; }
                if (crowded) continue;
                float size = 0.19f + sampler.Random01(gx, gz, 233) * 0.18f;
                Quaternion orientation = Quaternion.Euler(0, sampler.Random01(gx, gz, 239) * 360, 0);
                pineA.Add(Matrix4x4.TRS(point, orientation, Vector3.one * size));
                AddTreeResponse(assets.PineA, point, orientation, size, false, assets, treeResponses);
            }

            for (int i = 0; i < 32; i++)
            {
                int hashX = Coordinate.x * 23 + i, hashZ = Coordinate.y * 29 - i;
                double wx = baseX + sampler.Random01(hashX, hashZ, 503) * settings.ChunkSize;
                double wz = baseZ + sampler.Random01(hashX, hashZ, 509) * settings.ChunkSize;
                float h = sampler.Height(wx, wz);
                if (i >= 18 && h > 2.0f) continue;
                float scale = (i < 18 ? 0.35f : 0.12f) + sampler.Random01(hashX, hashZ, 521) * (i < 18 ? 1.15f : 0.6f);
                if (h < -0.3f) scale *= 0.5f;
                Vector3 point = new Vector3((float)(wx - baseX), h - scale * 0.11f, (float)(wz - baseZ));
                // Keep the boulder mesh and its collider clear of established tree roots.
                // The imported rocks fit within a two-metre horizontal radius before scaling.
                float rootClearance = 2f * scale + 0.4f;
                bool overlapsTree = false;
                foreach (TreeResponse tree in treeResponses)
                {
                    Vector3 offset = tree.transform.localPosition - point;
                    if (offset.x * offset.x + offset.z * offset.z >= rootClearance * rootClearance) continue;
                    overlapsTree = true;
                    break;
                }
                if (overlapsTree) continue;
                Matrix4x4 matrix = Matrix4x4.TRS(point, Quaternion.Euler(0, sampler.Random01(hashX, hashZ, 523) * 360, 0),
                    new Vector3(scale, scale * 0.8f, scale));
                (i % 2 == 0 ? rocksA : rocksB).Add(matrix);
                AddSolidModel(i % 2 == 0 ? assets.RockA : assets.RockB, matrix, "Mossy stone");
            }

            int grassCells = Mathf.RoundToInt(settings.ChunkSize / settings.GrassSpacing);
            float grassStep = settings.ChunkSize / (float)grassCells;
            for (int z = 0; z < grassCells; z++)
                for (int x = 0; x < grassCells; x++)
                {
                    int gx = Coordinate.x * grassCells + x, gz = Coordinate.y * grassCells + z;
                    double wx = baseX + (x + sampler.Random01(gx, gz, 701)) * grassStep;
                    double wz = baseZ + (z + sampler.Random01(gx, gz, 709)) * grassStep;
                    float h = sampler.Height(wx, wz);
                    if (h < 0.12f || sampler.Slope(wx, wz) > 0.8f || sampler.Random01(gx, gz, 719) > 0.7f) continue;
                    Vector3 position = new Vector3((float)(wx - baseX), h - 0.035f, (float)(wz - baseZ));
                    Quaternion rotation = Quaternion.Euler(0, sampler.Random01(gx, gz, 727) * 360, 0);
                    bool fern = sampler.Random01(gx, gz, 733) > 0.68f;
                    float scale = fern ? 1.2f + sampler.Random01(gx, gz, 739) * 1.25f : 2.0f + sampler.Random01(gx, gz, 743) * 2.3f;
                    (fern ? ferns : grass).Add(Matrix4x4.TRS(position, rotation, Vector3.one * scale));
                    if (fern)
                    {
                        for (int frond = 0; frond < 2; frond++)
                        {
                            uint salt = (uint)(811 + frond * 17);
                            float angle = sampler.Random01(gx, gz, salt) * Mathf.PI * 2;
                            double fx = wx + Mathf.Cos(angle) * 0.65f, fz = wz + Mathf.Sin(angle) * 0.65f;
                            float fh = sampler.Height(fx, fz);
                            if (fh < 0.2f) continue;
                            ferns.Add(Matrix4x4.TRS(new Vector3((float)(fx - baseX), fh - 0.03f, (float)(fz - baseZ)),
                                Quaternion.Euler(0, angle * Mathf.Rad2Deg, 0), Vector3.one * (1.1f + sampler.Random01(gx, gz, salt + 1))));
                        }
                        continue;
                    }
                    for (int tuft = 0; tuft < 9; tuft++)
                    {
                        uint salt = (uint)(907 + tuft * 23);
                        float angle = sampler.Random01(gx, gz, salt) * Mathf.PI * 2;
                        float radius = 0.2f + sampler.Random01(gx, gz, salt + 1) * 0.85f;
                        double tuftX = wx + Mathf.Cos(angle) * radius, tuftZ = wz + Mathf.Sin(angle) * radius;
                        float tuftHeight = sampler.Height(tuftX, tuftZ);
                        if (tuftHeight < 0.08f) continue;
                        Vector3 tuftPosition = new Vector3((float)(tuftX - baseX), tuftHeight - 0.03f, (float)(tuftZ - baseZ));
                        float tuftScale = 1.9f + sampler.Random01(gx, gz, salt + 2) * 2.4f;
                        closeGrass.Add(Matrix4x4.TRS(tuftPosition, Quaternion.Euler(0, angle * Mathf.Rad2Deg, 0), Vector3.one * tuftScale));
                    }
                }

            var canopy = gameObject.AddComponent<VegetationBatch>();
            canopy.Initialize(camera, 115, settings.ChunkSize, 0, true, 0.2f);
            canopy.Add(assets.PineA, pineA, assets, assets.BarkMaterial, true);
            canopy.Add(assets.PineB, pineB, assets, assets.BarkMaterial, true);
            canopy.Add(assets.Birch, birch, assets, assets.BirchBarkMaterial, true);
            var distantCanopy = gameObject.AddComponent<VegetationBatch>();
            distantCanopy.Initialize(camera, 425, settings.ChunkSize, 115, true);
            distantCanopy.Add(assets.PineALod != null ? assets.PineALod : assets.PineA, pineA, assets, assets.BarkMaterial, true);
            distantCanopy.Add(assets.PineBLod != null ? assets.PineBLod : assets.PineB, pineB, assets, assets.BarkMaterial, true);
            distantCanopy.Add(assets.BirchLod != null ? assets.BirchLod : assets.Birch, birch, assets, assets.BirchBarkMaterial, true);
            foreach (var response in treeResponses) response.BindBatches(canopy, distantCanopy);
            var stones = gameObject.AddComponent<VegetationBatch>();
            stones.Initialize(camera, 220, settings.ChunkSize);
            stones.Add(assets.RockA, rocksA, assets, assets.RockMaterial, true);
            stones.Add(assets.RockB, rocksB, assets, assets.RockMaterial, true);
            var understory = gameObject.AddComponent<VegetationBatch>();
            understory.Initialize(camera, 105, settings.ChunkSize, 0, true, 1.8f);
            understory.Add(assets.Fern, ferns, assets, assets.FernMaterial, true);
            understory.Add(assets.Grass, grass, assets, assets.GrassMaterial, false);
            var nearbyPlants = gameObject.AddComponent<VegetationBatch>();
            nearbyPlants.Initialize(camera, 65, settings.ChunkSize, 0, true, 2.2f);
            nearbyPlants.Add(assets.Grass, closeGrass, assets, assets.GrassMaterial, false);

            if (assets.FallenLog != null)
            {
                var logs = new List<Matrix4x4>();
                for (int i = 0; i < 3; i++)
                {
                    double wx = baseX + sampler.Random01(Coordinate.x + i, Coordinate.y, 1901) * settings.ChunkSize;
                    double wz = baseZ + sampler.Random01(Coordinate.x, Coordinate.y + i, 1907) * settings.ChunkSize;
                    float h = sampler.Height(wx, wz);
                    if (h < 1f || sampler.Slope(wx, wz) > 0.25f) continue;
                    Matrix4x4 placement = Matrix4x4.TRS(new Vector3((float)(wx - baseX), h - 0.1f, (float)(wz - baseZ)),
                        Quaternion.Euler(0, sampler.Random01(Coordinate.x + i, Coordinate.y, 1913) * 360, 0), Vector3.one);
                    logs.Add(placement);
                    AddSolidModel(assets.FallenLog, placement, "Fallen log");
                }
                stones.Add(assets.FallenLog, logs, assets, assets.BarkMaterial, true);
            }
        }

        private void AddTreeResponse(GameObject model, Vector3 point, Quaternion orientation, float size,
            bool broadleaf, ForestAssets assets, List<TreeResponse> responses)
        {
            var trunk = new GameObject(size < 0.45f ? "Young tree trunk" : "Tree trunk");
            trunk.transform.SetParent(transform, false);
            trunk.transform.localPosition = point;
            var collider = trunk.AddComponent<CapsuleCollider>();
            collider.radius = 0.25f * size;
            collider.height = assets.ModelHeight(model) * size * 0.92f;
            collider.center = Vector3.up * collider.height * 0.5f;
            var response = trunk.AddComponent<TreeResponse>();
            response.Initialize(assets, model, point, orientation, size, broadleaf);
            responses.Add(response);
            TreeCount++;
        }

        private void AddSolidModel(GameObject model, Matrix4x4 placement, string label)
        {
            if (model == null) return;
            var root = new GameObject(label).transform;
            root.SetParent(transform, false);
            root.localPosition = placement.GetColumn(3);
            root.localRotation = placement.rotation;
            root.localScale = placement.lossyScale;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                Matrix4x4 part = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var shape = new GameObject(filter.name + " collision").transform;
                shape.SetParent(root, false);
                shape.localPosition = part.GetColumn(3);
                shape.localRotation = part.rotation;
                shape.localScale = part.lossyScale;
                shape.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            }
        }

        private void OnDestroy()
        {
            if (data != null) Destroy(data);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ForestExpedition.World
{
    /// <summary>Owns the generated terrain/colliders for one cell; render assets remain shared.</summary>
    public sealed class TerrainChunk : MonoBehaviour
    {
        public const float RootContactBand = 0.075f;
        public Vector2Int Coordinate { get; private set; }
        public Terrain Terrain { get; private set; }
        public int TreeCount { get; private set; }
        public int RegenerationCount { get; private set; }
        public int UnderstoryInstanceCount { get; private set; }
        private TerrainData data;
        private float[,] groundHeights;
        private float groundBase, groundRange;
        private double groundStep, groundX, groundZ;
        private readonly Dictionary<GameObject, Mesh> treeCollisionMeshes = new Dictionary<GameObject, Mesh>();
        private readonly Dictionary<GameObject, Vector3[]> treeRootVertices = new Dictionary<GameObject, Vector3[]>();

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
            groundHeights = heights; groundBase = settings.TerrainBase; groundRange = settings.TerrainHeight;
            groundStep = settings.ChunkSize / (double)(resolution - 1); groundX = baseX; groundZ = baseZ;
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
                    float slope = sampler.Slope(wx, wz);
                    float exposure = Mathf.SmoothStep(0, 1, Mathf.Clamp01((slope - 0.45f) / 0.85f));
                    // Steep banks expose soil with intermittent mineral deposits, not a solid
                    // carpet of pale beach gravel. Elevation bands follow the actual hillside;
                    // broad along-bank changes break them without inventing geometric ledges.
                    float deposit = (float)sampler.Noise(wx * 0.018, wz * 0.018, 821);
                    float strata = (float)sampler.Noise(h * 0.24, wz * 0.014, 823);
                    float mineral = Mathf.SmoothStep(0, 1, Mathf.Clamp01((strata * 0.72f + deposit * 0.28f - 0.36f) * 3.6f));
                    float stone = exposure * Mathf.Lerp(0.07f, 0.78f, mineral);
                    float waterline = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01((h + 0.15f) / 1.45f));
                    stone = Mathf.Max(stone, waterline * Mathf.Lerp(0.66f, 0.92f, deposit));
                    float riverbed = Mathf.Clamp01((-h - 0.15f) / 0.65f);
                    stone = Mathf.Lerp(stone, 0.96f, riverbed);
                    float remainder = 1 - stone;
                    float settledCover = (1 - exposure) * (1 - waterline);
                    float moss = Mathf.Clamp01((float)sampler.Noise(wx * 0.053, wz * 0.053, 801) * 1.4f - 0.35f)
                        * remainder * 0.12f * settledCover;
                    float cover = Mathf.SmoothStep(0, 1, Mathf.Clamp01((float)sampler.Noise(wx * 0.047, wz * 0.047, 809) * 3.5f - 0.85f
                        + (sampler.ForestDensity(wx, wz) - 0.42f) * 0.45f));
                    float litter = (remainder - moss) * cover * settledCover;
                    weights[z, x, 0] = remainder - moss - litter;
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
            var logs = new List<Matrix4x4>();
            var treeResponses = new List<TreeResponse>();
            // Keep the historical exclusion decisions independently of newer tree grounding
            // and glade culling, which must not reveal a previously rejected boulder.
            var rockExclusionRoots = new List<Vector3>();
            var originalDensity = new WorldSampler(sampler.Seed);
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
                    float selection = sampler.Random01(gx, gz, 181);
                    if (selection > originalDensity.ForestDensity(wx, wz)) continue;
                    if ((wx - 31) * (wx - 31) + (wz + 19) * (wz + 19) < 20) continue;
                    rockExclusionRoots.Add(new Vector3((float)(wx - baseX), h - 0.08f, (float)(wz - baseZ)));
                    if (selection > sampler.ForestDensity(wx, wz)) continue;
                    float scale = 0.72f + sampler.Random01(gx, gz, 191) * 0.66f;
                    Quaternion rotation = Quaternion.Euler(sampler.Random01(gx, gz, 193) * 3 - 1.5f,
                        sampler.Random01(gx, gz, 199) * 360, sampler.Random01(gx, gz, 197) * 3 - 1.5f);
                    float species = sampler.Random01(gx, gz, 211);
                    bool broadleaf = assets.Birch != null && species < 0.24f;
                    GameObject treeModel = broadleaf ? assets.Birch : species < 0.64f ? assets.PineA : assets.PineB;
                    if (!TryGroundTree(treeModel, rotation, scale, sampler, wx, wz, out Vector3 point)) continue;
                    (broadleaf ? birch : species < 0.64f ? pineA : pineB).Add(Matrix4x4.TRS(point, rotation, Vector3.one * scale));
                    AddTreeResponse(treeModel, point, rotation, scale, broadleaf, assets, treeResponses);
                }

            // Young trees break up the uniform mature canopy and retain the same damage/physics contract.
            for (int i = 0; i < 18; i++)
            {
                int gx = Coordinate.x * 31 + i, gz = Coordinate.y * 37 - i;
                double wx = baseX + sampler.Random01(gx, gz, 227) * settings.ChunkSize;
                double wz = baseZ + sampler.Random01(gx, gz, 229) * settings.ChunkSize;
                float h = sampler.Height(wx, wz);
                if (h < 1.2f || sampler.Slope(wx, wz) > 0.55f) continue;
                Vector3 originalPoint = new Vector3((float)(wx - baseX), h - 0.04f, (float)(wz - baseZ));
                bool originallyCrowded = false;
                foreach (Vector3 established in rockExclusionRoots)
                    if ((established - originalPoint).sqrMagnitude < 1.8f * 1.8f) { originallyCrowded = true; break; }
                if (originallyCrowded) continue;
                rockExclusionRoots.Add(originalPoint);
                if (sampler.Random01(gx, gz, 2467) < sampler.ShoreGlade(wx, wz)) continue;
                float size = 0.19f + sampler.Random01(gx, gz, 233) * 0.18f;
                Quaternion orientation = Quaternion.Euler(0, sampler.Random01(gx, gz, 239) * 360, 0);
                if (!TryGroundTree(assets.PineA, orientation, size, sampler, wx, wz, out Vector3 point)) continue;
                bool crowded = false;
                foreach (TreeResponse established in treeResponses)
                    if ((established.transform.localPosition - point).sqrMagnitude < 1.8f * 1.8f) { crowded = true; break; }
                if (crowded) continue;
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
                if (sampler.IsReservedGround(wx, wz, rootClearance)) continue;
                bool overlapsTree = false;
                foreach (Vector3 root in rockExclusionRoots)
                {
                    Vector3 offset = root - point;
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
                    float cover = UnderstoryCover(sampler, wx, wz);
                    float glade = sampler.ShoreGlade(wx, wz);
                    bool passage = PassageDistance(sampler, wx, wz) < 2.1f;
                    float density = (passage ? 0.17f : 0.32f + cover * 0.58f) * Mathf.Lerp(1, 0.18f, glade);
                    if (h < 0.16f || sampler.Slope(wx, wz) > 0.8f || sampler.Random01(gx, gz, 719) > density
                        || sampler.IsReservedGround(wx, wz, 1.1f)) continue;
                    Vector3 position = new Vector3((float)(wx - baseX), h - 0.035f, (float)(wz - baseZ));
                    Quaternion rotation = Quaternion.Euler(0, sampler.Random01(gx, gz, 727) * 360, 0);
                    bool fern = !passage && glade < 0.35f && h > 0.35f && sampler.Random01(gx, gz, 733) < 0.28f + cover * 0.52f;
                    float scale = fern ? 1.5f + cover * 1.15f + sampler.Random01(gx, gz, 739) * 0.75f
                        : passage || glade > 0.5f ? 1.2f + sampler.Random01(gx, gz, 743) * 0.8f : 1.9f + cover * 0.5f + sampler.Random01(gx, gz, 743) * 1.5f;
                    (fern ? ferns : grass).Add(Matrix4x4.TRS(position, rotation, Vector3.one * scale));
                    if (fern)
                    {
                        int companions = cover > 0.58f ? 4 : 2;
                        for (int frond = 0; frond < companions; frond++)
                        {
                            uint salt = (uint)(811 + frond * 17);
                            float angle = sampler.Random01(gx, gz, salt) * Mathf.PI * 2;
                            float radius = 0.45f + sampler.Random01(gx, gz, salt + 2) * 0.65f;
                            double fx = wx + Mathf.Cos(angle) * radius, fz = wz + Mathf.Sin(angle) * radius;
                            float fh = sampler.Height(fx, fz);
                            if (fh < 0.25f || sampler.Slope(fx, fz) > 0.8f || sampler.ShoreGlade(fx, fz) > 0.35f || PassageDistance(sampler, fx, fz) < 2.1f
                                || sampler.IsReservedGround(fx, fz, 1.1f)) continue;
                            ferns.Add(Matrix4x4.TRS(new Vector3((float)(fx - baseX), fh - 0.03f, (float)(fz - baseZ)),
                                Quaternion.Euler(0, angle * Mathf.Rad2Deg, 0), Vector3.one * (1.4f + cover + sampler.Random01(gx, gz, salt + 1) * 0.7f)));
                        }
                        continue;
                    }
                    // Broader fern patches supply visible cover; fewer small
                    // grass duplicates keep the instanced ground-mesh budget bounded.
                    int tufts = passage || glade > 0.5f ? 1 : 1 + Mathf.FloorToInt(cover * 2);
                    for (int tuft = 0; tuft < tufts; tuft++)
                    {
                        uint salt = (uint)(907 + tuft * 23);
                        float angle = sampler.Random01(gx, gz, salt) * Mathf.PI * 2;
                        float radius = 0.2f + sampler.Random01(gx, gz, salt + 1) * 0.85f;
                        double tuftX = wx + Mathf.Cos(angle) * radius, tuftZ = wz + Mathf.Sin(angle) * radius;
                        float tuftHeight = sampler.Height(tuftX, tuftZ);
                        if (tuftHeight < 0.12f || sampler.Slope(tuftX, tuftZ) > 0.8f
                            || sampler.IsReservedGround(tuftX, tuftZ, 0.35f)) continue;
                        Vector3 tuftPosition = new Vector3((float)(tuftX - baseX), tuftHeight - 0.03f, (float)(tuftZ - baseZ));
                        float tuftScale = passage ? 1.2f + sampler.Random01(gx, gz, salt + 2) * 0.6f
                            : 1.8f + sampler.Random01(gx, gz, salt + 2) * 1.7f;
                        closeGrass.Add(Matrix4x4.TRS(tuftPosition, Quaternion.Euler(0, angle * Mathf.Rad2Deg, 0), Vector3.one * tuftScale));
                    }
                }
            UnderstoryInstanceCount = ferns.Count + grass.Count + closeGrass.Count;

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
            // Keep this after every established solid placement: additional
            // trees must not alter the existing rock/log rejection decisions.
            BuildRegeneration(settings, sampler, assets, camera, baseX, baseZ, treeResponses, rocksA, rocksB, logs);
        }

        private static float UnderstoryCover(WorldSampler sampler, double x, double z)
        {
            float patch = Mathf.Clamp01(((float)sampler.Noise(x * 0.037, z * 0.037, 2609) - 0.28f) * 2.1f);
            return Mathf.SmoothStep(0, 1, patch) * Mathf.Lerp(0.7f, 1, sampler.ForestDensity(x, z));
        }

        private static float PassageDistance(WorldSampler sampler, double x, double z)
        {
            double offset = sampler.RiverHalfWidth(z) + 22 + System.Math.Sin(z * 0.027) * 1.7
                + (sampler.Noise(z * 0.015, 2.7, 2701) - 0.5) * 1.6;
            return (float)System.Math.Abs(System.Math.Abs(x - sampler.RiverCenter(z)) - offset);
        }

        private void BuildRegeneration(WorldSettings settings, WorldSampler sampler, ForestAssets assets, Camera camera,
            double baseX, double baseZ, List<TreeResponse> established, List<Matrix4x4> rocksA,
            List<Matrix4x4> rocksB, List<Matrix4x4> logs)
        {
            const int maximumTrees = 200;
            int cells = Mathf.Max(1, Mathf.RoundToInt(settings.ChunkSize / 9.6f));
            float step = settings.ChunkSize / (float)cells;
            var pines = new List<Matrix4x4>(); var birches = new List<Matrix4x4>();
            var responses = new List<TreeResponse>(maximumTrees);
            Bounds rockA = ModelBounds(assets.RockA), rockB = ModelBounds(assets.RockB), logBounds = ModelBounds(assets.FallenLog);
            Bounds pineBounds = ModelBounds(assets.PineA), birchBounds = ModelBounds(assets.Birch);
            float pineHeight = assets.ModelHeight(assets.PineA);
            float birchHeight = assets.Birch != null ? assets.ModelHeight(assets.Birch) : pineHeight;
            var patches = new int[cells * cells];
            for (int i = 0; i < patches.Length; i++) patches[i] = i;
            // A row-major hard cap leaves the last rows barren on fertile tiles.
            // Shuffle stable patch identities so every part of the tile competes
            // for the bounded budget without changing established solid anchors.
            for (int i = patches.Length - 1; i > 0; i--)
            {
                int other = Mathf.Min(i, Mathf.FloorToInt(sampler.Random01(Coordinate.x, Coordinate.y, (uint)(2251 + i)) * (i + 1)));
                int patch = patches[i]; patches[i] = patches[other]; patches[other] = patch;
            }
            for (int patch = 0; patch < patches.Length && responses.Count < maximumTrees; patch++)
            {
                int x = patches[patch] % cells, z = patches[patch] / cells;
                int gx = Coordinate.x * cells + x, gz = Coordinate.y * cells + z;
                double centerX = baseX + (x + 0.45 + sampler.Random01(gx, gz, 2203) * 0.1) * step;
                double centerZ = baseZ + (z + 0.45 + sampler.Random01(gx, gz, 2207) * 0.1) * step;
                float cover = UnderstoryCover(sampler, centerX, centerZ);
                if (sampler.Random01(gx, gz, 2213) > 0.62f + cover * 0.32f) continue;
                float bearing = sampler.Random01(gx, gz, 2219) * 360;
                int members = sampler.Random01(gx, gz, 2217) < 0.5f ? 3 : 4;
                for (int member = 0; member < members && responses.Count < maximumTrees; member++)
                {
                    int hx = gx * 17 + member, hz = gz * 19 - member;
                    float angle = (bearing + member * 137.508f) * Mathf.Deg2Rad;
                    float distance = 0.6f + Mathf.Sqrt(sampler.Random01(hx, hz, 2221)) * 1.6f;
                    double wx = centerX + Mathf.Cos(angle) * distance, wz = centerZ + Mathf.Sin(angle) * distance;
                    float height = sampler.Height(wx, wz);
                    if (height < 1.2f || sampler.Slope(wx, wz) > 0.55f || sampler.Random01(hx, hz, 2473) < sampler.ShoreGlade(wx, wz)) continue;
                    bool broadleaf = assets.Birch != null && sampler.Random01(gx, gz, 2227) < 0.25f;
                    float desiredHeight = 2.5f + sampler.Random01(hx, hz, 2237) * 2.5f;
                    float size = desiredHeight / Mathf.Max(0.1f, broadleaf ? birchHeight : pineHeight);
                    Bounds canopy = broadleaf ? birchBounds : pineBounds;
                    float footprint = Mathf.Max(Mathf.Abs(canopy.center.x) + canopy.extents.x,
                        Mathf.Abs(canopy.center.z) + canopy.extents.z) * size;
                    if (PassageDistance(sampler, wx, wz) < 2.1f + footprint || sampler.IsReservedGround(wx, wz, footprint)) continue;
                    Quaternion rotation = Quaternion.Euler(0, sampler.Random01(hx, hz, 2239) * 360, 0);
                    GameObject treeModel = broadleaf ? assets.Birch : assets.PineA;
                    if (!TryGroundTree(treeModel, rotation, size, sampler, wx, wz, out Vector3 point)) continue;
                    if (NearTrees(established, point, 1.8f) || NearTrees(responses, point, 1.25f)
                        || NearSolids(rocksA, rockA, point, footprint) || NearSolids(rocksB, rockB, point, footprint)
                        || NearSolids(logs, logBounds, point, footprint)) continue;
                    (broadleaf ? birches : pines).Add(Matrix4x4.TRS(point, rotation, Vector3.one * size));
                    AddTreeResponse(treeModel, point, rotation, size, broadleaf, assets, responses);
                }
            }
            RegenerationCount = responses.Count;
            if (responses.Count == 0) return;
            var near = gameObject.AddComponent<VegetationBatch>();
            near.Initialize(camera, 28, settings.ChunkSize, 0, true, 0.25f);
            near.Add(assets.PineA, pines, assets, assets.BarkMaterial, true);
            near.Add(assets.Birch, birches, assets, assets.BirchBarkMaterial, true);
            var far = gameObject.AddComponent<VegetationBatch>();
            far.Initialize(camera, 110, settings.ChunkSize, 28, true);
            far.Add(assets.PineALod != null ? assets.PineALod : assets.PineA, pines, assets, assets.BarkMaterial, true);
            far.Add(assets.BirchLod != null ? assets.BirchLod : assets.Birch, birches, assets, assets.BirchBarkMaterial, true);
            foreach (TreeResponse response in responses) response.BindBatches(near, far);
        }

        private static bool NearTrees(List<TreeResponse> trees, Vector3 point, float radius)
        {
            foreach (TreeResponse tree in trees)
            {
                Vector3 offset = tree.transform.localPosition - point;
                if (offset.x * offset.x + offset.z * offset.z < radius * radius) return true;
            }
            return false;
        }

        private static Bounds ModelBounds(GameObject model)
        {
            var result = new Bounds(); bool first = true;
            if (model == null) return result;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                Bounds bounds = filter.sharedMesh.bounds;
                Matrix4x4 part = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
                    Vector3 vertex = part.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents, sign));
                    if (first) { result = new Bounds(vertex, Vector3.zero); first = false; } else result.Encapsulate(vertex);
                }
            }
            return result;
        }

        private static bool NearSolids(List<Matrix4x4> placements, Bounds source, Vector3 point, float radius)
        {
            foreach (Matrix4x4 placement in placements)
            {
                Vector3 center = placement.MultiplyPoint3x4(source.center), extent = source.extents;
                float halfX = Mathf.Abs(placement.m00) * extent.x + Mathf.Abs(placement.m01) * extent.y + Mathf.Abs(placement.m02) * extent.z;
                float halfZ = Mathf.Abs(placement.m20) * extent.x + Mathf.Abs(placement.m21) * extent.y + Mathf.Abs(placement.m22) * extent.z;
                float dx = Mathf.Max(0, Mathf.Abs(point.x - center.x) - halfX), dz = Mathf.Max(0, Mathf.Abs(point.z - center.z) - halfZ);
                if (dx * dx + dz * dz < radius * radius) return true;
            }
            return false;
        }

        private bool TryGroundTree(GameObject model, Quaternion orientation, float size, WorldSampler sampler,
            double x, double z, out Vector3 point)
        {
            point = default;
            if (!treeRootVertices.TryGetValue(model, out Vector3[] roots))
            {
                Vector3[] vertices = TreeCollisionMesh(model).vertices;
                float lowest = float.MaxValue;
                foreach (Vector3 vertex in vertices) lowest = Mathf.Min(lowest, vertex.y);
                var basal = new List<Vector3>();
                foreach (Vector3 vertex in vertices)
                    if (vertex.y <= lowest + RootContactBand) basal.Add(vertex);
                if (basal.Count < 3) throw new System.InvalidOperationException("Tree bark has no usable basal support: " + model.name);
                roots = basal.ToArray(); treeRootVertices.Add(model, roots);
            }
            float minimum = float.MaxValue, maximum = float.MinValue, radius = 0;
            foreach (Vector3 vertex in roots)
            {
                Vector3 offset = orientation * (vertex * size);
                float ground = GroundSupportHeight(sampler, x + offset.x, z + offset.z);
                if (ground < 0.25f) return false;
                float required = ground - offset.y;
                minimum = Mathf.Min(minimum, required); maximum = Mathf.Max(maximum, required);
                radius = Mathf.Max(radius, new Vector2(vertex.x, vertex.z).magnitude * size);
            }
            // Sink the complete basal footprint just into the soil. A slope that would bury
            // too much root flare is rejected instead of tilting the trunk or leaving roots airborne.
            if (maximum - minimum > Mathf.Clamp(radius * 0.55f, 0.08f, 0.40f)) return false;
            point = new Vector3((float)(x - groundX), minimum - 0.015f, (float)(z - groundZ));
            return true;
        }

        private float GroundSupportHeight(WorldSampler sampler, double x, double z)
        {
            double gridX = (x - groundX) / groundStep, gridZ = (z - groundZ) / groundStep;
            int ix = (int)System.Math.Floor(gridX), iz = (int)System.Math.Floor(gridZ);
            float tx = (float)(gridX - ix), tz = (float)(gridZ - iz);
            float a = GroundVertex(sampler, ix, iz), b = GroundVertex(sampler, ix + 1, iz);
            float c = GroundVertex(sampler, ix, iz + 1), d = GroundVertex(sampler, ix + 1, iz + 1);
            // Unity's collision/render heightfields may split a saddle cell on either diagonal.
            // Their lower envelope keeps roots supported by both without per-tree physics queries.
            float forward = tx >= tz ? a + (b - a) * tx + (d - b) * tz : a + (d - c) * tx + (c - a) * tz;
            float backward = tx + tz <= 1 ? a + (b - a) * tx + (c - a) * tz
                : d + (c - d) * (1 - tx) + (b - d) * (1 - tz);
            return Mathf.Min(forward, backward);
        }

        private float GroundVertex(WorldSampler sampler, int x, int z)
        {
            if (x >= 0 && z >= 0 && x < groundHeights.GetLength(1) && z < groundHeights.GetLength(0))
                return groundBase + groundHeights[z, x] * groundRange;
            // Footprints can cross a tile edge before the adjacent tile exists. Sampling its
            // exact global grid vertex preserves placement regardless of streaming order.
            return sampler.Height(groundX + x * groundStep, groundZ + z * groundStep);
        }

        private Mesh TreeCollisionMesh(GameObject model)
        {
            if (treeCollisionMeshes.TryGetValue(model, out Mesh surface)) return surface;
            var parts = new List<CombineInstance>();
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.name.IndexOf("Bark", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!filter.sharedMesh.isReadable) throw new System.InvalidOperationException("Standing tree bark must be readable for its collision surface: " + model.name);
                Matrix4x4 part = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int submesh = 0; submesh < filter.sharedMesh.subMeshCount; submesh++)
                    parts.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = submesh, transform = part });
            }
            if (parts.Count == 0) throw new System.InvalidOperationException("Tree model has no bark collision surface: " + model.name);
            surface = new Mesh { name = model.name + " standing bark collision", indexFormat = IndexFormat.UInt32 };
            surface.CombineMeshes(parts.ToArray(), true, true); treeCollisionMeshes.Add(model, surface);
            return surface;
        }

        private void AddTreeResponse(GameObject model, Vector3 point, Quaternion orientation, float size,
            bool broadleaf, ForestAssets assets, List<TreeResponse> responses)
        {
            var trunk = new GameObject(size < 0.45f ? "Young tree trunk" : "Tree trunk");
            trunk.transform.SetParent(transform, false);
            trunk.transform.localPosition = point;
            trunk.transform.localRotation = orientation;
            trunk.transform.localScale = Vector3.one * size;
            // The same placement/part matrices drive rendering and this shared
            // static surface, including the flared roots and leaning trunk.
            trunk.AddComponent<MeshCollider>().sharedMesh = TreeCollisionMesh(model);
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
            foreach (Mesh surface in treeCollisionMeshes.Values) Destroy(surface);
            treeCollisionMeshes.Clear(); treeRootVertices.Clear(); groundHeights = null;
            if (data != null) Destroy(data);
        }
    }
}

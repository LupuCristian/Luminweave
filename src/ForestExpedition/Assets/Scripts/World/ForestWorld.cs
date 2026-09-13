using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>Bounded tile lifetime, nearest-first generation and double-precision world coordinates.</summary>
    public sealed class ForestWorld : MonoBehaviour
    {
        private readonly Dictionary<Vector2Int, TerrainChunk> chunks = new Dictionary<Vector2Int, TerrainChunk>();
        private readonly Queue<Vector2Int> pending = new Queue<Vector2Int>();
        private readonly List<Rigidbody> chunkBodies = new List<Rigidbody>();
        private readonly List<BodyState> rebaseBodies = new List<BodyState>();

        private readonly struct BodyState
        {
            public readonly Rigidbody Body;
            public readonly Vector3 Position, Velocity, AngularVelocity;
            public readonly bool Sleeping;

            public BodyState(Rigidbody body)
            {
                Body = body;
                Position = body.position;
                Velocity = body.linearVelocity;
                AngularVelocity = body.angularVelocity;
                Sleeping = body.IsSleeping();
            }
        }
        private WorldSettings settings;
        private ForestAssets assets;
        private Transform viewer;
        private Camera cameraView;
        private Vector2Int currentCell = new Vector2Int(int.MinValue, int.MinValue);
        private double originX, originZ;
        public WorldSampler Sampler { get; private set; }
        public bool IsReady { get; private set; }
        public int LoadedChunks { get { return chunks.Count; } }
        public int PendingChunks { get { return pending.Count; } }
        public int TotalTreeCount { get; private set; }
        public double OriginX { get { return originX; } }
        public double OriginZ { get { return originZ; } }
        public event Action<Vector3> OriginShifted;
        public event Action<Vector3, float> NoiseEmitted;
        public event Action<Vector3, Vector3> Impact;

        public void ReportImpact(Vector3 point, Vector3 normal, float noiseRadius)
        {
            Impact?.Invoke(point, normal);
            NoiseEmitted?.Invoke(point, noiseRadius);
        }

        public void EmitNoise(Vector3 point, float radius) { NoiseEmitted?.Invoke(point, radius); }

        public void Initialize(WorldSettings configuration, ForestAssets library, Transform player, Camera camera,
            double initialOriginX = 0, double initialOriginZ = 0, WorldSampler sampler = null)
        {
            if (sampler != null && sampler.Seed != configuration.Seed) throw new ArgumentException("World sampler seed must match world settings.");
            settings = configuration;
            assets = library;
            viewer = player;
            cameraView = camera;
            originX = initialOriginX; originZ = initialOriginZ;
            Sampler = sampler ?? new WorldSampler(settings.Seed);
            RefreshQueue(true);
            StartCoroutine(Stream());
        }

        public float HeightAt(Vector3 position) { return Sampler.Height(position.x + originX, position.z + originZ); }
        public bool IsWaterAt(Vector3 position) { return HeightAt(position) < WorldSampler.WaterLevel + 0.1f && position.y < 1.7f; }

        public void EnsureAt(Vector3 position)
        {
            Vector2Int center = CellAt(position);
            for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                    CreateChunk(center + new Vector2Int(x, z));
            ConnectNeighbors();
        }

        private void Update()
        {
            if (viewer == null) return;
            if (Mathf.Abs(viewer.position.x) > settings.RebaseDistance || Mathf.Abs(viewer.position.z) > settings.RebaseDistance)
                Rebase();
            RefreshQueue(false);
        }

        private Vector2Int CellAt(Vector3 position)
        {
            return new Vector2Int(WorldSampler.ChunkIndex(position.x + originX, settings.ChunkSize),
                WorldSampler.ChunkIndex(position.z + originZ, settings.ChunkSize));
        }

        private void RefreshQueue(bool force)
        {
            Vector2Int center = CellAt(viewer.position);
            if (!force && center == currentCell) return;
            currentCell = center;
            pending.Clear();
            var requests = new List<Vector2Int>();
            int radius = settings.ViewRadius;
            for (int z = -radius; z <= radius; z++)
                for (int x = -radius; x <= radius; x++)
                {
                    Vector2Int cell = center + new Vector2Int(x, z);
                    if (!chunks.ContainsKey(cell)) requests.Add(cell);
                }
            requests.Sort((a, b) => ((a - center).sqrMagnitude).CompareTo((b - center).sqrMagnitude));
            foreach (Vector2Int cell in requests) pending.Enqueue(cell);
            var retired = new List<Vector2Int>();
            foreach (var pair in chunks)
                if (Math.Abs(pair.Key.x - center.x) > radius + 1 || Math.Abs(pair.Key.y - center.y) > radius + 1)
                    retired.Add(pair.Key);
            foreach (Vector2Int cell in retired)
            {
                TotalTreeCount -= chunks[cell].TreeCount;
                Destroy(chunks[cell].gameObject);
                chunks.Remove(cell);
            }
            ConnectNeighbors();
        }

        private IEnumerator Stream()
        {
            while (enabled)
            {
                if (pending.Count > 0)
                {
                    Vector2Int cell = pending.Dequeue();
                    CreateChunk(cell);
                    ConnectNeighbors();
                }
                if (chunks.Count >= 9) IsReady = true;
                yield return null;
            }
        }

        private void CreateChunk(Vector2Int cell)
        {
            if (chunks.ContainsKey(cell)) return;
            GameObject go = new GameObject();
            go.transform.SetParent(transform, false);
            TerrainChunk chunk = go.AddComponent<TerrainChunk>();
            chunk.Initialize(cell, settings, Sampler, assets, cameraView, originX, originZ);
            chunks.Add(cell, chunk);
            TotalTreeCount += chunk.TreeCount;
        }

        private void ConnectNeighbors()
        {
            foreach (var pair in chunks)
            {
                Vector2Int cell = pair.Key;
                pair.Value.Terrain.SetNeighbors(FindTerrain(cell + Vector2Int.left), FindTerrain(cell + Vector2Int.up),
                    FindTerrain(cell + Vector2Int.right), FindTerrain(cell + Vector2Int.down));
            }
        }

        private Terrain FindTerrain(Vector2Int cell)
        {
            TerrainChunk chunk;
            return chunks.TryGetValue(cell, out chunk) ? chunk.Terrain : null;
        }

        private void Rebase()
        {
            Vector3 shift = new Vector3(Mathf.Floor(viewer.position.x / settings.ChunkSize) * settings.ChunkSize,
                0, Mathf.Floor(viewer.position.z / settings.ChunkSize) * settings.ChunkSize);
            originX += shift.x;
            originZ += shift.z;
            CharacterController controller = viewer.GetComponent<CharacterController>();
            bool active = controller != null && controller.enabled;
            if (active) controller.enabled = false;
            viewer.position -= shift;
            if (active) controller.enabled = true;
            // Falling trees are simulated rigidbodies parented under their owning terrain tile.
            // Snapshot their physics pose before translating parents, then teleport physics once.
            rebaseBodies.Clear();
            foreach (TerrainChunk chunk in chunks.Values)
            {
                chunk.GetComponentsInChildren(true, chunkBodies);
                foreach (Rigidbody body in chunkBodies) rebaseBodies.Add(new BodyState(body));
            }
            foreach (TerrainChunk chunk in chunks.Values) chunk.transform.position -= shift;
            foreach (BodyState state in rebaseBodies)
            {
                if (state.Body == null) continue;
                state.Body.position = state.Position - shift;
                if (!state.Body.isKinematic)
                {
                    state.Body.linearVelocity = state.Velocity;
                    state.Body.angularVelocity = state.AngularVelocity;
                    if (state.Sleeping) state.Body.Sleep();
                }
            }
            rebaseBodies.Clear();
            chunkBodies.Clear();
            Physics.SyncTransforms();
            OriginShifted?.Invoke(shift);
            // Subscribers shift loose props and wildlife outside the terrain hierarchy.
            Physics.SyncTransforms();
        }
    }
}

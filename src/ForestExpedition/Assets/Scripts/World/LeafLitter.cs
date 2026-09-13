using ForestExpedition.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace ForestExpedition.World
{
    /// <summary>Small local leaf pool with wind, foot/stick disturbances, ground contact and river drift.</summary>
    public sealed class LeafLitter : MonoBehaviour
    {
        private const int Count = 448;
        private readonly Vector3[] positions = new Vector3[Count];
        private readonly Vector3[] velocities = new Vector3[Count];
        private readonly Quaternion[] rotations = new Quaternion[Count];
        private readonly float[] sizes = new float[Count];
        private readonly Matrix4x4[] matrices = new Matrix4x4[Count];
        private readonly float[] floors = new float[Count];
        private readonly bool[] waterborne = new bool[Count];
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Material material;
        private Mesh mesh;
        private float nextReset;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player, Material materialTemplate)
        {
            world = forest; explorer = player;
            mesh = CreateLeaf();
            material = new Material(materialTemplate) { name = "Rain soaked fallen leaves", enableInstancing = true };
            material.SetColor("_BaseColor", new Color(0.78f, 0.52f, 0.26f));
            material.SetFloat("_SmoothnessRemapMin", 0.18f);
            material.SetFloat("_SmoothnessRemapMax", 0.62f);
            for (int i = 0; i < Count; i++) Place(i);
            world.OriginShifted += ShiftOrigin;
            world.Impact += Disturb;
            explorer.Impact += Disturb;
            explorer.BallisticImpact += Disturb;
            explorer.Footstep += Footstep;
        }

        private void Place(int i)
        {
            Vector3 eye = explorer.transform.position;
            int x = Mathf.FloorToInt(eye.x + (float)world.OriginX);
            int z = Mathf.FloorToInt(eye.z + (float)world.OriginZ);
            float angle = world.Sampler.Random01(x + i, z, 7801) * Mathf.PI * 2;
            float radius = 0.6f + world.Sampler.Random01(x, z + i, 7807) * 18;
            Vector3 p = eye + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
            float ground = world.HeightAt(p);
            waterborne[i] = ground < -0.05f;
            floors[i] = waterborne[i] ? 0.035f : ground + 0.018f;
            p.y = floors[i];
            positions[i] = p; velocities[i] = Vector3.zero;
            rotations[i] = RestingRotation(p, i * 137.5f, waterborne[i]);
            sizes[i] = 0.65f + world.Sampler.Random01(x + i, z - i, 7817) * 0.65f;
        }

        private void Footstep(Vector3 position, bool wet) { Impulse(position, 1.35f, 0.6f); }
        private void Disturb(Vector3 position, Vector3 normal) { Impulse(position, 1.8f, 1.8f); }

        private void Impulse(Vector3 point, float radius, float strength)
        {
            for (int i = 0; i < Count; i++)
            {
                Vector3 delta = positions[i] - point;
                if (delta.sqrMagnitude > radius * radius) continue;
                velocities[i] = (delta.normalized + Vector3.up * 1.4f) * strength;
            }
        }

        private void Update()
        {
            if (world == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            bool recycle = Time.time > nextReset;
            if (recycle) nextReset = Time.time + 2;
            for (int i = 0; i < Count; i++)
            {
                if (recycle && (positions[i] - explorer.transform.position).sqrMagnitude > 30 * 30) Place(i);
                bool moving = velocities[i].sqrMagnitude > 0.002f || waterborne[i];
                if (moving)
                {
                    float ground = world.HeightAt(positions[i]);
                    waterborne[i] = ground < -0.05f;
                    floors[i] = waterborne[i] ? 0.035f : ground + 0.018f;
                }
                bool water = waterborne[i];
                float floor = floors[i];
                if (positions[i].y > floor + 0.015f || velocities[i].sqrMagnitude > 0.04f)
                {
                    velocities[i] += (ForestExpedition.Rendering.ForestWeather.WindVelocity * 0.18f + Vector3.down * 2.2f) * dt;
                    velocities[i] *= Mathf.Exp(-dt * 0.8f);
                    positions[i] += velocities[i] * dt;
                    rotations[i] *= Quaternion.Euler(velocities[i].magnitude * dt * 48, dt * 36, dt * 26);
                    if (positions[i].y <= floor)
                    {
                        positions[i].y = floor; velocities[i] = Vector3.zero;
                        rotations[i] = RestingRotation(positions[i], rotations[i].eulerAngles.y, water);
                    }
                }
                else if (water)
                {
                    positions[i] += (new Vector3(0.035f, 0, 0.13f) + ForestExpedition.Rendering.ForestWeather.WindVelocity * 0.015f) * dt;
                    positions[i].y = 0.04f + Mathf.Sin(Time.time * 1.5f + i) * 0.014f;
                }
                matrices[i] = Matrix4x4.TRS(positions[i], rotations[i], Vector3.one * sizes[i]);
            }
        }

        private void LateUpdate()
        {
            if (material == null) return;
            var parameters = new RenderParams(material) { worldBounds = new Bounds(explorer.transform.position, Vector3.one * 75),
                receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off, lightProbeUsage = LightProbeUsage.BlendProbes };
            Graphics.RenderMeshInstanced(parameters, mesh, 0, matrices, Count);
        }

        private void ShiftOrigin(Vector3 shift)
        {
            for (int i = 0; i < Count; i++)
            {
                positions[i] -= shift;
                matrices[i] = Matrix4x4.TRS(positions[i], rotations[i], Vector3.one * sizes[i]);
            }
        }

        private Quaternion RestingRotation(Vector3 position, float heading, bool water)
        {
            if (water) return Quaternion.Euler(0, heading, 0);
            const float span = 0.15f;
            float dx = world.HeightAt(position + Vector3.right * span) - world.HeightAt(position - Vector3.right * span);
            float dz = world.HeightAt(position + Vector3.forward * span) - world.HeightAt(position - Vector3.forward * span);
            Vector3 normal = new Vector3(-dx, span * 2, -dz).normalized;
            return Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, heading, 0);
        }

        private static Mesh CreateLeaf()
        {
            const int grid = 4;
            var vertices = new Vector3[grid * grid];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[54];
            int cursor = 0;
            for (int z = 0; z < grid; z++)
                for (int x = 0; x < grid; x++)
                {
                    float u = x / 3f, v = z / 3f;
                    float curl = Mathf.Sin(u * Mathf.PI) * 0.008f + Mathf.Sin(v * Mathf.PI * 1.3f) * (u - 0.5f) * 0.012f;
                    int index = z * grid + x;
                    vertices[index] = new Vector3((u - 0.5f) * 0.115f, curl, (v - 0.5f) * 0.15f);
                    // Bottom-right scanned leaf preserves its veins and naturally damaged edge.
                    uvs[index] = new Vector2((u + 2) / 3, v / 3);
                    if (x == grid - 1 || z == grid - 1) continue;
                    triangles[cursor++] = index; triangles[cursor++] = index + grid; triangles[cursor++] = index + 1;
                    triangles[cursor++] = index + 1; triangles[cursor++] = index + grid; triangles[cursor++] = index + grid + 1;
                }
            // HDRP's two-sided material handles the underside without cancelling vertex normals.
            var result = new Mesh { name = "Scanned curled leaf", vertices = vertices, uv = uvs, triangles = triangles };
            result.RecalculateNormals(); result.RecalculateTangents(); result.RecalculateBounds(); return result;
        }

        private void OnDestroy()
        {
            if (world != null) { world.OriginShifted -= ShiftOrigin; world.Impact -= Disturb; }
            if (explorer != null) { explorer.Impact -= Disturb; explorer.BallisticImpact -= Disturb; explorer.Footstep -= Footstep; }
            if (material != null) Destroy(material);
            if (mesh != null) Destroy(mesh);
        }
    }
}

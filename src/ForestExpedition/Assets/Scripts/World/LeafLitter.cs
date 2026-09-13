using ForestExpedition.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace ForestExpedition.World
{
    /// <summary>Small local leaf pool with wind, foot/stick disturbances, ground contact and river drift.</summary>
    public sealed class LeafLitter : MonoBehaviour
    {
        private const int Count = 144;
        private readonly Vector3[] positions = new Vector3[Count];
        private readonly Vector3[] velocities = new Vector3[Count];
        private readonly Quaternion[] rotations = new Quaternion[Count];
        private readonly float[] sizes = new float[Count];
        private readonly Matrix4x4[] matrices = new Matrix4x4[Count];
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
            material.SetTexture("_BaseColorMap", null); material.SetTexture("_MaskMap", null); material.SetTexture("_NormalMap", null);
            material.SetColor("_BaseColor", new Color(0.2f, 0.105f, 0.038f)); material.SetFloat("_Smoothness", 0.58f);
            material.DisableKeyword("_NORMALMAP_TANGENT_SPACE"); material.DisableKeyword("_MASKMAP");
            for (int i = 0; i < Count; i++) Place(i);
            world.OriginShifted += ShiftOrigin;
            explorer.Impact += Disturb;
            explorer.Footstep += Footstep;
        }

        private void Place(int i)
        {
            Vector3 eye = explorer.transform.position;
            int x = Mathf.FloorToInt(eye.x + (float)world.OriginX);
            int z = Mathf.FloorToInt(eye.z + (float)world.OriginZ);
            float angle = world.Sampler.Random01(x + i, z, 7801) * Mathf.PI * 2;
            float radius = 1 + world.Sampler.Random01(x, z + i, 7807) * 22;
            Vector3 p = eye + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
            p.y = Mathf.Max(0.035f, world.HeightAt(p) + 0.025f);
            positions[i] = p; velocities[i] = Vector3.zero;
            rotations[i] = Quaternion.Euler(0, i * 137.5f, 0);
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
                float ground = world.HeightAt(positions[i]);
                bool water = ground < -0.05f;
                float floor = water ? 0.035f : ground + 0.025f;
                if (positions[i].y > floor + 0.015f || velocities[i].sqrMagnitude > 0.04f)
                {
                    velocities[i] += new Vector3(0.35f, -2.2f, 0.1f) * dt;
                    velocities[i] *= Mathf.Exp(-dt * 0.8f);
                    positions[i] += velocities[i] * dt;
                    rotations[i] *= Quaternion.Euler(velocities[i].magnitude * dt * 48, dt * 36, dt * 26);
                    if (positions[i].y <= floor)
                    {
                        positions[i].y = floor; velocities[i] = Vector3.zero;
                        rotations[i] = Quaternion.Euler(0, rotations[i].eulerAngles.y, 0);
                    }
                }
                else if (water)
                {
                    positions[i] += new Vector3(0.035f, 0, 0.13f) * dt;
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

        private void ShiftOrigin(Vector3 shift) { for (int i = 0; i < Count; i++) positions[i] -= shift; }

        private static Mesh CreateLeaf()
        {
            var vertices = new Vector3[10];
            vertices[0] = new Vector3(0, 0.006f, 0);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4;
                vertices[i + 1] = new Vector3(Mathf.Sin(angle) * 0.028f, 0, Mathf.Cos(angle) * 0.064f);
            }
            vertices[9] = new Vector3(0, 0, -0.082f);
            var triangles = new int[54];
            for (int i = 0; i < 8; i++) { triangles[i * 6] = 0; triangles[i * 6 + 1] = i + 1; triangles[i * 6 + 2] = (i + 1) % 8 + 1;
                triangles[i * 6 + 3] = 0; triangles[i * 6 + 4] = (i + 1) % 8 + 1; triangles[i * 6 + 5] = i + 1; }
            triangles[48] = 5; triangles[49] = 9; triangles[50] = 6; triangles[51] = 6; triangles[52] = 9; triangles[53] = 5;
            var result = new Mesh { name = "Curled fallen leaf", vertices = vertices, triangles = triangles };
            result.RecalculateNormals(); result.RecalculateBounds(); return result;
        }

        private void OnDestroy()
        {
            if (world != null) world.OriginShifted -= ShiftOrigin;
            if (explorer != null) { explorer.Impact -= Disturb; explorer.Footstep -= Footstep; }
            if (material != null) Destroy(material);
            if (mesh != null) Destroy(mesh);
        }
    }
}

using UnityEngine;

namespace ForestExpedition.Player
{
    /// <summary>Three cached cloth vertices follow the same linear skinning as the jacket.</summary>
    internal sealed class SkinnedShoulderContact
    {
        private readonly SkinnedMeshRenderer skin;
        private readonly Transform[] bones;
        private readonly Vector3[] vertices = new Vector3[3];
        private readonly BoneWeight[] weights = new BoneWeight[3];
        private readonly Matrix4x4[] bindposes;
        private readonly Vector3 barycentric;
        public readonly int[] VertexIndices;
        public SkinnedMeshRenderer Renderer => skin;
        public Vector3 Barycentric => barycentric;

        private SkinnedShoulderContact(SkinnedMeshRenderer renderer, int[] indices, Vector3 bary)
        {
            skin = renderer; bones = renderer.bones; VertexIndices = indices; barycentric = bary;
            Mesh mesh = renderer.sharedMesh; bindposes = mesh.bindposes;
            Vector3[] positions = mesh.vertices; BoneWeight[] influences = mesh.boneWeights;
            for (int i = 0; i < 3; i++) { vertices[i] = positions[indices[i]]; weights[i] = influences[indices[i]]; }
        }

        public static SkinnedShoulderContact Create(Transform body, Transform model)
        {
            // Measured on the imported jacket: upper right chest, just medial
            // to the shoulder joint. Find its actual native triangle once.
            Vector2 target = new Vector2(.140f, 1.460f);
            foreach (SkinnedMeshRenderer renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                Mesh mesh = renderer.sharedMesh;
                if (renderer.name != "ExplorerOutfitSkin" || mesh == null || !mesh.isReadable) continue;
                Vector3[] vertices = mesh.vertices; int[] triangles = mesh.triangles;
                Matrix4x4 matrix = body.worldToLocalMatrix * renderer.localToWorldMatrix;
                float best = float.NegativeInfinity; int[] selected = null; Vector3 selectedBary = default;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vector3 a = matrix.MultiplyPoint3x4(vertices[triangles[i]]);
                    Vector3 b = matrix.MultiplyPoint3x4(vertices[triangles[i + 1]]);
                    Vector3 c = matrix.MultiplyPoint3x4(vertices[triangles[i + 2]]);
                    float denominator = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
                    if (Mathf.Abs(denominator) < .00000001f) continue;
                    float u = ((b.y - c.y) * (target.x - c.x) + (c.x - b.x) * (target.y - c.y)) / denominator;
                    float v = ((c.y - a.y) * (target.x - c.x) + (a.x - c.x) * (target.y - c.y)) / denominator;
                    float w = 1 - u - v;
                    if (u < -.0001f || v < -.0001f || w < -.0001f) continue;
                    float depth = a.z * u + b.z * v + c.z * w;
                    if (depth <= best) continue;
                    best = depth; selected = new[] { triangles[i], triangles[i + 1], triangles[i + 2] };
                    selectedBary = new Vector3(u, v, w);
                }
                if (selected != null) return new SkinnedShoulderContact(renderer, selected, selectedBary);
            }
            return null;
        }

        public Vector3 Position => Vertex(0) * barycentric.x + Vertex(1) * barycentric.y + Vertex(2) * barycentric.z;

        private Vector3 Vertex(int index)
        {
            BoneWeight weight = weights[index]; Vector3 point = vertices[index];
            return Influence(weight.boneIndex0, weight.weight0, point) + Influence(weight.boneIndex1, weight.weight1, point)
                + Influence(weight.boneIndex2, weight.weight2, point) + Influence(weight.boneIndex3, weight.weight3, point);
        }

        private Vector3 Influence(int bone, float weight, Vector3 point) => weight <= 0 ? Vector3.zero
            : bones[bone].localToWorldMatrix.MultiplyPoint3x4(bindposes[bone].MultiplyPoint3x4(point)) * weight;
    }
}

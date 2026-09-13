using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ForestExpedition.World
{
    /// <summary>Bounded surface patches copied from real mesh triangles and posed with their original skin weights.</summary>
    [DefaultExecutionOrder(210)]
    public sealed class WoundEffects : MonoBehaviour
    {
        public const int Capacity = 24;
        private const int MaximumVertices = 384;

        private sealed class Geometry
        {
            public Vector3[] Vertices, Normals;
            public int[] Triangles;
            public BoneWeight[] Weights;
            public Matrix4x4[] Bindposes;
        }

        private sealed class Surface
        {
            public Renderer Renderer;
            public SkinnedMeshRenderer Skin;
            public Transform[] Bones;
            public Geometry Geometry;
            public Matrix4x4[] Matrices;
            public int PreparedFrame = -1;

            public void Prepare()
            {
                if (PreparedFrame == Time.frameCount) return;
                PreparedFrame = Time.frameCount;
                if (Skin == null) return;
                for (int i = 0; i < Matrices.Length; i++)
                    Matrices[i] = Bones[i] != null ? Bones[i].localToWorldMatrix * Geometry.Bindposes[i] : Matrix4x4.identity;
            }

            public Vector3 Position(int index)
            {
                Vector3 point = Geometry.Vertices[index];
                if (Skin == null) return Renderer.transform.TransformPoint(point);
                BoneWeight w = Geometry.Weights[index];
                return Matrices[w.boneIndex0].MultiplyPoint3x4(point) * w.weight0
                    + Matrices[w.boneIndex1].MultiplyPoint3x4(point) * w.weight1
                    + Matrices[w.boneIndex2].MultiplyPoint3x4(point) * w.weight2
                    + Matrices[w.boneIndex3].MultiplyPoint3x4(point) * w.weight3;
            }

            public Vector3 Normal(int index)
            {
                Vector3 normal = Geometry.Normals[index];
                if (Skin == null) return Renderer.transform.TransformDirection(normal).normalized;
                BoneWeight w = Geometry.Weights[index];
                return (Matrices[w.boneIndex0].MultiplyVector(normal) * w.weight0
                    + Matrices[w.boneIndex1].MultiplyVector(normal) * w.weight1
                    + Matrices[w.boneIndex2].MultiplyVector(normal) * w.weight2
                    + Matrices[w.boneIndex3].MultiplyVector(normal) * w.weight3).normalized;
            }
        }

        private sealed class Patch
        {
            public GameObject Node;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public WildlifeActor Actor;
            public int Revision, VertexCount, CenterA, CenterB, CenterC;
            public Vector3 Barycentric;
            public float Created, NextDrip, BleedUntil;
            public Surface Surface;
            public readonly int[] SourceVertices = new int[MaximumVertices];
            public readonly List<Vector3> Vertices = new List<Vector3>(MaximumVertices);
            public readonly List<Vector3> Normals = new List<Vector3>(MaximumVertices);
            public readonly List<Vector2> Uvs = new List<Vector2>(MaximumVertices);
            public readonly List<int> Triangles = new List<int>(MaximumVertices);

            public Vector3 ContactNormal => (Surface.Normal(CenterA) * Barycentric.x
                + Surface.Normal(CenterB) * Barycentric.y + Surface.Normal(CenterC) * Barycentric.z).normalized;
            public Vector3 ContactPoint => Surface.Position(CenterA) * Barycentric.x
                + Surface.Position(CenterB) * Barycentric.y + Surface.Position(CenterC) * Barycentric.z;
        }

        private readonly Patch[] patches = new Patch[Capacity];
        private readonly Dictionary<Mesh, Geometry> geometry = new Dictionary<Mesh, Geometry>();
        private readonly Dictionary<Renderer, Surface> surfaces = new Dictionary<Renderer, Surface>();
        private readonly List<Renderer> actorRenderers = new List<Renderer>(24);
        private int cursor;
        private BloodEffects blood;
        private Transform viewer;
        public int ActiveCount { get; private set; }
        public int TotalCreated { get; private set; }
        public int RejectedContacts { get; private set; }
        public int SkinnedPatches { get; private set; }
        public float MaximumAttachmentOffset { get; private set; }

        public void Initialize(BloodEffects owner, Transform observer, Material material)
        {
            blood = owner; viewer = observer;
            for (int i = 0; i < Capacity; i++)
            {
                var node = new GameObject("Skin-bound wound " + i);
                node.transform.SetParent(transform, false);
                node.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var mesh = new Mesh { name = "Conforming wound triangles " + i };
                mesh.MarkDynamic();
                node.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = node.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                node.SetActive(false);
                patches[i] = new Patch { Node = node, Mesh = mesh, Renderer = renderer };
            }
        }

        public bool Add(WildlifeActor actor, Vector3 contact, Vector3 direction, float damage, out Vector3 point, out Vector3 normal)
        {
            point = contact; normal = -direction.normalized;
            actor.GetComponentsInChildren(false, actorRenderers);
            Surface selected = null;
            float nearest = 0.45f * 0.45f;
            int centerA = 0, centerB = 0, centerC = 0;
            Vector3 barycentric = Vector3.right;
            foreach (Renderer renderer in actorRenderers)
            {
                Surface surface = GetSurface(renderer);
                if (surface == null) continue;
                surface.Prepare();
                int[] triangles = surface.Geometry.Triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vector3 a = surface.Position(triangles[i]), b = surface.Position(triangles[i + 1]), c = surface.Position(triangles[i + 2]);
                    Vector3 candidate = ClosestPoint(contact, a, b, c);
                    float distance = (candidate - contact).sqrMagnitude;
                    Vector3 face = Vector3.Cross(b - a, c - a).normalized;
                    if (distance >= nearest || Vector3.Dot(face, -direction) < -0.2f) continue;
                    nearest = distance; selected = surface; point = candidate;
                    normal = face; centerA = triangles[i]; centerB = triangles[i + 1]; centerC = triangles[i + 2];
                    barycentric = Barycentric(candidate, a, b, c);
                }
            }
            if (selected == null) { RejectedContacts++; return false; }
            var patch = patches[cursor++ % Capacity];
            patch.Actor = actor; patch.Revision = actor.SpawnRevision; patch.Surface = selected;
            patch.Created = Time.time; patch.NextDrip = Time.time + 0.3f;
            patch.BleedUntil = Time.time + Mathf.Lerp(3, 10, Mathf.Clamp01(damage / 65));
            patch.CenterA = centerA; patch.CenterB = centerB; patch.CenterC = centerC; patch.Barycentric = barycentric;
            patch.Vertices.Clear(); patch.Normals.Clear(); patch.Uvs.Clear(); patch.Triangles.Clear();
            float radius = (actor.Kind == WildlifeKind.Deer ? 0.06f : actor.Kind == WildlifeKind.Raven ? 0.024f : 0.021f)
                * Mathf.Lerp(0.65f, 1, Mathf.Clamp01(damage / 65));
            Vector3 right = Vector3.Cross(Mathf.Abs(normal.y) < 0.85f ? Vector3.up : Vector3.right, normal).normalized;
            Vector3 up = Vector3.Cross(normal, right);
            int[] indices = selected.Geometry.Triangles;
            for (int i = 0; i < indices.Length && patch.Vertices.Count + 3 <= MaximumVertices; i += 3)
            {
                Vector3 a = selected.Position(indices[i]), b = selected.Position(indices[i + 1]), c = selected.Position(indices[i + 2]);
                if ((ClosestPoint(point, a, b, c) - point).sqrMagnitude > radius * radius
                    || Vector3.Dot(Vector3.Cross(b - a, c - a).normalized, normal) < 0.15f) continue;
                for (int j = 0; j < 3; j++)
                {
                    int sourceIndex = indices[i + j], vertex = patch.Vertices.Count;
                    Vector3 p = selected.Position(sourceIndex), n = selected.Normal(sourceIndex);
                    patch.SourceVertices[vertex] = sourceIndex;
                    patch.Vertices.Add(p + n * 0.0016f); patch.Normals.Add(n);
                    Vector3 delta = p - point;
                    patch.Uvs.Add(new Vector2(0.5f + Vector3.Dot(delta, right) / (radius * 2),
                        0.5f + Vector3.Dot(delta, up) / (radius * 2)));
                    patch.Triangles.Add(vertex);
                }
            }
            patch.VertexCount = patch.Vertices.Count;
            patch.Mesh.Clear();
            patch.Mesh.SetVertices(patch.Vertices); patch.Mesh.SetNormals(patch.Normals);
            patch.Mesh.SetUVs(0, patch.Uvs); patch.Mesh.SetTriangles(patch.Triangles, 0);
            patch.Mesh.RecalculateTangents();
            patch.Node.SetActive(patch.VertexCount > 0);
            if (patch.VertexCount == 0) { RejectedContacts++; return false; }
            TotalCreated++;
            if (selected.Skin != null) SkinnedPatches++;
            return true;
        }

        private Surface GetSurface(Renderer renderer)
        {
            if (renderer is ParticleSystemRenderer || renderer is LineRenderer) return null;
            if (surfaces.TryGetValue(renderer, out Surface cached)) return cached;
            var skin = renderer as SkinnedMeshRenderer;
            var filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = skin != null ? skin.sharedMesh : filter != null ? filter.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) return null;
            if (!geometry.TryGetValue(mesh, out Geometry data))
            {
                data = new Geometry { Vertices = mesh.vertices, Normals = mesh.normals, Triangles = mesh.triangles,
                    Weights = mesh.boneWeights, Bindposes = mesh.bindposes };
                geometry.Add(mesh, data);
            }
            Transform[] bones = skin != null ? skin.bones : null;
            if (data.Normals.Length != data.Vertices.Length
                || (skin != null && (data.Weights.Length != data.Vertices.Length || bones.Length != data.Bindposes.Length || bones.Length == 0))) return null;
            var result = new Surface { Renderer = renderer, Skin = skin, Geometry = data, Bones = bones,
                Matrices = skin != null ? new Matrix4x4[bones.Length] : null };
            surfaces.Add(renderer, result);
            return result;
        }

        private void LateUpdate()
        {
            ActiveCount = 0;
            // A hit can be published in FixedUpdate before animation or origin rebasing.
            // Refresh once after those systems finish, then share the matrices across patches.
            foreach (Surface surface in surfaces.Values) surface.PreparedFrame = -1;
            foreach (Patch patch in patches)
            {
                if (patch == null || !patch.Node.activeSelf) continue;
                if (patch.Actor == null || patch.Surface.Renderer == null || patch.Revision != patch.Actor.SpawnRevision
                    || (viewer != null && (patch.Actor.transform.position - viewer.position).sqrMagnitude > 230 * 230))
                { patch.Node.SetActive(false); continue; }
                patch.Surface.Prepare();
                for (int i = 0; i < patch.VertexCount; i++)
                {
                    int source = patch.SourceVertices[i];
                    Vector3 normal = patch.Surface.Normal(source), point = patch.Surface.Position(source);
                    patch.Vertices[i] = point + normal * 0.0016f;
                    patch.Normals[i] = normal;
                    MaximumAttachmentOffset = Mathf.Max(MaximumAttachmentOffset, Vector3.Distance(patch.Vertices[i], point));
                }
                patch.Mesh.SetVertices(patch.Vertices); patch.Mesh.SetNormals(patch.Normals); patch.Mesh.RecalculateBounds();
                ActiveCount++;
                if (Time.time >= patch.NextDrip && Time.time < patch.BleedUntil)
                {
                    patch.NextDrip = Time.time + 0.42f;
                    blood.EmitDrip(patch.ContactPoint + patch.ContactNormal * 0.006f, patch.Actor);
                }
            }
        }

        public bool TryGetLatestPosition(out Vector3 point)
            => TryGetLatestContact(out point, out _);

        public bool TryGetLatestContact(out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero; normal = Vector3.up;
            if (cursor == 0) return false;
            Patch patch = patches[(cursor - 1) % Capacity];
            if (!patch.Node.activeSelf || patch.Vertices.Count == 0) return false;
            patch.Surface.Prepare();
            normal = patch.ContactNormal; point = patch.ContactPoint + normal * 0.0016f; return true;
        }

        internal void SetVisible(bool visible)
        { foreach (Patch patch in patches) if (patch != null) patch.Renderer.enabled = visible; }

        private static Vector3 Barycentric(Vector3 point, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 edge0 = b - a, edge1 = c - a, relative = point - a;
            float d00 = Vector3.Dot(edge0, edge0), d01 = Vector3.Dot(edge0, edge1), d11 = Vector3.Dot(edge1, edge1);
            float d20 = Vector3.Dot(relative, edge0), d21 = Vector3.Dot(relative, edge1);
            float denominator = d00 * d11 - d01 * d01;
            if (Mathf.Abs(denominator) < 1e-14f) return Vector3.right;
            float v = (d11 * d20 - d01 * d21) / denominator, w = (d00 * d21 - d01 * d20) / denominator;
            return new Vector3(1 - v - w, v, w);
        }

        public bool HasFiniteGeometry()
        {
            foreach (Patch patch in patches)
                if (patch != null && patch.Node.activeSelf)
                    foreach (Vector3 point in patch.Vertices)
                        if (!float.IsFinite(point.x) || !float.IsFinite(point.y) || !float.IsFinite(point.z)) return false;
            return true;
        }

        /// <summary>Opt-in diagnostic comparison with Unity's independent skinned mesh baker.</summary>
        public float MeasureBakedSkinError()
        {
            float maximum = 0;
            var baked = new Mesh();
            var vertices = new List<Vector3>();
            foreach (Patch patch in patches)
            {
                if (patch == null || !patch.Node.activeSelf || patch.Surface.Skin == null) continue;
                patch.Surface.Skin.BakeMesh(baked);
                baked.GetVertices(vertices);
                for (int i = 0; i < patch.VertexCount; i++)
                {
                    Vector3 expected = patch.Surface.Skin.transform.TransformPoint(vertices[patch.SourceVertices[i]]);
                    maximum = Mathf.Max(maximum, Vector3.Distance(expected, patch.Vertices[i]));
                }
            }
            Destroy(baked); return maximum;
        }

        internal static Vector3 ClosestPoint(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (c - b) * ((d4 - d3) / (d4 - d3 + d5 - d6));
            float denominator = va + vb + vc;
            if (Mathf.Abs(denominator) < 1e-12f) return a;
            return a + ab * (vb / denominator) + ac * (vc / denominator);
        }

        private void OnDestroy()
        {
            foreach (Patch patch in patches) if (patch != null && patch.Mesh != null) Destroy(patch.Mesh);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ForestExpedition.World
{
    /// <summary>One spatially bounded instance group, with shared meshes and explicit draw distances.</summary>
    public sealed class VegetationBatch : MonoBehaviour
    {
        private sealed class Group
        {
            public Mesh Mesh;
            public int Submesh;
            public Material Material;
            public Matrix4x4[] Local;
            public Matrix4x4[] World;
            public Matrix4x4[] Visible;
            public bool CastShadows;
            public Vector2[] Bend;
            public Vector3[] Roots;
        }

        private readonly List<Group> groups = new List<Group>();
        private Camera view;
        private Vector3 lastPosition = new Vector3(float.MaxValue, 0, 0);
        private float drawDistance;
        private float extent;
        private float minimumDistance;
        private bool cullInstances;
        private float swayDegrees;
        private readonly HashSet<Vector3> removedRoots = new HashSet<Vector3>();

        public void RemoveAt(Vector3 localRoot) { removedRoots.Add(localRoot); }
        public bool IsRemoved(Vector3 localRoot) { return removedRoots.Contains(localRoot); }

        public void Initialize(Camera camera, float distance, float boundsExtent, float minimum = 0,
            bool cullIndividualInstances = false, float windSwayDegrees = 0)
        {
            view = camera;
            drawDistance = distance;
            extent = boundsExtent;
            minimumDistance = minimum;
            cullInstances = cullIndividualInstances;
            swayDegrees = windSwayDegrees;
        }

        public void Add(GameObject model, List<Matrix4x4> placements, ForestAssets assets, Material fallback, bool shadows)
        {
            if (model == null || placements.Count == 0) return;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                Matrix4x4 part = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int submesh = 0; submesh < filter.sharedMesh.subMeshCount; submesh++)
                {
                    string materialName = renderer != null && renderer.sharedMaterials.Length > submesh && renderer.sharedMaterials[submesh] != null
                        ? renderer.sharedMaterials[submesh].name : filter.name;
                    Material material = assets.ResolveMaterial(filter.name + " " + materialName, fallback);
                    if (material == null) continue;
                    material.enableInstancing = true;
                    for (int offset = 0; offset < placements.Count; offset += 1000)
                    {
                        int count = Mathf.Min(1000, placements.Count - offset);
                        var local = new Matrix4x4[count];
                        var roots = new Vector3[count];
                        for (int i = 0; i < count; i++) local[i] = placements[offset + i] * part;
                        for (int i = 0; i < count; i++) roots[i] = placements[offset + i].GetColumn(3);
                        groups.Add(new Group { Mesh = filter.sharedMesh, Submesh = submesh, Material = material,
                            Local = local, World = new Matrix4x4[count],
                            Visible = cullInstances ? new Matrix4x4[count] : null, CastShadows = shadows, Roots = roots });
                        if (cullInstances && swayDegrees > 0) groups[groups.Count - 1].Bend = new Vector2[count];
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (view == null) return;
            Vector3 center = transform.position + new Vector3(extent * 0.5f, 12, extent * 0.5f);
            Vector3 flat = view.transform.position - center;
            flat.y = 0;
            float maximumCenterDistance = drawDistance + (cullInstances ? extent * 0.7072f : 0);
            if (flat.sqrMagnitude > maximumCenterDistance * maximumCenterDistance || (!cullInstances && flat.sqrMagnitude < minimumDistance * minimumDistance)) return;
            if (lastPosition != transform.position)
            {
                Matrix4x4 basis = transform.localToWorldMatrix;
                foreach (Group group in groups)
                    for (int i = 0; i < group.World.Length; i++) group.World[i] = basis * group.Local[i];
                lastPosition = transform.position;
            }
            Bounds bounds = new Bounds(center, new Vector3(extent + 42, 90, extent + 42));
            foreach (Group group in groups)
            {
                Matrix4x4[] instances = group.World;
                int count = instances.Length;
                if (cullInstances)
                {
                    count = 0;
                    Vector3 eye = view.transform.position;
                    for (int i = 0; i < group.World.Length; i++)
                    {
                        if (removedRoots.Count > 0 && removedRoots.Contains(group.Roots[i])) continue;
                        Matrix4x4 matrix = group.World[i];
                        float dx = matrix.m03 - eye.x, dz = matrix.m23 - eye.z;
                        float distanceSquared = dx * dx + dz * dz;
                        if (distanceSquared > drawDistance * drawDistance || distanceSquared < minimumDistance * minimumDistance) continue;
                        if (swayDegrees > 0)
                        {
                            float windStrength = 0.55f + ForestExpedition.Rendering.ForestWeather.GustStrength * 1.45f;
                            float sway = Mathf.Sin(Time.time * 1.3f + group.Local[i].m03 * 0.21f + group.Local[i].m23 * 0.17f) * swayDegrees * windStrength;
                            Vector2 bend = Vector2.zero;
                            // Ground plants yield under the explorer and recover gradually after contact.
                            if (swayDegrees > 0.5f && distanceSquared < 1.7f * 1.7f && eye.y - matrix.m13 < 2.4f)
                            {
                                float amount = (1 - Mathf.Sqrt(distanceSquared) / 1.7f) * 48;
                                bend = new Vector2(dz, -dx).normalized * amount;
                            }
                            group.Bend[i] = Vector2.Lerp(group.Bend[i], bend, 1 - Mathf.Exp(-Time.deltaTime * 7));
                            matrix *= Matrix4x4.Rotate(Quaternion.Euler(sway + group.Bend[i].x, 0, sway * 0.6f + group.Bend[i].y));
                        }
                        group.Visible[count++] = matrix;
                    }
                    instances = group.Visible;
                }
                if (count == 0) continue;
                var parameters = new RenderParams(group.Material) { worldBounds = bounds,
                    shadowCastingMode = group.CastShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = true, lightProbeUsage = LightProbeUsage.BlendProbes,
                    renderingLayerMask = 1, layer = gameObject.layer };
                Graphics.RenderMeshInstanced(parameters, group.Mesh, group.Submesh, instances, count);
            }
        }
    }
}

using UnityEngine;
using UnityEngine.Rendering;

namespace ForestExpedition.Player
{
    /// <summary>Owns the first-person stick pose; its midpoint strike is evaluated by the player.</summary>
    internal sealed class WalkingStick : MonoBehaviour
    {
        private const float SwingDuration = 0.48f;
        private float swingTime = SwingDuration;
        private bool strikePending;
        private float inspectBlend;
        private Material fallbackMaterial;
        public Vector3 GripPosition => transform.TransformPoint(new Vector3(-0.016f, 0.27f, 0));
        public Quaternion GripRotation => transform.rotation;

        public void Initialize(Transform visual)
        {
            if (visual == null)
            {
                var shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                shaft.name = "Walking stick";
                visual = shaft.transform;
                visual.localScale = new Vector3(0.032f, 0.65f, 0.032f);
                var collider = shaft.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
                var shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (shader != null)
                {
                    fallbackMaterial = new Material(shader) { name = "Walking stick bark" };
                    var bark = new Color(0.16f, 0.095f, 0.044f);
                    if (fallbackMaterial.HasProperty("_BaseColor")) fallbackMaterial.SetColor("_BaseColor", bark);
                    if (fallbackMaterial.HasProperty("_Color")) fallbackMaterial.SetColor("_Color", bark);
                    if (fallbackMaterial.HasProperty("_Smoothness")) fallbackMaterial.SetFloat("_Smoothness", 0.18f);
                    shaft.GetComponent<Renderer>().sharedMaterial = fallbackMaterial;
                }
            }

            visual.SetParent(transform, false);
            visual.localPosition = Vector3.zero;
            CenterVisual(visual);
            foreach (var item in visual.GetComponentsInChildren<Transform>()) item.gameObject.layer = 2;
            foreach (var collider in visual.GetComponentsInChildren<Collider>()) collider.enabled = false;
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>()) renderer.shadowCastingMode = ShadowCastingMode.Off;
            SetPose(0, 0, 0, 0);
        }

        public bool BeginSwing()
        {
            if (swingTime < SwingDuration) return false;
            swingTime = 0;
            strikePending = true;
            inspectBlend = 0;
            return true;
        }

        public bool Tick(float deltaTime, bool inspect, float bobPhase, float movement, Vector2 look)
        {
            var previousTime = swingTime;
            swingTime = Mathf.Min(swingTime + deltaTime, SwingDuration);
            inspectBlend = Mathf.Lerp(inspectBlend, inspect && swingTime >= SwingDuration ? 1 : 0, 1 - Mathf.Exp(-deltaTime * 10));
            var swing = Mathf.Sin(Mathf.Clamp01(swingTime / SwingDuration) * Mathf.PI);
            SetPose(swing, bobPhase, movement, Mathf.Clamp(look.x * 0.07f, -2, 2));
            if (strikePending && previousTime < 0.16f && swingTime >= 0.16f)
            {
                strikePending = false;
                return true;
            }
            return false;
        }

        private void SetPose(float swing, float phase, float movement, float sway)
        {
            var restingPosition = new Vector3(0.23f, -0.43f, 0.4f);
            var raisedPosition = new Vector3(0.12f, -0.23f, 0.55f);
            transform.localPosition = Vector3.Lerp(restingPosition, raisedPosition, inspectBlend)
                + new Vector3(-swing * 0.14f, Mathf.Sin(phase * 2) * movement * 0.018f + swing * 0.18f, swing * 0.2f);
            var restingAngles = new Vector3(-8, -8, -11);
            var raisedAngles = new Vector3(-62, -25, 28);
            var angles = Vector3.Lerp(restingAngles, raisedAngles, inspectBlend);
            angles.x -= swing * 66;
            angles.y += swing * 36 + sway;
            angles.z += Mathf.Sin(phase) * movement * 1.1f;
            transform.localRotation = Quaternion.Euler(angles);
        }

        private void CenterVisual(Transform visual)
        {
            var bounds = new Bounds();
            var hasBounds = false;
            foreach (var filter in visual.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                var meshBounds = filter.sharedMesh.bounds;
                for (var corner = 0; corner < 8; corner++)
                {
                    var sign = new Vector3((corner & 1) == 0 ? -1 : 1,
                        (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
                    var meshPoint = meshBounds.center + Vector3.Scale(meshBounds.extents, sign);
                    var localPoint = transform.InverseTransformPoint(filter.transform.TransformPoint(meshPoint));
                    if (hasBounds) bounds.Encapsulate(localPoint);
                    else { bounds = new Bounds(localPoint, Vector3.zero); hasBounds = true; }
                }
            }
            if (hasBounds) visual.localPosition -= bounds.center;
        }

        private void OnDestroy()
        {
            if (fallbackMaterial != null) Destroy(fallbackMaterial);
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ForestExpedition.Player
{
    /// <summary>A physical optic whose lens receives an independent, magnified view of the live world.</summary>
    [DefaultExecutionOrder(250)]
    public sealed class RifleOptic : MonoBehaviour
    {
        public const int TextureResolution = 640;
        public const float LensRadius = 0.020f;
        public const float AxisHeight = 0.098f;
        private RifleWeapon rifle;
        private FirstPersonExplorer explorer;
        private Camera observer, scopeCamera;
        private Transform housing, lens;
        private RenderTexture target;
        private Material metal, rubber, fasteners, markings, objectiveGlass, glass;
        private Mesh lensMesh;
        private VolumeProfile profile;
        private GameObject cameraNode;
        private bool weaponVisible = true, initialized, countedTarget;
        public bool Equipped { get; private set; } = true;
        public bool IsRendering => scopeCamera != null && scopeCamera.enabled;
        public bool HasRenderTarget => target != null && target.IsCreated();
        public float Magnification { get; private set; } = 4;
        public float EyeAlignment { get; private set; }
        public int RenderedFrames { get; private set; }
        public int RenderTargetAllocations { get; private set; }
        public static int LiveRenderTargets { get; private set; }
        public RenderTexture LensTexture => target;
        public Camera ScopeCamera => scopeCamera;
        public Vector3 LensPosition => lens != null ? lens.position : transform.position;
        public float LensWorldRadius => LensRadius;

        public void Initialize(RifleWeapon weapon, FirstPersonExplorer player, Camera view)
        {
            if (initialized) throw new InvalidOperationException("Optic is already initialized.");
            rifle = weapon; explorer = player; observer = view;
            var model = Resources.Load<GameObject>("WeaponOptics/field_optic");
            if (model == null) throw new InvalidOperationException("Missing authored field optic model.");
            metal = SurfaceMaterial("Optic anodized housing", new Color(.073f, .082f, .084f), .78f, .70f);
            rubber = SurfaceMaterial("Optic ridged eye cup", new Color(.018f, .021f, .022f), .02f, .33f);
            fasteners = SurfaceMaterial("Optic recessed steel screws", new Color(.16f, .17f, .17f), .85f, .74f);
            markings = SurfaceMaterial("Optic engraved index marks", new Color(.55f, .56f, .48f), .45f, .62f);
            objectiveGlass = SurfaceMaterial("Optic objective coating", new Color(.018f, .064f, .075f), .65f, .92f);
            Shader shader = Resources.Load<Shader>("WeaponOptics/ScopeLens");
            if (shader == null) throw new InvalidOperationException("Missing retained scope lens shader.");
            glass = new Material(shader) { name = "Live magnified optic glass" };
            lensMesh = DiscMesh();
            housing = Instantiate(model, transform, false).transform;
            housing.name = "Compact four power field optic";
            housing.localPosition = new Vector3(0, AxisHeight, 0);
            foreach (Transform node in housing.GetComponentsInChildren<Transform>()) node.gameObject.layer = 2;
            foreach (MeshRenderer renderer in housing.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.sharedMaterial = renderer.name switch
                {
                    "OpticRubber" => rubber,
                    "OpticFasteners" => fasteners,
                    "OpticMarkings" => markings,
                    "OpticObjectiveGlass" => objectiveGlass,
                    _ => metal
                };
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.renderingLayerMask = ExplorerBody.RenderingLayer;
            }
            lens = Part("Coated ocular lens", lensMesh, glass);
            lens.localPosition = new Vector3(0, 0, -.134f);
            lens.localScale = new Vector3(LensRadius, LensRadius, 1);
            RenderPipelineManager.endCameraRendering += AfterCameraRendered;
            initialized = true;
        }

        private void CreateCamera()
        {
            cameraNode = new GameObject("Optic world camera");
            scopeCamera = cameraNode.AddComponent<Camera>(); scopeCamera.enabled = false;
            scopeCamera.CopyFrom(observer);
            scopeCamera.enabled = false; scopeCamera.tag = "Untagged";
            scopeCamera.depth = observer.depth - 1;
            scopeCamera.cullingMask = observer.cullingMask & ~(1 << 2);
            scopeCamera.rect = new Rect(0, 0, 1, 1); scopeCamera.aspect = 1;
            scopeCamera.nearClipPlane = .09f; scopeCamera.allowMSAA = false;
            var data = cameraNode.AddComponent<HDAdditionalCameraData>();
            var source = observer.GetComponent<HDAdditionalCameraData>();
            if (source != null) source.CopyTo(data);
            data.volumeAnchorOverride = cameraNode.transform;
            data.antialiasing = HDAdditionalCameraData.AntialiasingMode.FastApproximateAntialiasing;
            // The texture retains exposed HDR scene color. The main camera grades it once,
            // together with the peripheral world; it is not a photograph graded twice.
            var volumeNode = new GameObject("Optic linear-color volume");
            volumeNode.transform.SetParent(cameraNode.transform, false); volumeNode.layer = 2;
            var region = volumeNode.AddComponent<SphereCollider>(); region.radius = .04f; region.isTrigger = true;
            var volume = volumeNode.AddComponent<Volume>(); volume.isGlobal = false; volume.priority = 1000; volume.blendDistance = 0;
            profile = ScriptableObject.CreateInstance<VolumeProfile>(); volume.sharedProfile = profile;
            profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.None);
            profile.Add<Bloom>(true).intensity.Override(0);
            profile.Add<Vignette>(true).intensity.Override(0);
            profile.Add<FilmGrain>(true).intensity.Override(0);
            profile.Add<MotionBlur>(true).intensity.Override(0);
            var grading = profile.Add<ColorAdjustments>(true);
            grading.postExposure.Override(0); grading.contrast.Override(0); grading.saturation.Override(0); grading.colorFilter.Override(Color.white);
            var balance = profile.Add<WhiteBalance>(true); balance.temperature.Override(0); balance.tint.Override(0);
            target = new RenderTexture(TextureResolution, TextureResolution, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            { name = "Bounded optic live HDR image", antiAliasing = 1, useMipMap = false, autoGenerateMips = false, filterMode = FilterMode.Bilinear };
            if (!target.Create()) throw new InvalidOperationException("The optic render target could not be created.");
            LiveRenderTargets++; RenderTargetAllocations++; countedTarget = true;
            scopeCamera.targetTexture = target; glass.SetTexture("_MainTex", target);
        }

        private void LateUpdate()
        {
            if (!initialized) return;
            bool requested = Equipped && weaponVisible && explorer.IsAimingRifle && !explorer.IsPaused
                && !rifle.IsReloading && !explorer.IsUnderwater && rifle.CloseClearance > .72f && rifle.AimBlend > .65f;
            Vector3 localEye = lens.InverseTransformPoint(observer.transform.position);
            // InverseTransformPoint includes the lens radius scale on X/Y.
            Vector2 offset = new Vector2(localEye.x, localEye.y);
            EyeAlignment = Mathf.Clamp01(1 - offset.magnitude * .85f)
                * Mathf.InverseLerp(.91f, .997f, Vector3.Dot(lens.forward, observer.transform.forward));
            bool active = requested && EyeAlignment > .06f && localEye.z < -.075f;
            glass.SetVector("_EyeOffset", new Vector4(offset.x, offset.y, 0, 0));
            glass.SetFloat("_Alignment", EyeAlignment);
            if (active && scopeCamera == null) CreateCamera();
            if (scopeCamera != null)
            {
                scopeCamera.enabled = active;
                cameraNode.SetActive(active);
                if (active)
                {
                    scopeCamera.transform.SetPositionAndRotation(observer.transform.position, observer.transform.rotation);
                    scopeCamera.fieldOfView = Mathf.Clamp(2 * Mathf.Atan(LensRadius / Mathf.Max(.08f, -localEye.z) / Magnification) * Mathf.Rad2Deg, 1, 15);
                    scopeCamera.farClipPlane = observer.farClipPlane;
                    scopeCamera.cullingMask = observer.cullingMask & ~(1 << 2);
                }
            }
            glass.SetFloat("_LensActive", active && RenderedFrames > 0 ? 1 : 0);
        }

        private void AfterCameraRendered(ScriptableRenderContext context, Camera camera)
        { if (camera == scopeCamera && IsRendering) RenderedFrames++; }

        public void SetEquipped(bool value) { Equipped = value; housing.gameObject.SetActive(value && weaponVisible); if (!value) Suspend(); }
        public void SetWeaponVisible(bool value) { weaponVisible = value; if (housing != null) housing.gameObject.SetActive(value && Equipped); if (!value) Suspend(); }
        public void Suspend()
        {
            if (scopeCamera != null) scopeCamera.enabled = false;
            if (cameraNode != null) cameraNode.SetActive(false);
            if (glass != null) glass.SetFloat("_LensActive", 0);
        }
        private void OnDisable() { Suspend(); }

        private static Material SurfaceMaterial(string name, Color color, float metallic, float smoothness)
        {
            var material = new Material(Shader.Find("HDRP/Lit")) { name = name };
            material.SetColor("_BaseColor", color); material.SetFloat("_Metallic", metallic); material.SetFloat("_Smoothness", smoothness);
            return material;
        }
        private Transform Part(string name, Mesh mesh, Material material)
        {
            var node = new GameObject(name); node.layer = 2; node.transform.SetParent(housing, false);
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.renderingLayerMask = ExplorerBody.RenderingLayer;
            return node.transform;
        }
        private static Mesh DiscMesh()
        {
            const int sides = 64;
            var vertices = new Vector3[sides + 1]; var uv = new Vector2[sides + 1]; var triangles = new int[sides * 3]; uv[0] = Vector2.one * .5f;
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2 / sides;
                vertices[i + 1] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0); uv[i + 1] = new Vector2(vertices[i + 1].x, vertices[i + 1].y) * .5f + Vector2.one * .5f;
                triangles[i * 3] = 0; triangles[i * 3 + 1] = (i + 1) % sides + 1; triangles[i * 3 + 2] = i + 1;
            }
            var mesh = new Mesh { name = "Circular optic glass", vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }
        private void OnDestroy()
        {
            RenderPipelineManager.endCameraRendering -= AfterCameraRendered;
            Suspend();
            if (scopeCamera != null) scopeCamera.targetTexture = null;
            if (target != null) { if (target.IsCreated()) target.Release(); Destroy(target); }
            if (countedTarget) { LiveRenderTargets--; countedTarget = false; }
            if (cameraNode != null) Destroy(cameraNode);
            if (profile != null)
            {
                foreach (VolumeComponent component in profile.components) if (component != null) Destroy(component);
                Destroy(profile);
            }
            if (housing != null) Destroy(housing.gameObject);
            if (metal != null) Destroy(metal); if (rubber != null) Destroy(rubber); if (glass != null) Destroy(glass);
            if (fasteners != null) Destroy(fasteners); if (markings != null) Destroy(markings); if (objectiveGlass != null) Destroy(objectiveGlass);
            if (lensMesh != null) Destroy(lensMesh);
        }
    }
}

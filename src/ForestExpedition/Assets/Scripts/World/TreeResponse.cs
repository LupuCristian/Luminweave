using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>A damaged trunk becomes one physical falling tree; its standing near/far instances retire together.</summary>
    public sealed class TreeResponse : MonoBehaviour
    {
        private ForestAssets assets;
        private GameObject model;
        private Vector3 localRoot;
        private Quaternion rotation;
        private float scale, height;
        private VegetationBatch near, far;
        public Rigidbody FallingBody { get; private set; }
        public bool IsFelled => FallingBody != null;
        public GameObject SourceModel => model;
        public Matrix4x4 StandingModelMatrix => transform.localToWorldMatrix;
        public bool StandingInstancesRetired => near != null && far != null
            && near.IsRemoved(localRoot) && far.IsRemoved(localRoot);

        public void Initialize(ForestAssets library, GameObject treeModel, Vector3 root, Quaternion orientation,
            float size, bool broadleaf)
        {
            assets = library; model = treeModel; localRoot = root; rotation = orientation; scale = size;
            height = library.ModelHeight(treeModel);
            var life = gameObject.AddComponent<LivingEntity>();
            life.Initialize(size < 0.45f ? (broadleaf ? "Young birch" : "Young pine") : broadleaf ? "Broadleaf tree" : "Pine tree",
                (broadleaf ? 240 : 360) * Mathf.Clamp(size, 0.2f, 1.4f));
            life.Died += Fall;
        }

        public void BindBatches(VegetationBatch nearBatch, VegetationBatch farBatch) { near = nearBatch; far = farBatch; }

        private void Fall(Vector3 direction)
        {
            near.RemoveAt(localRoot); far.RemoveAt(localRoot);
            foreach (Collider standing in GetComponentsInChildren<Collider>()) standing.enabled = false;
            var node = new GameObject("Falling tree");
            node.transform.SetParent(transform.parent, false);
            node.transform.localPosition = localRoot;
            node.transform.localRotation = rotation;
            var visual = Instantiate(model, node.transform);
            visual.transform.localScale *= scale;
            foreach (var renderer in visual.GetComponentsInChildren<MeshRenderer>())
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = assets.ResolveMaterial(renderer.name,
                    model == assets.Birch ? assets.BirchBarkMaterial : assets.BarkMaterial);
                renderer.sharedMaterials = materials;
            }
            var trunk = node.AddComponent<CapsuleCollider>();
            float fullHeight = height * scale;
            // Exclude the buried cut at the pivot from the moving collision shape.
            // A capsule touching the soil at its anchor fights the hinge during rotation.
            trunk.height = fullHeight - 0.6f;
            trunk.radius = 0.2f * scale;
            trunk.center = Vector3.up * (fullHeight * 0.5f + 0.3f);
            var body = node.AddComponent<Rigidbody>();
            FallingBody = body;
            body.mass = 220 * scale; body.centerOfMass = Vector3.up * fullHeight * 0.4f;
            body.interpolation = RigidbodyInterpolation.Interpolate; body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.angularDamping = 0.16f;
            body.solverIterations = 24;
            body.solverVelocityIterations = 10;
            body.maxDepenetrationVelocity = 1;
            body.maxAngularVelocity = 2;
            Vector3 fall = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            if (fall.sqrMagnitude < 0.1f) fall = Vector3.forward;
            // The broken trunk still pivots at its roots instead of somersaulting as a free capsule.
            // A local kinematic anchor rebases with the owning tile, preserving the joint's frame.
            var stump = gameObject.AddComponent<Rigidbody>();
            stump.isKinematic = true;
            stump.useGravity = false;
            var roots = node.AddComponent<ConfigurableJoint>();
            roots.connectedBody = stump;
            roots.autoConfigureConnectedAnchor = false;
            roots.anchor = Vector3.up * 0.3f;
            roots.connectedAnchor = transform.InverseTransformPoint(node.transform.TransformPoint(roots.anchor));
            roots.axis = node.transform.InverseTransformDirection(Vector3.Cross(Vector3.up, fall));
            roots.secondaryAxis = node.transform.InverseTransformDirection(Vector3.up);
            roots.xMotion = roots.yMotion = roots.zMotion = ConfigurableJointMotion.Locked;
            roots.angularXMotion = ConfigurableJointMotion.Limited;
            roots.angularYMotion = roots.angularZMotion = ConfigurableJointMotion.Locked;
            // Permit either fall direction; the impact impulse selects the initial lean.
            // A symmetric range also avoids coupling the fall to joint-frame sign conventions.
            roots.lowAngularXLimit = new SoftJointLimit { limit = -100 };
            roots.highAngularXLimit = new SoftJointLimit { limit = 100 };
            roots.projectionMode = JointProjectionMode.PositionAndRotation;
            roots.projectionDistance = 0.015f;
            roots.projectionAngle = 2;
            roots.enablePreprocessing = false;
            node.AddComponent<TreeFallEffects>().Initialize(GetComponentInParent<ForestWorld>());
            body.AddForceAtPosition(fall * body.mass * 0.85f, node.transform.position + Vector3.up * fullHeight * 0.75f, ForceMode.Impulse);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>Reusable articulated remains. Contact shapes fit the torso and limbs rather than a rolling envelope.</summary>
    public sealed class WildlifeCorpse
    {
        private readonly List<Rigidbody> bodies = new List<Rigidbody>();
        private readonly List<Collider> shapes = new List<Collider>();
        private readonly Transform owner;
        private readonly PhysicsMaterial contact;
        private readonly List<Vector3> shiftedPositions = new List<Vector3>();

        public WildlifeCorpse(Transform root, Rigidbody torso, CapsuleCollider capsule, WildlifeRig rig)
        {
            owner = root;
            contact = new PhysicsMaterial("Wildlife fur and hoof contact") { dynamicFriction = 0.85f,
                staticFriction = 0.95f, bounciness = 0, frictionCombine = PhysicsMaterialCombine.Maximum };
            bodies.Add(torso);
            shapes.Add(capsule);
            capsule.center = new Vector3(0, 0.64f, -0.035f);
            Transform shoulders = rig.Bone("DeerShoulders"), pelvis = rig.Bone("DeerPelvis");
            if (shoulders != null && pelvis != null)
                capsule.center = root.InverseTransformPoint((shoulders.position + pelvis.position) * 0.5f) - Vector3.up * 0.10f;
            capsule.direction = 2; capsule.height = 0.83f; capsule.radius = 0.155f;
            var ribcage = root.gameObject.AddComponent<BoxCollider>();
            ribcage.center = capsule.center;
            ribcage.size = new Vector3(0.27f, 0.26f, 0.65f);
            shapes.Add(ribcage);
            torso.mass = 17; torso.centerOfMass = capsule.center + Vector3.right * 0.025f;
            foreach (string side in new[] { "L", "R" })
            {
                BuildLeg(rig, torso, "Front", side, false);
                BuildLeg(rig, torso, "Back", side, true);
            }
            Transform head = rig.Bone("DeerHead");
            Transform jaw = rig.Bone("DeerSkull") ?? rig.Bone("DeerJaw");
            if (head != null) AddSegment(head, torso, jaw != null ? jaw.position
                : head.position + root.up * 0.22f + root.forward * 0.17f, 0.065f, 1.4f, 35);
            for (int i = 0; i < shapes.Count; i++)
            {
                shapes[i].sharedMaterial = contact;
                for (int j = 0; j < i; j++) Physics.IgnoreCollision(shapes[i], shapes[j]);
            }
            foreach (Rigidbody body in bodies)
            {
                body.linearDamping = 1.35f; body.angularDamping = 2.5f;
                body.maxAngularVelocity = 4; body.maxDepenetrationVelocity = 1.5f;
                body.solverIterations = 12; body.solverVelocityIterations = 6;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
        }

        private void BuildLeg(WildlifeRig rig, Rigidbody torso, string position, string side, bool back)
        {
            var names = new List<string> { "DeerLeg" + position + "_" + side };
            string knee = "DeerKnee" + position + "_" + side;
            if (rig.Bone(knee) != null) names.Add(knee);
            if (back && rig.Bone("DeerHockBack_" + side) != null) names.Add("DeerHockBack_" + side);
            names.Add("DeerHoof" + position + "_" + side);
            Rigidbody parent = torso;
            for (int i = 0; i < names.Count - 1; i++)
            {
                Transform bone = rig.Bone(names[i]), end = rig.Bone(names[i + 1]);
                if (bone == null || end == null) return;
                parent = AddSegment(bone, parent, end.position, i == 0 ? 0.033f : 0.018f, i == 0 ? 0.65f : 0.24f, i == 0 ? 28 : 55);
            }
        }

        private Rigidbody AddSegment(Transform bone, Rigidbody parent, Vector3 end, float radius, float mass, float flexion)
        {
            var body = bone.gameObject.AddComponent<Rigidbody>();
            body.mass = mass;
            var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
            // Mesh axes survive FBX baking; a child collider frame follows the actual joint-to-joint vector.
            Vector3 localEnd = bone.InverseTransformPoint(end);
            int axis = Mathf.Abs(localEnd.x) > Mathf.Abs(localEnd.y) ? 0 : 1;
            if (Mathf.Abs(localEnd.z) > Mathf.Abs(localEnd[axis])) axis = 2;
            capsule.direction = axis; capsule.center = localEnd * 0.5f;
            capsule.height = localEnd.magnitude; capsule.radius = radius;
            body.centerOfMass = localEnd * 0.5f;
            var joint = bone.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = parent; joint.autoConfigureConnectedAnchor = false;
            joint.anchor = Vector3.zero; joint.connectedAnchor = parent.transform.InverseTransformPoint(bone.position);
            joint.axis = bone.InverseTransformDirection(owner.right);
            joint.secondaryAxis = bone.InverseTransformDirection(owner.up);
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;
            joint.lowAngularXLimit = new SoftJointLimit { limit = -flexion };
            joint.highAngularXLimit = new SoftJointLimit { limit = flexion };
            joint.angularYLimit = new SoftJointLimit { limit = 18 };
            joint.angularZLimit = new SoftJointLimit { limit = 22 };
            joint.angularXLimitSpring = joint.angularYZLimitSpring = new SoftJointLimitSpring { spring = 3, damper = 1.5f };
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = 0.035f; joint.projectionAngle = 8;
            bodies.Add(body); shapes.Add(capsule);
            return body;
        }

        public void Activate(Vector3 velocity, Vector3 impulse)
        {
            foreach (Collider shape in shapes) shape.enabled = true;
            foreach (Rigidbody body in bodies)
            {
                body.isKinematic = false; body.useGravity = true;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.linearVelocity = velocity; body.angularVelocity = Vector3.zero;
                body.WakeUp();
            }
            bodies[0].AddForce(impulse.normalized * 2.2f, ForceMode.Impulse);
            bodies[0].AddTorque(owner.forward * 0.75f, ForceMode.Impulse);
        }

        public void Reset()
        {
            foreach (Rigidbody body in bodies)
            {
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true; body.useGravity = false;
            }
            foreach (Collider shape in shapes) shape.enabled = false;
        }

        public void ShiftOrigin(Vector3 shift)
        {
            shiftedPositions.Clear();
            foreach (Rigidbody body in bodies) shiftedPositions.Add(body.position - shift);
            owner.position -= shift;
            for (int i = 0; i < bodies.Count; i++) bodies[i].position = shiftedPositions[i];
        }

        public void Dispose() { if (contact != null) Object.Destroy(contact); }
    }
}

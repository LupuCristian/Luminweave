using UnityEngine;

namespace ForestExpedition.Player
{
    /// <summary>A force-based hand motor: carried objects retain gravity and collide with the world.</summary>
    internal sealed class ExplorerGrabber : MonoBehaviour
    {
        private FirstPersonExplorer explorer;
        private Camera view;
        private Collider playerCollider;
        private Quaternion heldRotation;
        private CollisionDetectionMode previousCollisionMode;
        public CarryableProp Held { get; private set; }
        public Vector3 HoldPosition => view.transform.TransformPoint(new Vector3(0, -0.28f, 0.43f));

        public void Initialize(FirstPersonExplorer player, Camera camera, Collider collider)
        {
            explorer = player;
            view = camera;
            playerCollider = collider;
        }

        public bool CanGrab(CarryableProp prop)
        {
            return Held == null && prop != null && !prop.IsHeld && prop.Body != null && !prop.Body.isKinematic
                && prop.Body.mass <= 12 && Vector3.Distance(view.transform.position, prop.Body.worldCenterOfMass) <= 3;
        }

        public bool TryGrab(CarryableProp prop)
        {
            if (!CanGrab(prop)) return false;
            Held = prop;
            previousCollisionMode = prop.Body.collisionDetectionMode;
            prop.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            heldRotation = Quaternion.Inverse(view.transform.rotation) * prop.Body.rotation;
            prop.SetHeld(true, playerCollider);
            return true;
        }

        public bool Release(bool throwForward)
        {
            if (Held == null) return false;
            var body = Held.Body;
            Held.SetHeld(false, playerCollider);
            body.collisionDetectionMode = previousCollisionMode;
            if (throwForward)
            {
                body.linearVelocity = Vector3.ClampMagnitude(body.linearVelocity, 3);
                body.AddForce((view.transform.forward + Vector3.up * 0.12f).normalized
                    * Mathf.Lerp(9.5f, 5.5f, Mathf.Clamp01(body.mass / 12)), ForceMode.VelocityChange);
                body.AddTorque(view.transform.right * 5 + view.transform.up * 1.2f, ForceMode.VelocityChange);
            }
            Held = null;
            return true;
        }

        private void FixedUpdate()
        {
            if (Held == null || explorer == null) return;
            if (!explorer.Vitals.IsAlive) { Release(false); return; }
            var body = Held.Body;
            var destination = HoldPosition;
            var offset = destination - body.worldCenterOfMass;
            // Obstacles can push the carried prop away; release instead of tunnelling through them.
            if (offset.sqrMagnitude > 3.8f * 3.8f) { Release(false); return; }
            var acceleration = offset * 105 - body.linearVelocity * 18 - Physics.gravity;
            body.AddForce(Vector3.ClampMagnitude(acceleration, 140), ForceMode.Acceleration);
            var rotation = view.transform.rotation * heldRotation * Quaternion.Inverse(body.rotation);
            rotation.ToAngleAxis(out var angle, out var axis);
            if (angle > 180) angle -= 360;
            if (!float.IsNaN(axis.x) && axis.sqrMagnitude > 0.01f)
                body.AddTorque(Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad * 65)
                    - body.angularVelocity * 12, 50), ForceMode.Acceleration);
        }

        private void OnDisable() { Release(false); }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ForestExpedition.Player
{
    /// <summary>Articulates the authored clothing, gloves and boots using two-bone limb poses.</summary>
    internal sealed class ExplorerBody : MonoBehaviour
    {
        internal const uint RenderingLayer = 1u << 1;

        private sealed class Segment
        {
            public Transform Node;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        private readonly Dictionary<string, Segment> segments = new Dictionary<string, Segment>();
        private static readonly string[] TorsoParts = { "Torso", "Head" };
        private FirstPersonExplorer explorer;
        private Camera view;
        private WalkingStick stick;
        private RifleWeapon rifle;
        private Transform visual;
        private Vector3 rightPalmOffset = new Vector3(0, -0.065f, 0.035f);
        private float gait;
        private float crouch;
        private float swimming;
        private Vector3 previousPosition;
        private Vector3 localVelocity;
        private Quaternion torsoPose = Quaternion.identity;
        private static readonly Vector3 PelvisPivot = new Vector3(0, 0.96f, 0);

        public void Initialize(FirstPersonExplorer player, Camera camera, Transform model, WalkingStick heldStick, RifleWeapon heldRifle)
        {
            explorer = player;
            view = camera;
            stick = heldStick;
            rifle = heldRifle;
            visual = model;
            previousPosition = transform.position;
            if (visual == null) { enabled = false; return; }
            visual.SetParent(transform, false);
            foreach (var node in visual.GetComponentsInChildren<Transform>())
            {
                node.gameObject.layer = 2;
                segments[node.name] = new Segment
                {
                    Node = node,
                    Position = transform.InverseTransformPoint(node.position),
                    Rotation = Quaternion.Inverse(transform.rotation) * node.rotation
                };
            }
            if (segments.TryGetValue("Grip_R", out var grip) && segments.TryGetValue("Hand_R", out var hand))
                rightPalmOffset = hand.Node.InverseTransformPoint(grip.Node.position);
            foreach (var collider in visual.GetComponentsInChildren<Collider>()) collider.enabled = false;
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
            {
                // A separate HDRP layer prevents the camera-mounted flashlight being
                // blocked by its wearer's hands while world lights retain body shadows.
                renderer.renderingLayerMask = RenderingLayer;
                renderer.shadowCastingMode = renderer.name.Contains("Head") ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }
        }

        private void LateUpdate()
        {
            if (visual == null) return;
            var dt = Mathf.Max(0.0001f, Mathf.Min(Time.deltaTime, 0.05f));
            var displacement = transform.position - previousPosition;
            previousPosition = transform.position;
            if (displacement.sqrMagnitude > 4) displacement = Vector3.zero;
            localVelocity = Vector3.Lerp(localVelocity, transform.InverseTransformDirection(displacement / dt), 1 - Mathf.Exp(-dt * 9));
            if (!explorer.IsPaused)
            {
                gait += explorer.IsSwimming ? dt * 3 : new Vector2(displacement.x, displacement.z).magnitude * Mathf.PI / 0.8f;
                crouch = Mathf.MoveTowards(crouch, explorer.IsCrouching ? 1 : 0, dt * 5);
                swimming = Mathf.MoveTowards(swimming, explorer.IsSwimming ? 1 : 0, dt * 3);
            }
            var pelvisOffset = new Vector3(0, -crouch * 0.5f + swimming * 0.35f, -crouch * 0.07f - swimming * 0.42f);
            var torsoLean = Quaternion.Euler(crouch * 12 + swimming * 62 + (explorer.RifleSelected ? 4 : 0),
                0, Mathf.Clamp(-localVelocity.x, -4, 4));
            torsoPose = torsoLean;
            PoseTorso(pelvisOffset, torsoLean);
            PoseLeg("L", -1, gait, pelvisOffset);
            PoseLeg("R", 1, gait + Mathf.PI, pelvisOffset);
            PoseHands(pelvisOffset);
        }

        private void PoseTorso(Vector3 offset, Quaternion lean)
        {
            foreach (var name in TorsoParts)
            {
                if (!segments.TryGetValue(name, out var part)) continue;
                part.Node.position = transform.TransformPoint(PelvisPivot + offset + lean * (part.Position - PelvisPivot));
                part.Node.rotation = transform.rotation * lean * part.Rotation;
            }
        }

        private void PoseLeg(string side, float sign, float phase, Vector3 pelvisOffset)
        {
            if (!segments.TryGetValue("Thigh_" + side, out var thigh)
                || !segments.TryGetValue("Shin_" + side, out var shin)
                || !segments.TryGetValue("Boot_" + side, out var boot)) return;
            var motion = Mathf.Clamp01(explorer.WorldSpeed / 2.5f);
            var stride = Mathf.Sin(phase) * 0.3f * motion * (1 - crouch * 0.5f);
            var lift = Mathf.Max(0, Mathf.Cos(phase)) * 0.12f * motion;
            var direction = new Vector3(localVelocity.x, 0, localVelocity.z).normalized;
            var foot = boot.Position + direction * stride + Vector3.up * lift;
            if (swimming > 0)
                foot = Vector3.Lerp(foot, new Vector3(sign * 0.15f, 0.9f + Mathf.Sin(phase) * 0.12f, -1.05f), swimming);
            else if (!explorer.IsGrounded) foot += Vector3.up * 0.12f;
            var footWorld = transform.TransformPoint(foot);
            var footRotation = transform.rotation * boot.Rotation;
            if (explorer.IsGrounded && swimming < 0.05f
                && Physics.Raycast(footWorld + Vector3.up * 0.8f, Vector3.down, out var floor, 1.4f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                footWorld.y = Mathf.Max(footWorld.y, floor.point.y + boot.Position.y + lift);
                footRotation = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, floor.normal, 0.65f)) * footRotation;
            }
            var hip = transform.TransformPoint(thigh.Position + pelvisOffset);
            var upperLength = Vector3.Distance(thigh.Position, shin.Position);
            var lowerLength = Vector3.Distance(shin.Position, boot.Position);
            var knee = SolveJoint(hip, footWorld, transform.forward, upperLength, lowerLength);
            PoseSegment(thigh, hip, knee, shin.Position - thigh.Position);
            PoseSegment(shin, knee, footWorld, boot.Position - shin.Position);
            boot.Node.SetPositionAndRotation(footWorld, footRotation);
        }

        private void PoseHands(Vector3 pelvisOffset)
        {
            var movement = Mathf.Clamp01(explorer.WorldSpeed / 3);
            var rightRotation = view.transform.rotation * Quaternion.Euler(0, -10, -10);
            var leftRotation = transform.rotation * Quaternion.Euler(15, 5, -8);
            var rightPalm = stick.GripPosition;
            var leftPalm = transform.TransformPoint(new Vector3(-0.29f, 0.98f - crouch * 0.4f,
                0.07f + Mathf.Sin(gait) * movement * 0.1f));
            if (explorer.Carrying != null)
            {
                var carryCenter = explorer.Carrying.Body.worldCenterOfMass;
                rightPalm = carryCenter + view.transform.right * 0.14f - view.transform.up * 0.02f;
                leftPalm = carryCenter - view.transform.right * 0.14f - view.transform.up * 0.02f;
                leftRotation = view.transform.rotation * Quaternion.Euler(35, 0, -75);
                rightRotation = view.transform.rotation * Quaternion.Euler(35, 0, 75);
            }
            else if (explorer.RifleSelected)
            {
                rightPalm = rifle.RightGripPosition;
                rightRotation = rifle.GripRotation * Quaternion.Euler(12, 0, -90);
                rifle.GetSupportHandPose(out leftPalm, out leftRotation);
            }
            else if (swimming > 0)
            {
                leftPalm = view.transform.TransformPoint(new Vector3(-0.3f - Mathf.Sin(gait) * 0.12f, -0.32f,
                    0.4f + Mathf.Cos(gait) * 0.13f));
                leftRotation = view.transform.rotation * Quaternion.Euler(70, 0, 0);
            }
            else rightRotation = stick.GripRotation * Quaternion.Euler(0, 0, -90);
            PoseArm("R", 1, rightPalm, rightRotation, pelvisOffset);
            PoseArm("L", -1, leftPalm, leftRotation, pelvisOffset);
        }

        private void PoseArm(string side, float sign, Vector3 palm, Quaternion handRotation, Vector3 pelvisOffset)
        {
            if (!segments.TryGetValue("UpperArm_" + side, out var upper)
                || !segments.TryGetValue("Forearm_" + side, out var forearm)
                || !segments.TryGetValue("Hand_" + side, out var hand)) return;
            var shoulder = transform.TransformPoint(PelvisPivot + pelvisOffset + torsoPose * (upper.Position - PelvisPivot));
            if (explorer.RifleSelected) shoulder += transform.forward * 0.105f;
            if (explorer.RifleSelected && sign < 0) shoulder += transform.forward * 0.1f + transform.right * 0.05f;
            var finalRotation = handRotation * hand.Rotation;
            var wrist = palm - finalRotation * rightPalmOffset;
            var upperLength = Vector3.Distance(upper.Position, forearm.Position);
            var lowerLength = Vector3.Distance(forearm.Position, hand.Position);
            var elbowHint = (transform.right * sign * 0.65f - transform.forward * 0.2f - Vector3.up).normalized;
            var elbow = SolveJoint(shoulder, wrist, elbowHint, upperLength, lowerLength);
            PoseSegment(upper, shoulder, elbow, forearm.Position - upper.Position);
            PoseSegment(forearm, elbow, wrist, hand.Position - forearm.Position);
            hand.Node.SetPositionAndRotation(wrist, finalRotation);
        }

        private void PoseSegment(Segment segment, Vector3 start, Vector3 end, Vector3 bindDirection)
        {
            segment.Node.position = start;
            segment.Node.rotation = Quaternion.FromToRotation(transform.rotation * bindDirection, end - start)
                * transform.rotation * segment.Rotation;
        }

        private static Vector3 SolveJoint(Vector3 start, Vector3 end, Vector3 hint, float upper, float lower)
        {
            var difference = end - start;
            var distance = Mathf.Clamp(difference.magnitude, 0.01f, upper + lower - 0.002f);
            var forward = difference.sqrMagnitude > 0.0001f ? difference.normalized : Vector3.down;
            var bend = Vector3.ProjectOnPlane(hint, forward).normalized;
            if (bend.sqrMagnitude < 0.01f) bend = Vector3.Cross(forward, Vector3.right).normalized;
            var along = (upper * upper - lower * lower + distance * distance) / (2 * distance);
            var height = Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
            return start + forward * along + bend * height;
        }
    }
}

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
            public Quaternion LocalRotation;
            public Vector3 Right, Up, Forward;
        }

        private sealed class Digit
        {
            public Segment Root, Middle, Tip;
            public bool Right, Thumb, Index;
            public float Stagger;
        }

        private readonly Dictionary<string, Segment> segments = new Dictionary<string, Segment>();
        private readonly List<Digit> digits = new List<Digit>(10);
        private static readonly string[] TorsoParts = { "Torso", "Head" };
        private FirstPersonExplorer explorer;
        private Camera view;
        private WalkingStick stick;
        private RifleWeapon rifle;
        private Transform visual;
        private Vector3 rightPalmOffset = new Vector3(0, -0.065f, 0.035f);
        private Vector3 leftPalmOffset = new Vector3(0, -0.065f, 0.035f);
        private float gait;
        private float crouch;
        private float swimming;
        private Vector3 previousPosition;
        private Vector3 localVelocity;
        private Quaternion torsoPose = Quaternion.identity;
        private float rightClosure, leftClosure, landingOffset, landingVelocity;
        private bool articulatedFingers;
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
                    Rotation = Quaternion.Inverse(transform.rotation) * node.rotation,
                    LocalRotation = node.localRotation,
                    Right = node.InverseTransformDirection(transform.right),
                    Up = node.InverseTransformDirection(transform.up),
                    Forward = node.InverseTransformDirection(transform.forward)
                };
            }
            NormalizeArmSides();
            if (segments.TryGetValue("Grip_R", out var grip) && segments.TryGetValue("Hand_R", out var hand))
                rightPalmOffset = Quaternion.Inverse(hand.Node.rotation) * (grip.Node.position - hand.Node.position);
            if (segments.TryGetValue("Grip_L", out grip) && segments.TryGetValue("Hand_L", out hand))
                leftPalmOffset = Quaternion.Inverse(hand.Node.rotation) * (grip.Node.position - hand.Node.position);
            articulatedFingers = segments.ContainsKey("Index_R_01");
            foreach (string side in new[] { "L", "R" })
                foreach (string finger in new[] { "Index", "Middle", "Ring", "Pinky", "Thumb" })
                    if (segments.TryGetValue(finger + "_" + side + "_01", out var first)
                        && segments.TryGetValue(finger + "_" + side + "_02", out var second)
                        && segments.TryGetValue(finger + "_" + side + "_03", out var third))
                        digits.Add(new Digit { Root = first, Middle = second, Tip = third, Right = side == "R",
                            Thumb = finger == "Thumb", Index = finger == "Index",
                            Stagger = finger == "Pinky" ? 1.10f : finger == "Ring" ? 1.04f : 1 });
            explorer.Landed += OnLanded;
            foreach (var collider in visual.GetComponentsInChildren<Collider>()) collider.enabled = false;
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
            {
                // A separate HDRP layer prevents the camera-mounted flashlight being
                // blocked by its wearer's hands while world lights retain body shadows.
                renderer.renderingLayerMask = RenderingLayer;
                renderer.shadowCastingMode = renderer.name.Contains("Head") ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                renderer.receiveShadows = true;
                if (renderer is SkinnedMeshRenderer skin)
                {
                    skin.updateWhenOffscreen = true;
                    skin.localBounds = new Bounds(new Vector3(0, 1, 0), new Vector3(2.5f, 2.5f, 2.5f));
                }
            }
        }

        private void NormalizeArmSides()
        {
            if (!segments.TryGetValue("UpperArm_R", out var right) || right.Position.x >= 0) return;
            var names = new List<string>(segments.Keys);
            foreach (string name in names)
            {
                if (!(name.StartsWith("UpperArm") || name.StartsWith("Forearm") || name.StartsWith("Hand")
                    || name.StartsWith("Grip") || name.StartsWith("Palm") || name.StartsWith("Index")
                    || name.StartsWith("Middle") || name.StartsWith("Ring") || name.StartsWith("Pinky") || name.StartsWith("Thumb"))) continue;
                if (!name.Contains("_L")) continue;
                string opposite = name.Replace("_L", "_R");
                if (!segments.TryGetValue(opposite, out var counterpart)) continue;
                var left = segments[name]; segments[name] = counterpart; segments[opposite] = left;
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
                gait = explorer.IsSwimming ? gait + dt * 3 : explorer.GaitPhase;
                crouch = Mathf.MoveTowards(crouch, explorer.IsCrouching ? 1 : 0, dt * 5);
                swimming = Mathf.MoveTowards(swimming, explorer.IsSwimming ? 1 : 0, dt * 3);
                landingOffset = Mathf.SmoothDamp(landingOffset, 0, ref landingVelocity, 0.19f, 2, dt);
            }
            var pelvisOffset = new Vector3(0, -crouch * 0.5f + swimming * 0.35f + landingOffset,
                -crouch * 0.07f - swimming * 0.42f);
            var torsoLean = Quaternion.Euler(crouch * 12 + swimming * 62 + (explorer.RifleSelected ? 4 : 0),
                0, Mathf.Clamp(-localVelocity.x, -4, 4));
            torsoPose = torsoLean;
            PoseTorso(pelvisOffset, torsoLean);
            PoseLeg("L", -1, gait, pelvisOffset);
            PoseLeg("R", 1, gait + Mathf.PI, pelvisOffset);
            PoseHands(pelvisOffset);
            if (articulatedFingers) PoseFingers(dt);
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
            var wrist = palm - finalRotation * (sign > 0 ? rightPalmOffset : leftPalmOffset);
            var upperLength = Vector3.Distance(upper.Position, forearm.Position);
            var lowerLength = Vector3.Distance(forearm.Position, hand.Position);
            var elbowHint = (transform.right * sign * 0.65f - transform.forward * 0.2f - Vector3.up).normalized;
            var elbow = SolveJoint(shoulder, wrist, elbowHint, upperLength, lowerLength);
            PoseSegment(upper, shoulder, elbow, forearm.Position - upper.Position);
            PoseSegment(forearm, elbow, wrist, hand.Position - forearm.Position);
            hand.Node.SetPositionAndRotation(wrist, finalRotation);
        }

        private void PoseFingers(float dt)
        {
            float rightTarget = swimming > 0.5f ? 0.16f : explorer.Carrying != null ? 0.65f : 0.94f;
            float leftTarget = explorer.RifleSelected ? rifle.IsReloading ? 0.77f : 0.93f
                : explorer.Carrying != null ? 0.65f : swimming > 0.5f ? 0.15f : 0.23f;
            float response = explorer.IsPaused ? 1 : 1 - Mathf.Exp(-dt * 18);
            rightClosure = Mathf.Lerp(rightClosure, rightTarget, response);
            leftClosure = Mathf.Lerp(leftClosure, leftTarget, response);
            foreach (Digit digit in digits)
            {
                float closure = digit.Right ? rightClosure : leftClosure;
                if (digit.Thumb)
                {
                    float sign = digit.Right ? 1 : -1;
                    PoseDigit(digit.Root, new Vector3(-10 * closure, sign * 48 * closure, sign * 8 * closure));
                    PoseDigit(digit.Middle, new Vector3(-34 * closure, 0, 0));
                    PoseDigit(digit.Tip, new Vector3(-28 * closure, 0, 0));
                    continue;
                }
                float bend = closure;
                if (digit.Right && digit.Index && explorer.RifleSelected)
                    bend = Mathf.Lerp(0.42f, 0.76f, rifle.TriggerPull);
                PoseDigit(digit.Root, new Vector3(-64 * bend * digit.Stagger, 0, 0));
                PoseDigit(digit.Middle, new Vector3(-82 * bend, 0, 0));
                PoseDigit(digit.Tip, new Vector3(-52 * bend, 0, 0));
            }
        }

        private static void PoseDigit(Segment segment, Vector3 angles)
        {
            segment.Node.localRotation = segment.LocalRotation * Quaternion.AngleAxis(angles.y, segment.Up)
                * Quaternion.AngleAxis(angles.x, segment.Right) * Quaternion.AngleAxis(angles.z, segment.Forward);
        }

        private void OnLanded(float speed) => landingVelocity -= Mathf.Clamp((speed - 2) * 0.08f, 0, 0.8f);

        private void OnDestroy()
        {
            if (explorer != null) explorer.Landed -= OnLanded;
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

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ForestExpedition.Player
{
    /// <summary>Articulates the authored clothing, gloves and boots using two-bone limb poses.</summary>
    [DefaultExecutionOrder(100)]
    internal sealed class ExplorerBody : MonoBehaviour
    {
        internal const uint RenderingLayer = 1u << 1;

        public struct ArmPoseMetrics
        {
            public float RequestedReach, AvailableReach, UpperLength, LowerLength;
            public float UpperError, LowerError, GripError, ShoulderError;
        }

        [System.Serializable]
        public struct ArmReachGeometry
        {
            public string side;
            public Vector3 shoulderBind, elbowBind, wristBind, bindPalmOffset;
            public Vector3 shoulderWorld, shoulderCamera, palmWorld, palmCamera, wristWorld, wristCamera, effectivePalmVector;
            public Vector3 cameraLocal, cameraWorld, pelvisOffset, torsoAngles, rifleRootWorld, rifleRootCamera;
            public Vector3 actualWristWorld, actualPalmWorld, appliedRifleTranslation;
            public float upperLength, lowerLength, availableReach, requestedReach, primaryViolation, pelvisLowering, lookDownRetraction;
        }

        [System.Serializable]
        public struct FingerContactGeometry
        {
            public string side, finger;
            public Vector3 root, middle, distal, tip;
        }

        public FingerContactGeometry[] CaptureFingerContacts()
        {
            var result = new List<FingerContactGeometry>(6);
            foreach (Digit digit in digits)
            {
                if (digit.Right && !digit.Index) continue;
                Vector3 tail = digit.Kind switch
                {
                    DigitKind.Index => new Vector3(digit.Right ? -.002319083f : .002319008f, -.023977757f, -.009685731f),
                    DigitKind.Middle => new Vector3(-.002852321f, -.027280033f, -.008360565f),
                    DigitKind.Ring => new Vector3(-.007349759f, -.025003254f, -.007780840f),
                    DigitKind.Pinky => new Vector3(-.005709350f, -.013765931f, -.006644393f),
                    _ => new Vector3(.016709194f, -.032609165f, -.018839484f)
                };
                Vector3 localTail = digit.Tip.Right * tail.x + digit.Tip.Up * tail.y + digit.Tip.Forward * tail.z;
                result.Add(new FingerContactGeometry { side = digit.Right ? "R" : "L", finger = digit.Kind.ToString(),
                    root = rifle.transform.InverseTransformPoint(digit.Root.Node.position),
                    middle = rifle.transform.InverseTransformPoint(digit.Middle.Node.position),
                    distal = rifle.transform.InverseTransformPoint(digit.Tip.Node.position),
                    tip = rifle.transform.InverseTransformPoint(digit.Tip.Node.TransformPoint(localTail)) });
            }
            return result.ToArray();
        }

        private sealed class Segment
        {
            public Transform Node;
            public Vector3 Position;
            public Quaternion Rotation;
            public Quaternion LocalRotation;
            public Vector3 Right, Up, Forward;
        }

        private enum DigitKind { Index, Middle, Ring, Pinky, Thumb }

        private sealed class Digit
        {
            public Segment Root, Middle, Tip;
            public bool Right;
            public DigitKind Kind;
            public bool Thumb => Kind == DigitKind.Thumb;
            public bool Index => Kind == DigitKind.Index;
            public float Stagger;
        }

        private sealed class Leg
        {
            public Segment Thigh, Shin, Boot;
            public Vector3 SoleOffset;
            public Vector3 Target;
            public Quaternion TargetRotation;
            public float Sign, UpperLength, LowerLength;
            public bool Planted, HasGround;
        }

        private readonly Dictionary<string, Segment> segments = new Dictionary<string, Segment>();
        private readonly List<Digit> digits = new List<Digit>(10);
        private readonly List<Leg> legs = new List<Leg>(2);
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
        private float lookDownRetraction;
        private float pelvisLowering;
        private float rifleStance;
        private SkinnedShoulderContact shoulderContact;
        private Vector3 eyeOffsetFromHead;
        private Vector3 posedHeadBase;
        private Quaternion posedHeadRotation;
        internal const float MaximumHeadTranslation = .075f;
        public SkinnedShoulderContact ShoulderContact => shoulderContact;
        public float HeadTranslation { get; private set; }
        public float ModelEyeError { get; private set; }
        public float HeadTurn { get; private set; }
        public float ShoulderContactError => shoulderContact == null ? float.PositiveInfinity
            : Vector3.Distance(shoulderContact.Position, rifle.ButtstockContactPosition);
        private readonly ArmPoseMetrics[] armMetrics = new ArmPoseMetrics[2];
        private readonly Vector3[] requestedPalms = new Vector3[2];
        private readonly Vector3[] expectedShoulders = new Vector3[2];
        private readonly ArmReachGeometry[] reachGeometry = new ArmReachGeometry[2];
        private bool recordPrimaryReach;
        public bool RecordReachGeometry { get; set; }
        public float GroundPoseLowering => pelvisLowering;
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
            NormalizeLimbSides();
            shoulderContact = SkinnedShoulderContact.Create(transform, visual);
            if (segments.TryGetValue("Head", out var head))
                eyeOffsetFromHead = Quaternion.Inverse(head.Rotation)
                    * (new Vector3(.031391f, 1.592983f, .131567f) - head.Position);
            foreach (string side in new[] { "L", "R" })
                if (segments.TryGetValue("Thigh_" + side, out var thigh)
                    && segments.TryGetValue("Shin_" + side, out var shin)
                    && segments.TryGetValue("Boot_" + side, out var boot))
                {
                    var sole = segments.TryGetValue("Sole_" + side, out var marker)
                        ? marker.Position : new Vector3(boot.Position.x, 0, boot.Position.z);
                    legs.Add(new Leg { Thigh = thigh, Shin = shin, Boot = boot, Sign = side == "R" ? 1 : -1,
                        UpperLength = Vector3.Distance(thigh.Position, shin.Position),
                        LowerLength = Vector3.Distance(shin.Position, boot.Position),
                        SoleOffset = Quaternion.Inverse(boot.Rotation) * (sole - boot.Position) });
                }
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
                            Kind = finger switch { "Index" => DigitKind.Index, "Middle" => DigitKind.Middle,
                                "Ring" => DigitKind.Ring, "Pinky" => DigitKind.Pinky, _ => DigitKind.Thumb },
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

        private void NormalizeLimbSides()
        {
            if (!segments.TryGetValue("UpperArm_R", out var right) || right.Position.x >= 0) return;
            var names = new List<string>(segments.Keys);
            foreach (string name in names)
            {
                if (!(name.StartsWith("UpperArm") || name.StartsWith("Forearm") || name.StartsWith("Hand")
                    || name.StartsWith("Grip") || name.StartsWith("Palm") || name.StartsWith("Index")
                    || name.StartsWith("Middle") || name.StartsWith("Ring") || name.StartsWith("Pinky") || name.StartsWith("Thumb")
                    || name.StartsWith("Thigh") || name.StartsWith("Shin") || name.StartsWith("Boot") || name.StartsWith("Sole"))) continue;
                if (!name.Contains("_L")) continue;
                string opposite = name.Replace("_L", "_R");
                if (!segments.TryGetValue(opposite, out var counterpart)) continue;
                var left = segments[name]; segments[name] = counterpart; segments[opposite] = left;
            }
        }

        private void LateUpdate()
        {
            if (visual == null) return;
            // Paused diagnostic orbits explicitly exclude the embodied layer.
            // Keep their external camera and the last physical body pose intact.
            if (explorer.IsPaused && (view.cullingMask & (1 << 2)) == 0) return;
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
            var pelvisOffset = new Vector3(0, -0.035f - crouch * 0.5f + swimming * 0.35f + landingOffset,
                -crouch * 0.07f - swimming * 0.42f);
            float stanceTarget = explorer.RifleSelected && explorer.Carrying == null && swimming < .1f ? 1 : 0;
            rifleStance = explorer.IsPaused ? stanceTarget : Mathf.MoveTowards(rifleStance, stanceTarget, dt * 5);
            float upwardGaze = Mathf.Asin(Mathf.Clamp(view.transform.forward.y, -1, 1)) * Mathf.Rad2Deg;
            float raisedRifle = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, 84, upwardGaze));
            float loweredRifle = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, 84, -upwardGaze));
            // The planted lower body shares the weight shift. Apply it before
            // solving hip height, so shoulder fitting cannot detach the feet.
            pelvisOffset += new Vector3(-.05f + (loweredRifle - raisedRifle) * .14f, 0, raisedRifle * .10f) * rifleStance;
            // Keep the look-down eye outside the coat instead of exposing its
            // neck opening from inside. The camera stays within the
            // collision capsule; planted feet and equipment grips keep their targets.
            float downward = Mathf.InverseLerp(0.45f, 0.98f, -view.transform.forward.y);
            float clearance = Mathf.SmoothStep(0, 0.18f, downward) * (1 - swimming);
            lookDownRetraction = Mathf.Lerp(lookDownRetraction, clearance,
                explorer.IsPaused ? 1 : 1 - Mathf.Exp(-dt * 12));
            pelvisOffset.z -= lookDownRetraction;
            foreach (var leg in legs) PrepareFoot(leg, gait + (leg.Sign > 0 ? Mathf.PI : 0));
            float requiredLowering = RequiredPelvisLowering(pelvisOffset);
            // Lower immediately when contact needs the reach; recover smoothly
            // when the stride or terrain permits a straighter stance again.
            pelvisLowering = requiredLowering > pelvisLowering || explorer.IsPaused ? requiredLowering
                : Mathf.Lerp(pelvisLowering, requiredLowering, 1 - Mathf.Exp(-dt * 10));
            pelvisOffset.y -= pelvisLowering;
            // A bladed stance raises the support shoulder beneath an elevated
            // rifle. Chest, shoulder skin, pelvis and eye all share this pose.
            var torsoLean = Quaternion.Euler(crouch * Mathf.Lerp(12, 6, rifleStance) + swimming * 62 + rifleStance * 8,
                rifleStance * 35, Mathf.Clamp(-localVelocity.x, -4, 4) + (loweredRifle - raisedRifle) * rifleStance * 20);
            torsoPose = torsoLean;
            PoseTorso(pelvisOffset, torsoLean);
            foreach (var leg in legs) PoseLeg(leg, pelvisOffset);
            PoseHands(pelvisOffset);
            PoseAimingHead();
            if (explorer.RifleSelected && explorer.Carrying == null) rifle.RefreshCloseClearance();
            if (articulatedFingers) PoseFingers(dt);
        }

        private void PoseTorso(Vector3 offset, Quaternion lean)
        {
            foreach (var name in TorsoParts)
            {
                if (!segments.TryGetValue(name, out var part)) continue;
                part.Node.position = transform.TransformPoint(PelvisPivot + offset + lean * (part.Position - PelvisPivot));
                part.Node.rotation = transform.rotation * lean * part.Rotation;
                if (name == "Head") { posedHeadBase = part.Node.position; posedHeadRotation = part.Node.rotation; }
            }
        }

        private void PrepareFoot(Leg leg, float phase)
        {
            var boot = leg.Boot;
            var motion = Mathf.Clamp01(explorer.WorldSpeed / 2.5f);
            // The shared cadence reaches a foot contact at phase zero. Stance
            // occupies the first half-cycle; the sole lifts only during swing.
            var cycle = Mathf.Repeat(phase / (Mathf.PI * 2), 1);
            var stride = Mathf.Cos(phase) * 0.25f * motion * (1 - crouch * 0.5f);
            var lift = cycle < 0.5f ? 0 : Mathf.Sin((cycle - 0.5f) * Mathf.PI * 2) * 0.12f * motion;
            var direction = new Vector3(localVelocity.x, 0, localVelocity.z).normalized;
            var foot = boot.Position + direction * stride + Vector3.up * lift;
            if (swimming > 0)
                foot = Vector3.Lerp(foot, new Vector3(leg.Sign * 0.15f, 0.9f + Mathf.Sin(phase) * 0.12f, -1.05f), swimming);
            else if (!explorer.IsGrounded) foot += Vector3.up * 0.12f;
            var footWorld = transform.TransformPoint(foot);
            var footRotation = transform.rotation * boot.Rotation;
            var soleWorld = footWorld + footRotation * leg.SoleOffset;
            leg.Planted = false;
            leg.HasGround = false;
            if (explorer.IsGrounded && swimming < 0.05f
                && Physics.Raycast(soleWorld + Vector3.up * 0.8f, Vector3.down, out var floor, 1.4f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                footRotation = Quaternion.FromToRotation(Vector3.up, floor.normal) * footRotation;
                // The authored sole marker, not the ankle/root height, is the
                // contact surface. This also removes controller skin clearance.
                footWorld = floor.point + Vector3.up * (0.004f + lift) - footRotation * leg.SoleOffset;
                leg.Planted = lift < 0.005f;
                leg.HasGround = true;
            }
            leg.Target = footWorld;
            leg.TargetRotation = footRotation;
        }

        private float RequiredPelvisLowering(Vector3 offset)
        {
            float lowering = 0;
            foreach (var leg in legs)
            {
                if (!leg.HasGround) continue;
                Vector3 difference = transform.TransformPoint(leg.Thigh.Position + offset) - leg.Target;
                float reach = leg.UpperLength + leg.LowerLength - 0.002f;
                float horizontalSquared = difference.x * difference.x + difference.z * difference.z;
                // Solve the vertical side of the hip-to-ankle reach triangle.
                // This includes actual terrain height, controller skin offset,
                // stride and look-down retraction instead of a guessed drop.
                float verticalReach = Mathf.Sqrt(Mathf.Max(0, reach * reach - horizontalSquared));
                lowering = Mathf.Max(lowering, difference.y - verticalReach);
            }
            return lowering;
        }

        private void PoseLeg(Leg leg, Vector3 pelvisOffset)
        {
            var thigh = leg.Thigh; var shin = leg.Shin; var boot = leg.Boot;
            var hip = transform.TransformPoint(thigh.Position + pelvisOffset);
            var knee = SolveJoint(hip, leg.Target, transform.forward, leg.UpperLength, leg.LowerLength);
            PoseSegment(thigh, hip, knee, shin.Position - thigh.Position);
            PoseSegment(shin, knee, leg.Target, boot.Position - shin.Position);
            boot.Node.SetPositionAndRotation(leg.Target, leg.TargetRotation);
        }

        public bool TryGetFootContact(int index, out Vector3 sole, out bool planted)
        {
            sole = default; planted = false;
            if (index < 0 || index >= legs.Count) return false;
            var leg = legs[index];
            sole = leg.Boot.Node.position + leg.Boot.Node.rotation * leg.SoleOffset;
            planted = leg.Planted;
            return true;
        }

        public bool TryGetLegReach(int index, out float required, out float available, out Vector3 hip, out Vector3 ankle)
        {
            required = available = 0;
            hip = ankle = default;
            if (index < 0 || index >= legs.Count) return false;
            var leg = legs[index];
            hip = leg.Thigh.Node.position; ankle = leg.Boot.Node.position;
            required = Vector3.Distance(hip, ankle);
            available = leg.UpperLength + leg.LowerLength - 0.002f;
            return true;
        }

        private void PoseHands(Vector3 pelvisOffset)
        {
            explorer.SetEmbodiedEyePosition(explorer.AuthoredEyePosition);
            // Resolve the whole held weapon against both real shoulder-to-wrist
            // chains before posing individual bones. Reset from Tick's authored
            // position, including when paused, so correction never accumulates.
            if (explorer.RifleSelected && explorer.Carrying == null)
            {
                ResolveShoulderedEye(pelvisOffset);
                rifle.ResetGripReachAdjustment();
                ConstrainRifleGrips(pelvisOffset);
            }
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
                rifle.GetFiringHandPose(out rightPalm, out rightRotation);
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

        private void ResolveShoulderedEye(Vector3 offset)
        {
            if (shoulderContact == null || !segments.TryGetValue("Head", out var head)) return;
            Vector3 naturalEye = head.Node.position + view.transform.rotation * head.Rotation * eyeOffsetFromHead;
            Vector3 contact = transform.TransformPoint(PelvisPivot + offset
                + torsoPose * (new Vector3(.140f, 1.460f, .091002f) - PelvisPivot));
            // Cloth around the shoulder shares upper-arm weights. Each pass
            // poses the actual arms, then samples those same three skinned
            // vertices; no mesh baking, allocations, or detached arm roots.
            for (int pass = 0; pass < 6; pass++)
            {
                Vector3 ocular = contact + view.transform.rotation
                    * (new Vector3(0, RifleOptic.AxisHeight, -.134f) - rifle.ButtstockContactLocal);
                rifle.SetShoulderEyeRelief(Vector3.Dot(ocular - naturalEye, view.transform.forward));
                Vector3 eye = contact - rifle.ShoulderReferenceOffset();
                explorer.SetEmbodiedEyePosition(Vector3.Lerp(explorer.AuthoredEyePosition,
                    transform.InverseTransformPoint(eye), rifleStance));
                rifle.ResetGripReachAdjustment();
                rifle.GetFiringHandPose(out var rightPalm, out var rightRotation);
                rifle.GetSupportHandPose(out var leftPalm, out var leftRotation);
                PoseArm("R", 1, rightPalm, rightRotation, offset);
                PoseArm("L", -1, leftPalm, leftRotation, offset);
                PoseAimingHead();
                contact = shoulderContact.Position;
            }
        }

        private void PoseAimingHead()
        {
            HeadTranslation = ModelEyeError = HeadTurn = 0;
            if (rifleStance <= 0 || !segments.TryGetValue("Head", out var head)) return;
            Vector3 desired = view.transform.position - posedHeadBase;
            Quaternion orientation = Quaternion.FromToRotation(posedHeadRotation * eyeOffsetFromHead, desired) * posedHeadRotation;
            head.Node.rotation = Quaternion.Slerp(posedHeadRotation, orientation, rifleStance);
            Vector3 adjustment = Vector3.ClampMagnitude(desired - head.Node.rotation * eyeOffsetFromHead,
                MaximumHeadTranslation) * rifleStance;
            head.Node.position = posedHeadBase + adjustment;
            HeadTranslation = adjustment.magnitude;
            HeadTurn = Quaternion.Angle(posedHeadRotation, head.Node.rotation);
            ModelEyeError = Vector3.Distance(view.transform.position, head.Node.position + head.Node.rotation * eyeOffsetFromHead);
        }

        private void PoseArm(string side, float sign, Vector3 palm, Quaternion handRotation, Vector3 pelvisOffset)
        {
            if (!segments.TryGetValue("UpperArm_" + side, out var upper)
                || !segments.TryGetValue("Forearm_" + side, out var forearm)
                || !segments.TryGetValue("Hand_" + side, out var hand)) return;
            var shoulder = transform.TransformPoint(PelvisPivot + pelvisOffset + torsoPose * (upper.Position - PelvisPivot));
            var finalRotation = handRotation * hand.Rotation;
            var wrist = palm - finalRotation * (sign > 0 ? rightPalmOffset : leftPalmOffset);
            var upperLength = Vector3.Distance(upper.Position, forearm.Position);
            var lowerLength = Vector3.Distance(forearm.Position, hand.Position);
            int index = sign > 0 ? 0 : 1;
            requestedPalms[index] = palm;
            expectedShoulders[index] = shoulder;
            float requestedReach = Vector3.Distance(shoulder, wrist);
            float availableReach = upperLength + lowerLength - .002f;
            // Clamp the endpoint itself, not only the elbow's law-of-cosines
            // distance. This also bounds temporary physics carry/swim contacts.
            Vector3 direction = wrist - shoulder;
            wrist = shoulder + (direction.sqrMagnitude > .000001f ? direction.normalized : Vector3.down)
                * Mathf.Clamp(direction.magnitude, Mathf.Abs(upperLength - lowerLength) + .002f, availableReach);
            var elbowHint = (transform.right * sign * 0.65f - transform.forward * 0.2f - Vector3.up).normalized;
            var elbow = SolveJoint(shoulder, wrist, elbowHint, upperLength, lowerLength);
            PoseSegment(upper, shoulder, elbow, forearm.Position - upper.Position);
            PoseSegment(forearm, elbow, wrist, hand.Position - forearm.Position);
            hand.Node.SetPositionAndRotation(wrist, finalRotation);
            armMetrics[index] = new ArmPoseMetrics { RequestedReach = requestedReach, AvailableReach = availableReach,
                UpperLength = upperLength, LowerLength = lowerLength };
        }

        public bool TryGetArmPose(int index, out ArmPoseMetrics result)
        {
            result = default;
            if (index < 0 || index > 1) return false;
            string side = index == 0 ? "R" : "L";
            if (!segments.TryGetValue("UpperArm_" + side, out var upper)
                || !segments.TryGetValue("Forearm_" + side, out var lower)
                || !segments.TryGetValue("Hand_" + side, out var hand)) return false;
            result = armMetrics[index];
            result.UpperError = Mathf.Abs(Vector3.Distance(upper.Node.position, lower.Node.position) - result.UpperLength);
            result.LowerError = Mathf.Abs(Vector3.Distance(lower.Node.position, hand.Node.position) - result.LowerLength);
            result.GripError = Vector3.Distance(hand.Node.position + hand.Node.rotation * (index == 0 ? rightPalmOffset : leftPalmOffset), requestedPalms[index]);
            result.ShoulderError = Vector3.Distance(upper.Node.position, expectedShoulders[index]);
            return result.UpperLength > .1f && result.LowerLength > .1f;
        }

        private bool ArmReachSphere(string side, Vector3 palm, Quaternion rotation, Vector3 offset,
            out Vector3 centre, out float radius)
        {
            centre = default; radius = 0;
            if (!segments.TryGetValue("UpperArm_" + side, out var upper)
                || !segments.TryGetValue("Forearm_" + side, out var lower)
                || !segments.TryGetValue("Hand_" + side, out var hand)) return false;
            Vector3 shoulder = transform.TransformPoint(PelvisPivot + offset + torsoPose * (upper.Position - PelvisPivot));
            Vector3 wrist = palm - rotation * hand.Rotation * (side == "R" ? rightPalmOffset : leftPalmOffset);
            centre = shoulder - wrist;
            radius = Vector3.Distance(upper.Position, lower.Position) + Vector3.Distance(lower.Position, hand.Position) - .018f;
            if (recordPrimaryReach)
            {
                reachGeometry[side == "R" ? 0 : 1] = new ArmReachGeometry
                {
                    side = side, shoulderBind = upper.Position, elbowBind = lower.Position, wristBind = hand.Position,
                    bindPalmOffset = side == "R" ? rightPalmOffset : leftPalmOffset,
                    effectivePalmVector = rotation * hand.Rotation * (side == "R" ? rightPalmOffset : leftPalmOffset),
                    shoulderWorld = shoulder, shoulderCamera = view.transform.InverseTransformPoint(shoulder),
                    palmWorld = palm, palmCamera = view.transform.InverseTransformPoint(palm),
                    wristWorld = wrist, wristCamera = view.transform.InverseTransformPoint(wrist),
                    cameraLocal = view.transform.localPosition, cameraWorld = view.transform.position,
                    pelvisOffset = offset, torsoAngles = torsoPose.eulerAngles,
                    rifleRootWorld = rifle.transform.position, rifleRootCamera = view.transform.InverseTransformPoint(rifle.transform.position),
                    upperLength = Vector3.Distance(upper.Position, lower.Position), lowerLength = Vector3.Distance(lower.Position, hand.Position),
                    availableReach = radius, requestedReach = Vector3.Distance(shoulder, wrist),
                    pelvisLowering = pelvisLowering, lookDownRetraction = lookDownRetraction
                };
            }
            return true;
        }

        public ArmReachGeometry CaptureReachGeometry(int index)
        {
            ArmReachGeometry result = reachGeometry[index];
            string side = index == 0 ? "R" : "L";
            if (segments.TryGetValue("Hand_" + side, out var hand))
            {
                result.actualWristWorld = hand.Node.position;
                result.actualPalmWorld = hand.Node.position + hand.Node.rotation * (index == 0 ? rightPalmOffset : leftPalmOffset);
            }
            result.appliedRifleTranslation = rifle.GripReachAdjustment;
            return result;
        }

        private void ConstrainRifleGrips(Vector3 offset)
        {
            recordPrimaryReach = RecordReachGeometry;
            Vector3 adjustment = FitRifleGrips(offset, true, out float violation);
            recordPrimaryReach = false;
            if (RecordReachGeometry)
                for (int i = 0; i < reachGeometry.Length; i++) reachGeometry[i].primaryViolation = violation;
            if (violation > .002f)
            {
                // A reload or obstructed low hold can leave the optical axis.
                // Preserve both human limb lengths with a minimal rigid shift;
                // never teleport the complete rifle behind the raised eye.
                adjustment = FitRifleGrips(offset, false, out violation);
                rifle.SetShoulderedContact(false);
            }
            rifle.ApplyGripReachAdjustment(adjustment);
        }

        private Vector3 FitRifleGrips(Vector3 offset, bool keepEyeRelief, out float violation)
        {
            violation = 0;
            rifle.GetFiringHandPose(out var rightPalm, out var rightRotation);
            rifle.GetSupportHandPose(out var leftPalm, out var leftRotation);
            if (!ArmReachSphere("R", rightPalm, rightRotation, offset, out var right, out float rightRadius)
                || !ArmReachSphere("L", leftPalm, leftRotation, offset, out var left, out float leftRadius)) return Vector3.zero;
            Vector3 axis = view.transform.forward;
            // First slide along the sight axis: this preserves real optical
            // alignment and lets the independently rendered lens adjust eye relief.
            float minimum = -1.2f, maximum = .3f;
            float eyeClearance = rifle.OpticAttached ? .216f : .16f;
            float nearLimit = eyeClearance - view.transform.InverseTransformPoint(rifle.transform.position).z;
            bool axial = AxisSphereInterval(right, rightRadius, axis, ref minimum, ref maximum)
                && AxisSphereInterval(left, leftRadius, axis, ref minimum, ref maximum);
            if (keepEyeRelief) minimum = Mathf.Max(minimum, nearLimit);
            Vector3 adjustment;
            if (axial && minimum <= maximum)
                adjustment = axis * Mathf.Clamp(0, minimum, maximum);
            else
            {
                // Extreme pitch or a cross-body charging pose can require a
                // small lateral/vertical weapon adjustment. Both hands move with
                // the same rigid gun, never with independently stretched bones.
                adjustment = Vector3.zero;
                for (int i = 0; i < 24; i++)
                {
                    adjustment = right + Vector3.ClampMagnitude(adjustment - right, rightRadius);
                    adjustment = left + Vector3.ClampMagnitude(adjustment - left, leftRadius);
                    if (keepEyeRelief) adjustment += axis * Mathf.Max(0, nearLimit - Vector3.Dot(adjustment, axis));
                }
            }
            violation = Mathf.Max(0, Mathf.Max((adjustment - right).magnitude - rightRadius, (adjustment - left).magnitude - leftRadius));
            return adjustment;
        }

        private static bool AxisSphereInterval(Vector3 centre, float radius, Vector3 axis, ref float minimum, ref float maximum)
        {
            float along = Vector3.Dot(centre, axis);
            float perpendicular = Mathf.Max(0, centre.sqrMagnitude - along * along);
            if (perpendicular > radius * radius) return false;
            float half = Mathf.Sqrt(radius * radius - perpendicular);
            minimum = Mathf.Max(minimum, along - half);
            maximum = Mathf.Min(maximum, along + half);
            return minimum <= maximum;
        }

        private void PoseFingers(float dt)
        {
            bool carrying = explorer.Carrying != null;
            bool rifleInHands = explorer.RifleSelected && !carrying;
            float rightTarget = carrying ? 0.65f : rifleInHands ? .94f : swimming > 0.5f ? 0.16f : 0.94f;
            float returnedSupport = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.4f, 1.56f, rifle.ReloadProgress * 2.05f));
            float leftTarget = carrying ? 0.65f : rifleInHands ? rifle.IsReloading ? Mathf.Lerp(.77f, .93f, returnedSupport) : 0.93f
                : swimming > 0.5f ? 0.15f : 0.23f;
            float response = explorer.IsPaused ? 1 : 1 - Mathf.Exp(-dt * 18);
            rightClosure = Mathf.Lerp(rightClosure, rightTarget, response);
            leftClosure = Mathf.Lerp(leftClosure, leftTarget, response);

            // Contact poses were fitted against the imported wood and
            // trigger geometry. The two hands do not close into the same fist.
            float supportHold = rifleInHands ? 1 : 0;
            float firingHold = supportHold;
            if (rifleInHands && rifle.IsReloading)
            {
                float elapsed = rifle.ReloadProgress * 2.05f;
                supportHold = elapsed < 1.4f
                    ? 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.08f, .3f, elapsed))
                    : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.4f, 1.56f, elapsed));
                firingHold = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.42f, 1.55f, elapsed))
                    * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.83f, 2.02f, elapsed)));
            }
            supportHold *= Mathf.Clamp01(leftClosure / .93f);
            firingHold *= Mathf.Clamp01(rightClosure / .94f);
            // The source rig includes a real index metacarpal. A small palm
            // arch lets the phalanges reach the trigger without length changes.
            if (segments.TryGetValue("PalmIndex_R", out var indexPalm))
                PoseDigit(indexPalm, new Vector3(-14 * firingHold, 0, 0));
            foreach (Digit digit in digits)
            {
                float closure = digit.Right ? rightClosure : leftClosure;
                float contact = digit.Right ? firingHold : supportHold;
                if (digit.Thumb)
                {
                    float sign = digit.Right ? 1 : -1;
                    var opposition = digit.Right ? new Vector3(21.7f, 11.6f, 79.4f) : new Vector3(34.7f, -68.6f, 13.6f);
                    PoseDigit(digit.Root, Vector3.Lerp(new Vector3(-10 * closure, sign * 48 * closure, sign * 8 * closure), opposition, contact));
                    PoseDigit(digit.Middle, new Vector3(Mathf.Lerp(-34 * closure, digit.Right ? -90 : -88, contact), 0, 0));
                    PoseDigit(digit.Tip, new Vector3(Mathf.Lerp(-28 * closure, digit.Right ? -80 : -71, contact), 0, 0));
                    continue;
                }
                float bend = closure;
                if (digit.Right && digit.Index && rifleInHands)
                    bend = Mathf.Lerp(0.42f, 0.76f, rifle.TriggerPull);
                var curl = RifleFingerCurl(digit);
                var root = new Vector3(curl.x, digit.Right && digit.Index ? -27 : 0, 0);
                if (digit.Right && digit.Index && rifleInHands)
                {
                    curl.y -= rifle.TriggerPull * 4;
                    curl.z -= rifle.TriggerPull * 2;
                }
                PoseDigit(digit.Root, Vector3.Lerp(new Vector3(-64 * bend * digit.Stagger, 0, 0), root, contact));
                PoseDigit(digit.Middle, new Vector3(Mathf.Lerp(-82 * bend, curl.y, contact), 0, 0));
                PoseDigit(digit.Tip, new Vector3(Mathf.Lerp(-52 * bend, curl.z, contact), 0, 0));
            }
        }

        private static Vector3 RifleFingerCurl(Digit digit)
        {
            if (digit.Right)
            {
                if (digit.Index) return new Vector3(-100, -7, -12);
                if (digit.Kind == DigitKind.Pinky) return new Vector3(-63.5f, -96.3f, -48.4f);
                if (digit.Kind == DigitKind.Ring) return new Vector3(-65.9f, -70.3f, -70);
                return new Vector3(-84.5f, -67.3f, -60.4f);
            }
            if (digit.Index) return new Vector3(-43.5f, -78.3f, -21.4f);
            if (digit.Kind == DigitKind.Pinky) return new Vector3(-57.5f, -44.3f, -6.4f);
            if (digit.Kind == DigitKind.Ring) return new Vector3(-59.9f, -62.3f, -58.4f);
            return new Vector3(-65.5f, -53.3f, -6.4f);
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
            var distance = Mathf.Clamp(difference.magnitude, Mathf.Abs(upper - lower) + 0.002f, upper + lower - 0.002f);
            var forward = difference.sqrMagnitude > 0.0001f ? difference.normalized : Vector3.down;
            var bend = Vector3.ProjectOnPlane(hint, forward).normalized;
            if (bend.sqrMagnitude < 0.01f)
                bend = Vector3.Cross(forward, Mathf.Abs(forward.x) < .8f ? Vector3.right : Vector3.up).normalized;
            var along = (upper * upper - lower * lower + distance * distance) / (2 * distance);
            var height = Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
            return start + forward * along + bend * height;
        }
    }
}

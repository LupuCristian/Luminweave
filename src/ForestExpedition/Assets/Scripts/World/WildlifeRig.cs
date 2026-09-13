using System.Collections.Generic;
using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>Named anatomical joints, planted hooves and species-specific secondary motion.</summary>
    public sealed class WildlifeRig
    {
        private sealed class Joint
        {
            public Transform Bone;
            public Quaternion Rest;
            public Vector3 Position;
            public Vector3 Right, Up, Forward;
            public Vector3 Scale;
            public float Side;
        }

        private sealed class Leg
        {
            public Transform[] Bones;
            public Quaternion[] Rest;
            public float[] Lengths;
            public Vector3[] Solve;
            public Vector3 Nominal;
            public Quaternion HoofOrientation;
            public float Phase;
            public float FootHeight;
            public Vector3 SoleOffset;
            public bool Back, Initialized, Swinging, Correcting;
            public float Cycle, CorrectionProgress, CorrectionDuration;
            public Vector3 Plant, SwingStart, SwingTarget, Target;
        }

        [System.Serializable]
        public struct FootContact
        {
            public string leg;
            public Vector3 hip, target, sole;
            public float clearance, targetError, reach, requiredReach, cycle, bodyLowering;
            public bool planted;
        }

        private readonly Dictionary<string, Joint> joints = new Dictionary<string, Joint>();
        private readonly List<Leg> legs = new List<Leg>();
        private readonly RaycastHit[] groundHits = new RaycastHit[12];
        private readonly Transform actor;
        private readonly Transform visual;
        private readonly ForestWorld world;
        private readonly bool skinned;
        private readonly Quaternion visualRotation;
        private readonly Vector3 visualPosition;
        private float wingExtension;
        private float headLowering;
        private float bodyLowering;
        private bool surfaceInitialized;
        private readonly RabbitAnimation rabbitAnimation;

        public WildlifeRig(Transform owner, Transform model, ForestWorld forest)
        {
            actor = owner;
            visual = model;
            world = forest;
            skinned = model.GetComponentInChildren<SkinnedMeshRenderer>() != null;
            if (model.GetComponentInChildren<Animation>() != null) rabbitAnimation = new RabbitAnimation(model);
            visualRotation = model.localRotation;
            visualPosition = model.localPosition;
            foreach (Transform bone in model.GetComponentsInChildren<Transform>())
                if (!joints.ContainsKey(bone.name)) joints.Add(bone.name, new Joint { Bone = bone });
            if (!skinned)
            {
                Parent("DeerJaw", "DeerHead");
                Parent("DeerEar_L", "DeerHead");
                Parent("DeerEar_R", "DeerHead");
            }
            AddLeg(false, "L", 0);
            AddLeg(false, "R", 0.5f);
            AddLeg(true, "L", 0.62f);
            AddLeg(true, "R", 0.12f);
            foreach (Joint joint in joints.Values)
            {
                joint.Rest = joint.Bone.localRotation;
                joint.Position = joint.Bone.localPosition;
                joint.Right = joint.Bone.InverseTransformDirection(actor.right);
                joint.Up = joint.Bone.InverseTransformDirection(actor.up);
                joint.Forward = joint.Bone.InverseTransformDirection(actor.forward);
                joint.Scale = joint.Bone.localScale;
                joint.Side = Mathf.Sign(actor.InverseTransformPoint(joint.Bone.position).x);
            }
        }

        public Transform Bone(string name) => joints.TryGetValue(name, out Joint joint) ? joint.Bone : null;

        private void Parent(string childName, string parentName)
        {
            Transform child = Bone(childName), parent = Bone(parentName);
            if (child != null && parent != null) child.SetParent(parent, true);
        }

        private void AddLeg(bool back, string side, float phase)
        {
            string position = back ? "Back" : "Front";
            var names = new List<string> { "DeerLeg" + position + "_" + side };
            string knee = "DeerKnee" + position + "_" + side;
            if (Bone(knee) != null) names.Add(knee);
            if (back && Bone("DeerHockBack_" + side) != null) names.Add("DeerHockBack_" + side);
            names.Add("DeerHoof" + position + "_" + side);
            var bones = new Transform[names.Count];
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i] = Bone(names[i]);
                if (bones[i] == null) return;
                if (i > 0 && !skinned) bones[i].SetParent(bones[i - 1], true);
            }
            var leg = new Leg { Bones = bones, Rest = new Quaternion[bones.Length], Lengths = new float[bones.Length - 1],
                Solve = new Vector3[bones.Length], Nominal = actor.InverseTransformPoint(bones[bones.Length - 1].position),
                HoofOrientation = Quaternion.Inverse(actor.rotation) * bones[bones.Length - 1].rotation,
                Phase = phase, Back = back };
            leg.FootHeight = Mathf.Max(0.025f, leg.Nominal.y);
            Transform sole = Bone("DeerSole" + position + "_" + side);
            Transform hoof = bones[bones.Length - 1];
            leg.SoleOffset = sole != null ? hoof.InverseTransformPoint(sole.position)
                : hoof.InverseTransformVector(Vector3.down * leg.FootHeight);
            for (int i = 0; i < bones.Length; i++)
            {
                leg.Rest[i] = bones[i].localRotation;
                if (i > 0) leg.Lengths[i - 1] = Vector3.Distance(bones[i].position, bones[i - 1].position);
            }
            legs.Add(leg);
        }

        public void Reset(bool perched)
        {
            rabbitAnimation?.Reset(actor.position.x * 0.37f + actor.position.z * 0.13f);
            foreach (Joint joint in joints.Values)
            {
                joint.Bone.localRotation = joint.Rest;
                joint.Bone.localPosition = joint.Position;
                joint.Bone.localScale = joint.Scale;
            }
            foreach (Leg leg in legs) { leg.Initialized = false; leg.Correcting = false; }
            wingExtension = perched ? 0 : 1;
            headLowering = 0;
            bodyLowering = 0;
            surfaceInitialized = false;
        }

        public void ShiftOrigin(Vector3 shift)
        {
            foreach (Leg leg in legs)
            {
                leg.Plant -= shift;
                leg.SwingStart -= shift;
                leg.SwingTarget -= shift;
                leg.Target -= shift;
            }
        }

        public void Tick(WildlifeKind kind, WildlifeActivity activity, WildlifeMood mood,
            float speed, float gait, float phase, float dt, bool perched, float bank)
        {
            if (kind == WildlifeKind.Rabbit)
            {
                rabbitAnimation?.Tick(mood, speed);
                Ground(actor.position, out Vector3 rabbitGroundNormal);
                visual.localRotation = Quaternion.FromToRotation(Vector3.up, actor.InverseTransformDirection(rabbitGroundNormal)) * visualRotation;
                return;
            }
            if (kind == WildlifeKind.Trout)
            {
                float amplitude = mood == WildlifeMood.Fleeing ? 26 : 12;
                Pose("TroutTail", new Vector3(0, Mathf.Sin(phase) * amplitude, 0));
                Pose("TroutPectoral_L", new Vector3(0, 0, Mathf.Sin(phase * 0.6f) * 8));
                Pose("TroutPectoral_R", new Vector3(0, 0, -Mathf.Sin(phase * 0.6f) * 8));
                Pose("TroutPelvic_L", new Vector3(0, 0, Mathf.Sin(phase * 0.6f + 0.6f) * 4));
                Pose("TroutPelvic_R", new Vector3(0, 0, -Mathf.Sin(phase * 0.6f + 0.6f) * 4));
                visual.localRotation = visualRotation * Quaternion.Euler(0, Mathf.Sin(phase) * 1.5f, bank);
                return;
            }
            if (kind == WildlifeKind.Raven)
            {
                wingExtension = Mathf.MoveTowards(wingExtension, perched ? 0 : 1, dt * 2.5f);
                float glide = activity == WildlifeActivity.Gliding ? 0.22f : 1;
                float flap = Mathf.Lerp(2, Mathf.Sin(phase) * 36 * glide, wingExtension);
                float fold = Mathf.Lerp(82, 0, wingExtension);
                FoldWing("RavenWing_L", fold, flap);
                FoldWing("RavenWing_R", fold, flap);
                Pose("RavenFeet", new Vector3(wingExtension * 54, 0, 0));
                Pose("RavenTail", new Vector3(perched ? -3 : Mathf.Sin(phase * 0.5f) * 5, 0, -bank * 0.12f));
                float peck = activity == WildlifeActivity.Foraging ? Mathf.Pow(Mathf.Max(0, Mathf.Sin(Time.time * 4.3f)), 4) : 0;
                Pose("RavenHead", new Vector3(peck * 43 + (perched ? Mathf.Sin(Time.time * 0.7f) * 5 : 0),
                    Mathf.Sin(Time.time * 0.47f + phase * 0.02f) * (perched ? 23 : 5), 0));
                visual.localRotation = visualRotation * Quaternion.Euler(perched ? -10 + peck * 9 : 0, 0, bank);
                return;
            }

            bool feeding = activity == WildlifeActivity.Grazing || activity == WildlifeActivity.Drinking;
            headLowering = Mathf.MoveTowards(headLowering, feeding ? 1 : 0, dt * 0.65f);
            float alert = mood == WildlifeMood.Alert || mood == WildlifeMood.Fleeing ? 1 : 0;
            Pose("DeerHead", new Vector3(headLowering * (skinned ? 103 : 91) - alert * 7,
                Mathf.Sin(Time.time * 0.47f + phase * 0.01f) * (feeding ? 2 : 10), 0));
            Pose("DeerSkull", new Vector3(headLowering * -12, 0, 0));
            Pose("DeerJaw", new Vector3(feeding ? (Mathf.Sin(Time.time * 5.7f) + 1) * 2.5f : 0, 0, 0));
            Pose("DeerEar_L", new Vector3(0, Mathf.Sin(Time.time * 0.83f) * 18 - alert * 12, 0));
            Pose("DeerEar_R", new Vector3(0, Mathf.Sin(Time.time * 0.61f + 2) * 15 + alert * 12, 0));
            Pose("DeerTail", new Vector3(0, Mathf.Sin(Time.time * 1.6f) * 9, alert * 14));
            Ground(actor.position, out Vector3 surfaceNormal);
            Quaternion slope = Quaternion.FromToRotation(Vector3.up, actor.InverseTransformDirection(surfaceNormal));
            slope = Quaternion.RotateTowards(Quaternion.identity, slope, 24);
            Quaternion surfaceRotation = slope * visualRotation;
            visual.localRotation = surfaceInitialized
                ? Quaternion.Slerp(visual.localRotation, surfaceRotation, 1 - Mathf.Exp(-dt * 7)) : surfaceRotation;
            surfaceInitialized = true;
            visual.localPosition = visualPosition + Vector3.up * (Mathf.Sin(Time.time * 1.7f) * 0.0025f - (skinned ? headLowering * 0.12f : 0)
                + Mathf.Abs(Mathf.Sin(gait * Mathf.PI * 2)) * Mathf.Min(speed * 0.002f, 0.015f));
            float stride = mood == WildlifeMood.Fleeing ? 1.45f : 0.55f;
            foreach (Leg leg in legs) UpdateFootTarget(leg, gait, speed, stride, dt);
            float compression = 0;
            foreach (Leg leg in legs)
            {
                if (leg.Swinging) continue;
                Vector3 goal = leg.Target;
                Vector3 hip = leg.Bones[0].position;
                Vector3 flat = Vector3.ProjectOnPlane(hip - goal, Vector3.up);
                float reach = 0;
                foreach (float length in leg.Lengths) reach += length;
                reach *= 0.985f;
                float verticalReach = Mathf.Sqrt(Mathf.Max(0.001f, reach * reach - flat.sqrMagnitude));
                compression = Mathf.Max(compression, hip.y - goal.y - verticalReach);
            }
            float requiredLowering = Mathf.Clamp(compression, 0, 0.17f);
            bodyLowering = requiredLowering > bodyLowering ? requiredLowering
                : Mathf.MoveTowards(bodyLowering, requiredLowering, dt * 0.6f);
            visual.localPosition -= Vector3.up * bodyLowering;
            foreach (Leg leg in legs) PlaceLeg(leg);
        }

        public void FreezeRabbitDeath() => rabbitAnimation?.FreezeDeath();

        private void UpdateFootTarget(Leg leg, float gait, float speed, float stride, float dt)
        {
            float cycle = Mathf.Repeat(gait + leg.Phase, 1);
            leg.Cycle = cycle;
            float stance = Mathf.Lerp(0.60f, 0.36f, Mathf.Clamp01(speed / 4));
            bool swinging = speed > 0.05f && cycle > stance;
            Vector3 nominal = actor.TransformPoint(leg.Nominal);
            if (!leg.Initialized)
            {
                leg.Plant = FootTarget(leg, nominal);
                leg.Initialized = true;
                leg.Swinging = false;
            }
            if (leg.Correcting)
            {
                leg.CorrectionProgress = Mathf.Min(1, leg.CorrectionProgress + dt / leg.CorrectionDuration);
                float progress = leg.CorrectionProgress;
                float remainingTravel = speed * leg.CorrectionDuration * (1 - progress);
                float stanceLead = speed > 0.05f ? stride * stance * 0.5f : 0;
                leg.SwingTarget = FootTarget(leg, nominal + actor.forward * (remainingTravel + stanceLead));
                leg.Target = Vector3.Lerp(leg.SwingStart, leg.SwingTarget, Mathf.SmoothStep(0, 1, progress))
                    + Vector3.up * Mathf.Sin(progress * Mathf.PI) * 0.065f;
                leg.Swinging = progress < 1;
                if (!leg.Swinging)
                {
                    leg.Correcting = false; leg.Plant = leg.SwingTarget;
                    // Recovery ends at touchdown, which is the start of a fresh stance.
                    leg.Phase = Mathf.Repeat(-gait, 1); leg.Cycle = 0;
                }
                return;
            }
            if (swinging && !leg.Swinging)
            {
                leg.SwingStart = leg.Plant;
                // The hip keeps moving throughout swing. Predict that travel and land
                // half a stance ahead, so the following planted interval remains reachable.
                leg.SwingTarget = FootTarget(leg, nominal + actor.forward * (stride * (1 - cycle + stance * 0.5f)));
            }
            if (swinging)
                leg.SwingTarget = Vector3.Lerp(leg.SwingTarget,
                    FootTarget(leg, nominal + actor.forward * (stride * (1 - cycle + stance * 0.5f))),
                    1 - Mathf.Exp(-dt * 14));
            if (!swinging && leg.Swinging) leg.Plant = leg.SwingTarget;
            leg.Swinging = swinging;
            leg.Target = leg.Plant;
            if (swinging)
            {
                float progress = (cycle - stance) / (1 - stance);
                leg.Target = Vector3.Lerp(leg.SwingStart, leg.SwingTarget, Mathf.SmoothStep(0, 1, progress))
                    + Vector3.up * Mathf.Sin(progress * Mathf.PI) * Mathf.Clamp(0.06f + speed * 0.02f, 0.06f, 0.18f);
            }
            float displacement = Vector3.ProjectOnPlane(leg.Plant - nominal, Vector3.up).magnitude;
            if (!swinging && displacement > (speed <= 0.05f ? 0.18f : 0.43f))
            {
                // Turning on the spot or an external push needs a small real step.
                leg.Correcting = true; leg.CorrectionProgress = 0; leg.Swinging = true;
                leg.CorrectionDuration = speed > 0.05f ? Mathf.Clamp(stride * (1 - stance) / speed, 0.10f, 0.22f) : 0.22f;
                leg.SwingStart = leg.Bones[leg.Bones.Length - 1].position;
                float lead = speed > 0.05f ? speed * leg.CorrectionDuration + stride * stance * 0.5f : 0;
                leg.SwingTarget = FootTarget(leg, nominal + actor.forward * lead);
                leg.Target = leg.SwingStart;
            }
        }

        private void PlaceLeg(Leg leg)
        {
            Vector3 target = leg.Target;
            for (int i = 0; i < leg.Bones.Length; i++)
            {
                leg.Bones[i].localRotation = leg.Rest[i];
                leg.Solve[i] = leg.Bones[i].position;
            }
            Vector3 hip = leg.Solve[0];
            leg.Solve[1] += actor.forward * (leg.Back ? 0.03f : -0.025f);
            int last = leg.Solve.Length - 1;
            for (int iteration = 0; iteration < 7; iteration++)
            {
                leg.Solve[last] = target;
                for (int i = last - 1; i >= 0; i--)
                    leg.Solve[i] = leg.Solve[i + 1] + (leg.Solve[i] - leg.Solve[i + 1]).normalized * leg.Lengths[i];
                leg.Solve[0] = hip;
                for (int i = 1; i <= last; i++)
                    leg.Solve[i] = leg.Solve[i - 1] + (leg.Solve[i] - leg.Solve[i - 1]).normalized * leg.Lengths[i - 1];
            }
            for (int i = 0; i < last; i++)
            {
                Vector3 current = leg.Bones[i + 1].position - leg.Bones[i].position;
                Vector3 desired = leg.Solve[i + 1] - leg.Solve[i];
                leg.Bones[i].rotation = Quaternion.FromToRotation(current, desired) * leg.Bones[i].rotation;
            }
            Ground(target + actor.rotation * leg.HoofOrientation * leg.SoleOffset, out Vector3 normal);
            Vector3 forward = Vector3.ProjectOnPlane(actor.forward, normal).normalized;
            leg.Bones[last].rotation = Quaternion.LookRotation(forward, normal) * leg.HoofOrientation;
        }

        private Vector3 FootTarget(Leg leg, Vector3 ankle)
        {
            Vector3 sole = ankle + actor.rotation * leg.HoofOrientation * leg.SoleOffset;
            Vector3 ground = Ground(sole, out Vector3 normal);
            Vector3 forward = Vector3.ProjectOnPlane(actor.forward, normal).normalized;
            Quaternion rotation = Quaternion.LookRotation(forward, normal) * leg.HoofOrientation;
            return ground - rotation * leg.SoleOffset + normal * 0.003f;
        }

        public bool TryGetFootContact(int index, out Vector3 sole, out float clearance, out bool planted)
        {
            sole = Vector3.zero; clearance = 0; planted = false;
            if (index < 0 || index >= legs.Count) return false;
            Leg leg = legs[index];
            sole = leg.Bones[leg.Bones.Length - 1].TransformPoint(leg.SoleOffset);
            clearance = sole.y - Ground(sole, out _).y;
            planted = leg.Initialized && !leg.Swinging;
            return true;
        }

        public FootContact GetFootDiagnostics(int index)
        {
            if (index < 0 || index >= legs.Count) return default;
            Leg leg = legs[index];
            TryGetFootContact(index, out Vector3 sole, out float clearance, out bool planted);
            float reach = 0;
            foreach (float length in leg.Lengths) reach += length;
            return new FootContact { leg = leg.Bones[0].name, hip = leg.Bones[0].position,
                target = leg.Target, sole = sole, clearance = clearance, planted = planted,
                targetError = Vector3.Distance(leg.Bones[leg.Bones.Length - 1].position, leg.Target),
                reach = reach, requiredReach = Vector3.Distance(leg.Bones[0].position, leg.Target),
                cycle = leg.Cycle, bodyLowering = bodyLowering };
        }

        private Vector3 Ground(Vector3 position, out Vector3 normal)
        {
            normal = Vector3.up;
            Vector3 point = new Vector3(position.x, world.HeightAt(position), position.z);
            float nearest = float.MaxValue;
            int count = Physics.RaycastNonAlloc(position + Vector3.up * 0.65f, Vector3.down, groundHits, 1.7f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = groundHits[i];
                if (hit.collider.GetComponentInParent<WildlifeActor>() != null || hit.distance >= nearest) continue;
                if (!(hit.collider is TerrainCollider) && hit.collider.attachedRigidbody != null) continue;
                nearest = hit.distance;
                point = hit.point;
                normal = hit.normal;
            }
            return point;
        }

        private void Pose(string name, Vector3 angles)
        {
            if (joints.TryGetValue(name, out Joint joint))
                joint.Bone.localRotation = joint.Rest * Quaternion.AngleAxis(angles.y, joint.Up)
                    * Quaternion.AngleAxis(angles.x, joint.Right) * Quaternion.AngleAxis(angles.z, joint.Forward);
        }

        private void FoldWing(string name, float fold, float flap)
        {
            if (!joints.TryGetValue(name, out Joint joint)) return;
            // FBX handedness can swap authored left/right. Use the actual shoulder side.
            Pose(name, new Vector3(-45 * (1 - wingExtension), joint.Side * fold, joint.Side * flap));
            float span = Mathf.Lerp(0.62f, 1, wingExtension);
            float chord = Mathf.Lerp(0.68f, 1, wingExtension);
            Vector3 factor = Vector3.zero;
            for (int axis = 0; axis < 3; axis++)
                factor[axis] = Mathf.Sqrt(joint.Right[axis] * joint.Right[axis] * span * span
                    + joint.Up[axis] * joint.Up[axis] + joint.Forward[axis] * joint.Forward[axis] * chord * chord);
            joint.Bone.localScale = Vector3.Scale(joint.Scale, factor);
        }
    }
}

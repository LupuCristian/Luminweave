using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using ForestExpedition.World;

namespace ForestExpedition.Player
{
    /// <summary>Fictional game rifle with ammunition, reload, recoil and physical cartridge cases.</summary>
    public sealed class RifleWeapon : MonoBehaviour
    {
        public const int MagazineCapacity = 30;
        private FirstPersonExplorer explorer;
        private Camera view;
        private Transform muzzle;
        private Transform rightGrip;
        private Transform leftGrip;
        private Transform chargingGrip, ejection;
        private Renderer[] equipmentRenderers;
        private Vector3 authoredPosePosition;
        private Light flash;
        private Material brass;
        private readonly Rigidbody[] cases = new Rigidbody[14];
        private readonly float[] caseExpiry = new float[14];
        private int caseCursor;
        private float cooldown;
        private float reloadRemaining;
        private float recoil;
        private float aimBlend;
        private float flashRemaining;
        private Transform model;
        private Transform magazine, bolt, trigger;
        private Vector3 magazineRest, boltRest;
        private Quaternion magazineRotation, triggerRotation;
        private float cameraRecovery, recoilVelocity, reloadElapsed;
        private Vector2 sway;
        private Vector3 positionInertia, positionInertiaVelocity;
        private float sprintBlend, obstructionBlend, landingOffset, landingVelocity;
        private bool firingHeld;
        private GameObject flightRoot, impactRoot, audioRoot;
        public RifleAudio Sound { get; private set; }
        public RifleOptic Optic { get; private set; }
        public BallisticProjectileSystem Projectiles { get; private set; }
        public BallisticImpactEffects BallisticEffects { get; private set; }
        public int LastProjectileId { get; private set; }
        public Vector3 MuzzlePosition => muzzle.position;
        public int Ammunition { get; private set; } = MagazineCapacity;
        public int Reserve { get; private set; } = 150;
        public bool InfiniteReserve { get; private set; } = true;
        public bool OpticAttached => Optic != null && Optic.Equipped;
        public int TracerInterval { get; set; } = 1;
        public bool IsReloading => reloadRemaining > 0;
        public float AimBlend => aimBlend;
        public float ReloadProgress => IsReloading ? Mathf.Clamp01(reloadElapsed / 2.05f) : 0;
        public float CloseClearance { get; private set; } = 1;
        public const float ShotInterval = 0.10f;
        public float TriggerPull => Mathf.Clamp01(cooldown / ShotInterval);
        public Vector3 RightGripPosition => rightGrip != null ? rightGrip.position : transform.TransformPoint(new Vector3(0, -0.1f, 0));
        public Vector3 LeftGripPosition => leftGrip != null
            ? leftGrip.position - transform.forward * .025f + transform.up * .040f
            : transform.TransformPoint(new Vector3(0, .005f, .18f));
        public Quaternion GripRotation => transform.rotation;
        public Vector3 ChargingHandlePosition => chargingGrip != null ? chargingGrip.position
            : transform.TransformPoint(new Vector3(.048f, .032f, .088f));
        public Vector3 EjectionPosition => ejection != null ? ejection.position
            : transform.TransformPoint(new Vector3(.029f, .035f, .06f));
        public Vector3 GripReachAdjustment { get; private set; }
        public bool HasShoulderedContact { get; private set; } = true;
        public Vector3 ButtstockContactLocal { get; private set; }
        public Bounds ButtstockRearLocal { get; private set; }
        public Vector3 ButtstockContactPosition => transform.TransformPoint(ButtstockContactLocal);
        public float ShoulderEyeRelief { get; private set; } = .12f;

        internal Vector3 ShoulderReferenceOffset()
        {
            Vector3 aim = new Vector3(0, OpticAttached ? -RifleOptic.AxisHeight : -.075f,
                OpticAttached ? .134f + ShoulderEyeRelief : .265f);
            Vector3 position = Vector3.Lerp(new Vector3(.17f, -.19f, .32f), aim, aimBlend);
            if (explorer.IsCrouching) position.z -= .018f * (1 - aimBlend);
            Quaternion rotation = Quaternion.Euler(0, (1 - aimBlend) * -8, 0);
            return view.transform.rotation * (position + rotation * ButtstockContactLocal);
        }

        internal void SetShoulderEyeRelief(float distance)
        {
            float next = Mathf.Clamp(distance, .10f, .186f);
            float change = OpticAttached ? (next - ShoulderEyeRelief) * aimBlend : 0;
            ShoulderEyeRelief = next;
            authoredPosePosition.z += change;
            transform.localPosition += Vector3.forward * change;
        }

        public void GetFiringHandPose(out Vector3 position, out Quaternion rotation)
        {
            position = RightGripPosition;
            rotation = GripRotation * Quaternion.Euler(12, 0, -90);
            if (!IsReloading) return;
            float reach = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.42f, 1.55f, reloadElapsed))
                * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.83f, 2.02f, reloadElapsed)));
            position = Vector3.Lerp(position, ChargingHandlePosition, reach);
            rotation = Quaternion.Slerp(rotation, GripRotation * Quaternion.Euler(8, 0, -105), reach);
        }

        internal void ResetGripReachAdjustment()
        {
            transform.localPosition = authoredPosePosition;
            GripReachAdjustment = Vector3.zero;
            HasShoulderedContact = true;
        }

        internal void SetShoulderedContact(bool shouldered) => HasShoulderedContact = shouldered;

        internal void ApplyGripReachAdjustment(Vector3 translation)
        {
            transform.position += translation;
            GripReachAdjustment = translation;
        }

        internal float MaximumEquipmentDepth(Camera camera)
        {
            float maximum = float.NegativeInfinity;
            if (equipmentRenderers == null) return maximum;
            Matrix4x4 cameraSpace = camera.transform.worldToLocalMatrix;
            foreach (Renderer renderer in equipmentRenderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                Bounds bounds = renderer.localBounds;
                Matrix4x4 matrix = cameraSpace * renderer.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = bounds.center + Vector3.Scale(bounds.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                    maximum = Mathf.Max(maximum, matrix.MultiplyPoint3x4(point).z);
                }
            }
            return maximum;
        }

        public void GetSupportHandPose(out Vector3 position, out Quaternion rotation)
        {
            var support = LeftGripPosition;
            // The authored wrist-to-palm vector is (0,-.09,+.04).
            // A cylinder grip aligns the finger row with the real handguard.
            // Its marker lies inside the grasp; the leather palm rests below it.
            var supportRotation = GripRotation * Quaternion.Euler(-90, 90, 0);
            position = support;
            rotation = supportRotation;
            if (!IsReloading) return;
            var magazineGrip = magazine != null
                ? magazine.TransformPoint(new Vector3(-0.018f, -0.1f, 0.025f))
                : transform.TransformPoint(new Vector3(-0.018f, -0.135f, 0.045f));
            var magazineGripRotation = GripRotation * Quaternion.Euler(0, 0, 90);
            if (reloadElapsed < 1.4f)
            {
                var reach = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.08f, 0.3f, reloadElapsed));
                position = Vector3.Lerp(support, magazineGrip, reach);
                rotation = Quaternion.Slerp(supportRotation, magazineGripRotation, reach);
            }
            else
            {
                // The support hand settles back under the handguard while the
                // firing hand operates the right-side charging handle.
                var returnToGrip = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.4f, 1.56f, reloadElapsed));
                position = Vector3.Lerp(magazineGrip, support, returnToGrip);
                rotation = Quaternion.Slerp(magazineGripRotation, supportRotation, returnToGrip);
            }
        }

        public void Initialize(FirstPersonExplorer player, Camera camera, Transform visual)
        {
            explorer = player;
            view = camera;
            if (visual != null)
            {
                model = visual;
                visual.SetParent(transform, false);
                foreach (var node in visual.GetComponentsInChildren<Transform>())
                {
                    node.gameObject.layer = 2;
                    if (node.name == "Grip_R") rightGrip = node;
                    if (node.name == "Grip_L") leftGrip = node;
                    if (node.name == "Muzzle" || node.name == "RifleMuzzle") muzzle = node;
                    if (node.name == "RifleMagazine") magazine = node;
                    if (node.name == "RifleBolt") bolt = node;
                    if (node.name == "RifleTrigger") trigger = node;
                    if (node.name == "RifleBoltGrip") chargingGrip = node;
                    if (node.name == "RifleEjection") ejection = node;
                }
                foreach (var shape in visual.GetComponentsInChildren<Collider>()) shape.enabled = false;
                if (chargingGrip != null && bolt != null) chargingGrip.SetParent(bolt, true);
                foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.renderingLayerMask = ExplorerBody.RenderingLayer;
                }
            }
            if (muzzle == null)
            {
                muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(transform, false);
                muzzle.localPosition = new Vector3(0, 0.03f, 0.67f);
            }
            flash = muzzle.gameObject.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.range = 4;
            flash.color = new Color(1, 0.55f, 0.16f);
            flash.intensity = 500;
            var flashData = flash.gameObject.AddComponent<HDAdditionalLightData>();
            flashData.volumetricDimmer = 0.25f;
            flash.enabled = false;
            audioRoot = new GameObject("Recorded rifle sound presentation");
            Sound = audioRoot.AddComponent<RifleAudio>();
            Sound.Initialize();
            explorer.PauseChanged += OnPauseChanged;
            explorer.Landed += OnLanded;
            if (magazine != null) { magazineRest = magazine.localPosition; magazineRotation = magazine.localRotation; }
            if (bolt != null) boltRest = bolt.localPosition;
            if (trigger != null) triggerRotation = trigger.localRotation;
            impactRoot = new GameObject("Ballistic impact presentation");
            BallisticEffects = impactRoot.AddComponent<BallisticImpactEffects>();
            BallisticEffects.Initialize();
            flightRoot = new GameObject("Swept projectile simulation");
            Projectiles = flightRoot.AddComponent<BallisticProjectileSystem>();
            Projectiles.Initialize(explorer, BallisticEffects);
            CreateCases();
            Optic = gameObject.AddComponent<RifleOptic>();
            Optic.Initialize(this, explorer, view);
            equipmentRenderers = GetComponentsInChildren<Renderer>(true);
            MeasureButtstock();
            UpdatePose(0, 0, 0);
        }

        private void MeasureButtstock()
        {
            if (model == null) return;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name != "RifleWood" || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
                Matrix4x4 matrix = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Vector3[] vertices = filter.sharedMesh.vertices;
                float rear = float.MaxValue;
                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                    rear = Mathf.Min(rear, vertices[i].z);
                }
                bool first = true; Bounds bounds = default;
                foreach (Vector3 vertex in vertices)
                {
                    if (vertex.z > rear + .008f) continue;
                    if (first) { bounds = new Bounds(vertex, Vector3.zero); first = false; }
                    else bounds.Encapsulate(vertex);
                }
                ButtstockRearLocal = bounds;
                ButtstockContactLocal = new Vector3(bounds.center.x, bounds.center.y, rear);
            }
        }

        public void Tick(float seconds, bool aiming, bool firing, bool reload, float gait, float speed)
        {
            firingHeld = firing;
            cooldown = Mathf.Max(0, cooldown - seconds);
            recoil = Mathf.SmoothDamp(recoil, 0, ref recoilVelocity, 0.115f, 15, seconds);
            var recovered = Mathf.Min(cameraRecovery, seconds * 1.15f);
            cameraRecovery -= recovered;
            if (recovered > 0) explorer.AddViewRecoil(-recovered, 0);
            var desiredSway = explorer.ViewAngularVelocity * 0.012f;
            sway = Vector2.Lerp(sway, Vector2.ClampMagnitude(desiredSway, 5), 1 - Mathf.Exp(-seconds * 8));
            if (reload) BeginReload();
            if (reloadRemaining > 0)
            {
                reloadRemaining = Mathf.Max(0, reloadRemaining - seconds);
                reloadElapsed += seconds;
                Sound.TickReload(reloadElapsed, transform.position);
                if (reloadRemaining <= 0)
                {
                    var count = InfiniteReserve ? MagazineCapacity - Ammunition : Mathf.Min(MagazineCapacity - Ammunition, Reserve);
                    Ammunition += count;
                    if (!InfiniteReserve) Reserve -= count;
                }
            }
            else if (firing) TryFire();
            aimBlend = Mathf.Lerp(aimBlend, aiming && explorer.IsAimingRifle ? 1 : 0, 1 - Mathf.Exp(-seconds * 13));
            UpdatePose(gait, speed, seconds);
            UpdateMechanism();
        }

        private void LateUpdate()
        {
            flashRemaining = Mathf.Max(0, flashRemaining - Time.deltaTime);
            if (flash != null) flash.enabled = flashRemaining > 0;
            for (var i = 0; i < cases.Length; i++)
                if (cases[i] != null && cases[i].gameObject.activeSelf && Time.time > caseExpiry[i]) cases[i].gameObject.SetActive(false);
        }

        private void Fire()
        {
            Ammunition--;
            cooldown = ShotInterval;
            recoil = Mathf.Min(1.8f, recoil + 0.95f);
            flashRemaining = 0.045f;
            Sound.PlayShot(muzzle.position, transform.right);
            explorer.EmitNoise(70);
            var direction = view.transform.forward;
            LaunchProjectile(direction);
            var cameraKick = Mathf.Lerp(0.4f, 0.25f, aimBlend);
            explorer.AddViewRecoil(cameraKick, Random.Range(-0.09f, 0.11f));
            cameraRecovery += cameraKick * 0.72f;
            var casing = cases[caseCursor];
            casing.gameObject.SetActive(true);
            casing.position = EjectionPosition;
            casing.rotation = transform.rotation;
            casing.linearVelocity = transform.right * 1.8f + Vector3.up * 1.1f;
            casing.angularVelocity = transform.forward * 16;
            caseExpiry[caseCursor] = Time.time + 4;
            caseCursor = (caseCursor + 1) % cases.Length;
        }

        private void LaunchProjectile(Vector3 direction)
        {
            var origin = view.transform.position;
            var barrelPath = muzzle.position - origin;
            RaycastHit obstruction = default;
            var blocked = barrelPath.sqrMagnitude > 0.001f
                && Physics.SphereCast(origin, 0.035f, barrelPath.normalized, out obstruction, barrelPath.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (Mathf.Abs(barrelPath.y) > 0.001f && explorer.IsWaterAtPosition != null)
            {
                var crossing = (explorer.WaterSurfaceLevel - origin.y) / barrelPath.y;
                var waterPoint = origin + barrelPath * crossing;
                if (crossing > 0 && crossing < 1 && (!blocked || crossing * barrelPath.magnitude < obstruction.distance)
                    && explorer.IsWaterAtPosition(waterPoint))
                {
                    Projectiles.ResolveMuzzleObstruction(new RaycastHit { point = waterPoint, normal = Vector3.up },
                        direction, BallisticProjectileSystem.RifleDamage, BallisticSurface.Water);
                    LastProjectileId = -1;
                    return;
                }
            }
            if (blocked)
            {
                Projectiles.ResolveMuzzleObstruction(obstruction, direction, BallisticProjectileSystem.RifleDamage);
                LastProjectileId = -1;
                return;
            }
            // The reticle supplies a convergence point; the projectile begins at the actual muzzle.
            var convergence = origin + direction * 100;
            if (Physics.Raycast(origin, direction, out var sight, 100, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                convergence = sight.point;
            var launchDirection = (convergence - muzzle.position).normalized;
            if (launchDirection.sqrMagnitude < 0.5f) launchDirection = direction;
            var tracer = TracerInterval > 0 && (Projectiles.TotalLaunched + 1) % TracerInterval == 0;
            LastProjectileId = Projectiles.Launch(muzzle.position, launchDirection * BallisticProjectileSystem.RifleSpeed,
                BallisticProjectileSystem.RifleDamage, tracer);
        }

        private void UpdateMechanism()
        {
            if (magazine != null)
            {
                var removal = IsReloading ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.1f, 0.48f, reloadElapsed))
                    * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.0f, 1.45f, reloadElapsed))) : 0;
                magazine.localPosition = magazineRest + new Vector3(-0.045f, -0.14f, 0.015f) * removal;
                magazine.localRotation = magazineRotation * Quaternion.Euler(removal * 19, 0, -removal * 8);
            }
            if (bolt != null)
            {
                var reloadBolt = IsReloading ? Mathf.Sin(Mathf.Clamp01((reloadElapsed - 1.5f) / 0.32f) * Mathf.PI) : 0;
                float shotAge = ShotInterval - cooldown;
                float shotBolt = cooldown <= 0 ? 0 : shotAge < .04f
                    ? Mathf.SmoothStep(0, 1, shotAge / .04f)
                    : 1 - Mathf.SmoothStep(0, 1, (shotAge - .04f) / (ShotInterval - .04f));
                bolt.localPosition = boltRest + Vector3.back * (Mathf.Max(reloadBolt, shotBolt) * 0.065f);
            }
            if (trigger != null) trigger.localRotation = triggerRotation * Quaternion.Euler(cooldown > 0.08f ? -8 : 0, 0, 0);
        }

        public bool TryFire()
        {
            if (explorer.IsPaused || !explorer.Vitals.IsAlive || explorer.IsUnderwater || IsReloading || cooldown > 0 || Ammunition <= 0) return false;
            Fire();
            return true;
        }

        public bool BeginReload()
        {
            if (reloadRemaining > 0 || Ammunition >= MagazineCapacity || (!InfiniteReserve && Reserve <= 0)) return false;
            reloadRemaining = 2.05f;
            reloadElapsed = 0;
            Sound.BeginReload();
            return true;
        }

        private void UpdatePose(float gait, float speed, float seconds)
        {
            float response = seconds > 0 ? 1 - Mathf.Exp(-seconds * 10) : 1;
            sprintBlend = Mathf.Lerp(sprintBlend, explorer.IsSprinting && !IsReloading && !firingHeld && cooldown <= 0 ? 1 : 0, response);
            RefreshCloseClearance();
            obstructionBlend = Mathf.Lerp(obstructionBlend, 1 - Mathf.InverseLerp(0.20f, 0.86f, CloseClearance), response);
            if (seconds > 0)
            {
                Vector3 inertialTarget = Vector3.ClampMagnitude(-explorer.LocalAcceleration * 0.0016f, 0.035f);
                positionInertia = Vector3.SmoothDamp(positionInertia, inertialTarget, ref positionInertiaVelocity, 0.13f, 1, seconds);
                landingOffset = Mathf.SmoothDamp(landingOffset, 0, ref landingVelocity, 0.20f, 2, seconds);
            }
            float bob = Mathf.Clamp01(speed / 3) * (1 - aimBlend * 0.90f) * (explorer.IsGrounded ? 1 : 0.15f);
            float reloadPose = IsReloading ? Mathf.Sin(ReloadProgress * Mathf.PI) : 0;
            float breath = Mathf.Sin(Time.time * 1.65f) * 0.0013f * (1 - aimBlend * 0.7f);
            Vector3 aimPosition = Optic != null && Optic.Equipped ? new Vector3(0, -RifleOptic.AxisHeight, .134f + ShoulderEyeRelief) : new Vector3(0, -0.075f, 0.265f);
            Vector3 position = Vector3.Lerp(new Vector3(0.17f, -0.19f, 0.32f), aimPosition, aimBlend);
            position += new Vector3(-0.025f, -0.075f, -0.055f) * sprintBlend;
            // Bring the receiver up and cant it toward the support hand so the
            // magazine exchange remains visible below the sight line.
            position += new Vector3(-0.065f, 0.14f, 0.015f) * reloadPose;
            position += new Vector3(Mathf.Sin(gait) * bob * Mathf.Lerp(0.007f, 0.016f, sprintBlend),
                -Mathf.Cos(gait * 2) * bob * Mathf.Lerp(0.005f, 0.015f, sprintBlend) + breath + landingOffset,
                -recoil * 0.043f - (explorer.IsCrouching ? .018f * (1 - aimBlend) : 0));
            position += positionInertia * (1 - aimBlend * 0.7f)
                + new Vector3(-sway.x, sway.y, 0) * (0.0028f * (1 - aimBlend * 0.75f));
            float posePitch = -recoil * 4.4f - reloadPose * 9 + sprintBlend * 22 - sway.y * .42f - landingOffset * 32;
            float poseYaw = (1 - aimBlend) * -8 + reloadPose * -8 - sprintBlend * 12 - sway.x * .45f;
            float poseRoll = reloadPose * -32 - sprintBlend * 18 + recoil * .7f + Mathf.Sin(gait) * bob * Mathf.Lerp(.65f, 2.5f, sprintBlend);
            Quaternion clearRotation = Quaternion.Euler(posePitch, poseYaw, poseRoll);
            Quaternion loweredRotation = Quaternion.Euler(posePitch + obstructionBlend * 24, poseYaw, poseRoll);
            // Lower the barrel about its real shoulder contact. Pulling a
            // camera-relative gun backwards pushed the stock into the chest.
            position += clearRotation * ButtstockContactLocal - loweredRotation * ButtstockContactLocal;
            transform.localPosition = authoredPosePosition = position;
            transform.localRotation = loweredRotation;
        }

        internal void RefreshCloseClearance()
        {
            CloseClearance = Physics.SphereCast(view.transform.position, .065f, view.transform.forward,
                out RaycastHit obstacle, .95f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? obstacle.distance : 1;
        }

        private void OnLanded(float speed)
        {
            landingVelocity -= Mathf.Clamp((speed - 2) * 0.055f, 0, 0.65f);
        }

        public void CancelReload()
        {
            reloadRemaining = 0;
            if (Sound != null) Sound.CancelReload();
            if (flash != null) flash.enabled = false;
            UpdateMechanism();
        }
        public void SetVisible(bool visible)
        {
            if (model != null) model.gameObject.SetActive(visible);
            if (Optic != null) Optic.SetWeaponVisible(visible);
            if (!visible)
            {
                Sound?.CancelCycling();
                if (IsReloading) CancelReload();
                flashRemaining = cameraRecovery = 0;
                recoil = recoilVelocity = aimBlend = 0;
                sprintBlend = obstructionBlend = landingOffset = landingVelocity = 0;
                positionInertia = positionInertiaVelocity = Vector3.zero;
                sway = Vector2.zero;
                if (flash != null) flash.enabled = false;
            }
        }
        public void ShiftOrigin(Vector3 shift)
        {
            foreach (var casing in cases) if (casing != null) casing.position -= shift;
            if (Projectiles != null) Projectiles.ShiftOrigin(shift);
            if (BallisticEffects != null) BallisticEffects.ShiftOrigin(shift);
            if (Sound != null) Sound.ShiftOrigin(shift);
        }

        private void OnPauseChanged(bool paused)
        {
            if (paused) Sound?.CancelCycling();
            if (Sound != null) Sound.SetReloadPaused(paused);
            if (paused && Optic != null) Optic.Suspend();
        }

        public RifleAmmoState CaptureAmmoState() => new RifleAmmoState(Ammunition, Reserve, InfiniteReserve);

        public void RestoreAmmoState(RifleAmmoState state)
        {
            if (state.ammunition < 0 || state.ammunition > MagazineCapacity || state.reserve < 0)
                throw new System.ArgumentOutOfRangeException(nameof(state), "Invalid ammunition state.");
            CancelReload();
            Ammunition = state.ammunition; Reserve = state.reserve; InfiniteReserve = state.infiniteReserve;
            cooldown = 0; firingHeld = false;
        }

        /// <summary>Applies the inventory authority's attachment state to this same physical optic.</summary>
        public void SetOpticAttached(bool attached)
        {
            if (Optic == null || Optic.Equipped == attached) return;
            CancelReload();
            aimBlend = 0; firingHeld = false;
            Optic.SetEquipped(attached);
            UpdatePose(explorer.GaitPhase, explorer.WorldSpeed, 0);
        }

        private void CreateCases()
        {
            brass = new Material(Shader.Find("HDRP/Lit")) { name = "Spent cartridge brass" };
            brass.SetColor("_BaseColor", new Color(0.52f, 0.34f, 0.1f));
            brass.SetFloat("_Metallic", 0.8f);
            brass.SetFloat("_Smoothness", 0.7f);
            for (var i = 0; i < cases.Length; i++)
            {
                var item = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                item.name = "Spent cartridge " + i;
                item.transform.localScale = new Vector3(0.009f, 0.022f, 0.009f);
                item.GetComponent<Renderer>().sharedMaterial = brass;
                var rigidbody = item.AddComponent<Rigidbody>();
                rigidbody.mass = 0.008f;
                rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rigidbody.maxDepenetrationVelocity = 2;
                cases[i] = rigidbody;
                item.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (explorer != null) explorer.PauseChanged -= OnPauseChanged;
            if (explorer != null) explorer.Landed -= OnLanded;
            foreach (var casing in cases) if (casing != null) Destroy(casing.gameObject);
            if (brass != null) Destroy(brass);
            if (flightRoot != null) Destroy(flightRoot);
            if (impactRoot != null) Destroy(impactRoot);
            if (audioRoot != null) Destroy(audioRoot);
        }
    }
}

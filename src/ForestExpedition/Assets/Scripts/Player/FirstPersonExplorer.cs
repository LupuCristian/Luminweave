using System;
using UnityEngine;

namespace ForestExpedition.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class FirstPersonExplorer : MonoBehaviour
    {
        private const float StandingHeight = 1.8f;
        private const float CrouchingHeight = 1.12f;
        private const float Gravity = -24f;
        private const float InteractionDistance = 3f;
        private const float JumpGracePeriod = 0.12f;
        private const float EyeForwardOffset = 0.16f;

        [SerializeField, Range(0.02f, 0.5f)] private float mouseSensitivity = 0.105f;
        [SerializeField, Min(0.5f)] private float walkingSpeed = 2.6f;
        [SerializeField, Min(0.5f)] private float sprintingSpeed = 5.5f;

        private readonly Collider[] overheadHits = new Collider[12];
        private CharacterController motor;
        private Camera view;
        private WalkingStick stick;
        private ExplorerFootsteps footsteps;
        private ExplorerGrabber grabber;
        private ExplorerBody body;
        private RifleWeapon rifle;
        private Light flashlight;
        private Vector3 planarVelocity;
        private float verticalVelocity;
        private float yaw;
        private float pitch;
        private float lastGroundedTime = float.NegativeInfinity;
        private float lastJumpTime = float.NegativeInfinity;
        private float gaitPhase;
        private float baseFieldOfView;
        private float cameraHeight = StandingHeight - 0.16f;
        private Vector3 authoredEyePosition;
        private Vector3 embodiedEyeOffset;
        internal Vector3 AuthoredEyePosition => authoredEyePosition;
        internal void SetEmbodiedEyePosition(Vector3 position)
        {
            embodiedEyeOffset = position - authoredEyePosition;
            view.transform.localPosition = position;
        }
        private bool initialized;
        private bool isGrounded;
        private bool isSprinting;
        private bool isInWater;
        private bool skipLookFrame;
        private bool diving;
        private bool rifleSelected;
        private Vector3 safePosition;
        private float safePositionAge;
        private Vector3 groundNormal = Vector3.up;
        private float landingOffset, landingVelocity, viewRoll;
        private float airborneSeconds;
        private Vector3 actualVelocity, motionAcceleration;
        private Vector3 viewInertia;
        private float gaitAmplitude;
        private bool primaryActionRequiresRelease;
        private bool inputCaptured;
        private int suppressInputThroughFrame = -1;
        private float aimSensitivityMultiplier = 0.55f;

        public event Action<Vector3, Vector3> Impact;
        public event Action<Vector3, Vector3> BallisticImpact;
        public event Action<bool> PauseChanged;
        public event Action<Vector3, bool> Footstep;
        public event Action<Vector3, float> NoiseEmitted;
        public event Action<Vector3> Respawning;
        public event Action<float> Landed;
        public Func<Vector3, bool> IsWaterAtPosition { get; set; }
        public Func<bool> TryWorldInteraction { get; set; }
        public Func<string> WorldInteractionPrompt { get; set; }
        public float MouseSensitivity => mouseSensitivity;
        public float AimSensitivityMultiplier => aimSensitivityMultiplier;
        public float BaseFieldOfView => baseFieldOfView;
        public Vector3 SafeGroundPosition => safePosition;
        public void RestoreSafeGround(Vector3 position) { safePosition = position; safePositionAge = 0; }
        public float WaterSurfaceLevel { get; set; }
        public bool IsPaused { get; private set; } = true;
        public bool HasStarted { get; private set; }
        public bool IsCrouching { get; private set; }
        public bool IsGrounded => isGrounded;
        public bool IsInspecting { get; private set; }
        public bool IsInWater => isInWater;
        public bool IsSwimming { get; private set; }
        public bool IsUnderwater => isInWater && view != null && view.transform.position.y < WaterSurfaceLevel - 0.08f;
        public bool IsSprinting => isSprinting;
        public bool RifleSelected => rifleSelected;
        private bool RifleAimRequested => rifleSelected && ExplorerInput.Inspect && Carrying == null;
        /// <summary>The same effective aim state drives the camera and the weapon sights.</summary>
        public bool IsAimingRifle => RifleAimRequested && rifle != null && !rifle.IsReloading && !isSprinting;
        public RifleWeapon Rifle => rifle;
        public ExplorerVitals Vitals { get; } = new ExplorerVitals();
        public CarryableProp Carrying => grabber != null ? grabber.Held : null;
        public World.LivingEntity ObservedEntity { get; private set; }
        public float WorldSpeed { get; private set; }
        public string InteractionPrompt { get; private set; } = string.Empty;
        public Light Flashlight => flashlight;
        public float GaitPhase => gaitPhase;
        public ExplorerFootsteps Footsteps => footsteps;
        /// <summary>Filtered yaw and pitch velocity in degrees per second, for held-object inertia.</summary>
        public Vector2 ViewAngularVelocity { get; private set; }
        public Vector3 LocalAcceleration => transform.InverseTransformDirection(motionAcceleration);

        public void Initialize(Camera camera, Transform stickVisual = null, Transform bodyVisual = null, Transform rifleVisual = null)
        {
            if (initialized) throw new InvalidOperationException("The explorer has already been initialized.");
            if (camera == null) throw new ArgumentNullException(nameof(camera));

            motor = GetComponent<CharacterController>();
            motor.height = StandingHeight;
            motor.radius = 0.28f;
            motor.center = Vector3.up * (StandingHeight * 0.5f);
            motor.skinWidth = 0.035f;
            motor.stepOffset = 0.3f;
            motor.slopeLimit = 48;
            motor.minMoveDistance = 0;
            gameObject.layer = 2;

            view = camera;
            view.transform.SetParent(transform, false);
            authoredEyePosition = new Vector3(0, cameraHeight, EyeForwardOffset);
            view.transform.localPosition = authoredEyePosition;
            view.nearClipPlane = 0.018f;
            baseFieldOfView = view.fieldOfView;
            pitch = Mathf.DeltaAngle(0, view.transform.localEulerAngles.x);
            yaw = transform.eulerAngles.y;
            if (view.GetComponent<AudioListener>() == null) view.gameObject.AddComponent<AudioListener>();

            var stickAnchor = new GameObject("Walking stick anchor");
            stickAnchor.transform.SetParent(view.transform, false);
            stick = stickAnchor.AddComponent<WalkingStick>();
            stick.Initialize(stickVisual);

            grabber = gameObject.AddComponent<ExplorerGrabber>();
            grabber.Initialize(this, view, motor);
            var rifleAnchor = new GameObject("Field rifle anchor");
            rifleAnchor.transform.SetParent(view.transform, false);
            rifle = rifleAnchor.AddComponent<RifleWeapon>();
            rifle.Initialize(this, view, rifleVisual);
            rifle.SetVisible(false);
            body = gameObject.AddComponent<ExplorerBody>();
            body.Initialize(this, view, bodyVisual, stick, rifle);
            safePosition = transform.position;

            var footfallObject = new GameObject("Footfalls");
            footfallObject.transform.SetParent(transform, false);
            footfallObject.transform.localPosition = Vector3.up * 0.12f;
            footsteps = footfallObject.AddComponent<ExplorerFootsteps>();

            var torchObject = new GameObject("Explorer flashlight");
            torchObject.transform.SetParent(view.transform, false);
            torchObject.transform.localPosition = new Vector3(0.16f, -0.12f, 0.12f);
            flashlight = torchObject.AddComponent<Light>();
            flashlight.type = LightType.Spot;
            flashlight.color = new Color(1f, 0.91f, 0.77f);
            flashlight.range = 70;
            flashlight.spotAngle = 48;
            flashlight.innerSpotAngle = 20;
            flashlight.intensity = 36000;
            flashlight.shadows = LightShadows.Soft;
            flashlight.enabled = false;

            initialized = true;
            SetPaused(true);
        }

        private void Update()
        {
            if (!initialized || inputCaptured || Time.frameCount <= suppressInputThroughFrame) return;
            if (ExplorerInput.Pause)
            {
                SetPaused(!IsPaused);
                return;
            }
            if (!Vitals.IsAlive)
            {
                if (ExplorerInput.Confirm) Respawn();
                return;
            }
            if (IsPaused)
            {
                if (ExplorerInput.Confirm) SetPaused(false);
                return;
            }
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                SetPaused(true);
                return;
            }

            var deltaTime = Mathf.Min(Time.deltaTime, 0.05f);
            if (deltaTime <= 0) return;
            var look = skipLookFrame ? Vector2.zero : ExplorerInput.Look;
            skipLookFrame = false;
            float sensitivity = mouseSensitivity * (IsAimingRifle ? aimSensitivityMultiplier : 1);
            Vector2 angularVelocity = Vector2.ClampMagnitude(new Vector2(look.x, -look.y) * (sensitivity / deltaTime), 720);
            ViewAngularVelocity = Vector2.Lerp(ViewAngularVelocity, angularVelocity, 1 - Mathf.Exp(-deltaTime * 18));
            yaw += look.x * sensitivity;
            pitch = Mathf.Clamp(pitch - look.y * sensitivity, -84, 84);
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            view.transform.localRotation = Quaternion.Euler(pitch, 0, 0);

            UpdateMovement(deltaTime);
            UpdateCamera(deltaTime);
            Vitals.Tick(deltaTime, isSprinting && WorldSpeed > 1.5f, IsUnderwater, IsSwimming);
            if (!Vitals.IsAlive) { grabber.Release(false); return; }
            if (ExplorerInput.Flashlight) flashlight.enabled = !flashlight.enabled;
            IsInspecting = ExplorerInput.Inspect;
            if (ExplorerInput.SelectStick) SelectWeapon(false);
            if (ExplorerInput.SelectRifle) SelectWeapon(true);
            if (!ExplorerInput.FireHeld) primaryActionRequiresRelease = false;
            if (Carrying != null)
            {
                if (ExplorerInput.Swing && !primaryActionRequiresRelease) grabber.Release(true);
                else if (ExplorerInput.Interact) UseTarget();
            }
            else
            {
                if (rifleSelected) rifle.Tick(deltaTime, IsInspecting, ExplorerInput.FireHeld && !primaryActionRequiresRelease,
                    ExplorerInput.Reload, gaitPhase, WorldSpeed);
                else
                {
                    if (ExplorerInput.Swing && !primaryActionRequiresRelease) SwingStick();
                    if (stick.Tick(deltaTime, IsInspecting, gaitPhase, Mathf.Clamp01(WorldSpeed / walkingSpeed), look)) Strike();
                }
                if (ExplorerInput.Interact) UseTarget();
            }
            stick.gameObject.SetActive(Carrying == null && !rifleSelected);
            rifle.SetVisible(Carrying == null && rifleSelected);
            UpdateInteractionPrompt();
        }

        private void UpdateMovement(float deltaTime)
        {
            isGrounded = motor.isGrounded;
            if (!isGrounded && !IsSwimming) airborneSeconds += deltaTime;
            if (isGrounded)
            {
                lastGroundedTime = Time.time;
                if (verticalVelocity < 0 && !IsSwimming) verticalVelocity = -2.5f;
            }
            if (ExplorerInput.Jump) lastJumpTime = Time.time;

            isInWater = IsWaterAtPosition?.Invoke(transform.position) ?? false;
            IsCrouching = (!isInWater && ExplorerInput.Crouch) || (IsCrouching && !CanStand());
            // Preserve headroom and the waterline while the actual eye height changes.
            // At standing eye height this remains exactly 0.9 m below the surface.
            var floatingHeight = WaterSurfaceLevel - 0.9f + (StandingHeight - 0.16f - cameraHeight);
            IsSwimming = isInWater && transform.position.y < floatingHeight + 0.25f
                && (!isGrounded || transform.position.y < floatingHeight - 0.05f);
            var targetHeight = IsCrouching ? CrouchingHeight : StandingHeight;
            motor.height = Mathf.MoveTowards(motor.height, targetHeight, deltaTime * 5);
            motor.center = Vector3.up * (motor.height * 0.5f);

            var input = ExplorerInput.Movement;
            isSprinting = ExplorerInput.Sprint && !IsCrouching && input.y > 0.1f && Vitals.CanSprint
                && !RifleAimRequested;
            var speed = IsCrouching ? 1.5f : isSprinting ? sprintingSpeed : walkingSpeed;
            if (RifleAimRequested) speed *= 0.64f;
            if (isInWater) speed *= 0.72f;
            var desired = (transform.right * input.x + transform.forward * input.y) * speed;
            if (isGrounded && !isInWater && desired.sqrMagnitude > 0.01f)
                desired *= Mathf.Clamp(1 + Vector3.Dot(groundNormal, desired.normalized) * 0.65f, 0.65f, 1.06f);
            float acceleration = IsSwimming ? 6 : isGrounded ? (input.sqrMagnitude < 0.01f ? 20 : 14) : 5;
            planarVelocity = Vector3.MoveTowards(planarVelocity, desired, acceleration * deltaTime);

            // Follow descending ground instead of repeatedly leaving it at running speed.
            if (isGrounded && !IsSwimming && verticalVelocity <= 0
                && Physics.SphereCast(transform.position + Vector3.up * 0.38f, motor.radius * 0.8f,
                    Vector3.down, out var ground, 0.45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && ground.normal.y > 0.55f)
            {
                groundNormal = ground.normal;
                var slopeVelocity = -(ground.normal.x * planarVelocity.x + ground.normal.z * planarVelocity.z) / ground.normal.y;
                verticalVelocity = Mathf.Min(-2.5f, slopeVelocity - 2);
            }

            if (!IsSwimming && !IsCrouching && Time.time - lastJumpTime < JumpGracePeriod
                && Time.time - lastGroundedTime < JumpGracePeriod)
            {
                verticalVelocity = Mathf.Sqrt(-2 * Gravity * (isInWater ? 0.65f : 1.05f));
                lastJumpTime = float.NegativeInfinity;
                lastGroundedTime = float.NegativeInfinity;
            }

            if (IsSwimming)
            {
                var verticalInput = (ExplorerInput.Ascend ? 1 : 0) - (ExplorerInput.Crouch ? 1 : 0);
                if (ExplorerInput.Crouch || IsUnderwater) diving = true;
                if (!ExplorerInput.Crouch && view.transform.position.y > WaterSurfaceLevel + 0.15f) diving = false;
                var buoyantVelocity = diving
                    ? verticalInput * 2.25f + view.transform.forward.y * input.y * speed * 0.7f + 0.22f
                    : Mathf.Clamp((floatingHeight - transform.position.y) * 7, -1.2f, 2.8f) + Mathf.Max(0, verticalInput) * 2.2f;
                verticalVelocity = Mathf.Lerp(Mathf.Clamp(verticalVelocity, -2.8f, 3), buoyantVelocity,
                    1 - Mathf.Exp(-deltaTime * 6));
                lastJumpTime = float.NegativeInfinity;
            }
            else { diving = false; verticalVelocity = Mathf.Max(verticalVelocity + Gravity * deltaTime, -38); }
            var previous = transform.position;
            var landingSpeed = -verticalVelocity;
            var wasGrounded = isGrounded;
            var collision = motor.Move((planarVelocity + Vector3.up * verticalVelocity) * deltaTime);
            if ((collision & CollisionFlags.Above) != 0 && verticalVelocity > 0) verticalVelocity = 0;
            isGrounded = (collision & CollisionFlags.Below) != 0;
            if (isGrounded && !wasGrounded)
            {
                if (!isInWater) Vitals.ApplyLanding(landingSpeed);
                landingOffset = -Mathf.Clamp((landingSpeed - 2) * 0.012f, 0, 0.1f);
                landingVelocity = -Mathf.Clamp((landingSpeed - 2) * 0.09f, 0, 0.9f);
                if (airborneSeconds >= 0.055f)
                {
                    footsteps.Land(landingSpeed, isInWater);
                    if (landingSpeed >= 3)
                    {
                        Footstep?.Invoke(transform.position, isInWater);
                        Landed?.Invoke(landingSpeed);
                    }
                }
            }
            if (isGrounded || IsSwimming) airborneSeconds = 0;
            var displacement = transform.position - previous;
            displacement.y = 0;
            var distance = displacement.magnitude;
            WorldSpeed = distance / deltaTime;
            Vector3 nextVelocity = displacement / deltaTime;
            motionAcceleration = Vector3.Lerp(motionAcceleration, Vector3.ClampMagnitude((nextVelocity - actualVelocity) / deltaTime, 25),
                1 - Mathf.Exp(-deltaTime * 10));
            actualVelocity = nextVelocity;
            if (footsteps.Tick(distance, isGrounded, isSprinting, IsCrouching, isInWater, IsSwimming))
            {
                Footstep?.Invoke(footsteps.LastContactPosition, isInWater);
            }
            gaitPhase = footsteps.GaitPhase;
            if (isGrounded && !isInWater && Vitals.IsAlive)
            {
                safePositionAge += deltaTime;
                if (safePositionAge > 2) { safePosition = transform.position; safePositionAge = 0; }
            }
        }

        private bool CanStand()
        {
            var radius = motor.radius * 0.96f;
            var bottom = transform.position + Vector3.up * (radius + 0.065f);
            var top = transform.position + Vector3.up * (StandingHeight - radius);
            var count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, overheadHits,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var hit = overheadHits[i];
                if (hit != motor && !hit.transform.IsChildOf(transform)) return false;
            }
            return count < overheadHits.Length;
        }

        private void UpdateCamera(float deltaTime)
        {
            cameraHeight = Mathf.Lerp(cameraHeight, (IsCrouching ? CrouchingHeight : StandingHeight) - 0.16f,
                1 - Mathf.Exp(-deltaTime * 13));
            float aiming = IsAimingRifle ? 0.3f : 1;
            float gaitTarget = isGrounded ? Mathf.Clamp01(WorldSpeed / walkingSpeed) * (IsCrouching ? 0.4f : 1) : 0;
            gaitAmplitude = Mathf.Lerp(gaitAmplitude, gaitTarget, 1 - Mathf.Exp(-deltaTime * 12));
            float bob = Mathf.Sin(gaitPhase * 2) * gaitAmplitude * 0.009f * aiming;
            float lateralStep = Mathf.Sin(gaitPhase) * gaitAmplitude * 0.006f * aiming;
            Vector3 inertiaTarget = Vector3.ClampMagnitude(-LocalAcceleration * 0.001f, 0.012f) * aiming;
            viewInertia = Vector3.Lerp(viewInertia, inertiaTarget, 1 - Mathf.Exp(-deltaTime * 9));
            landingOffset = Mathf.SmoothDamp(landingOffset, 0, ref landingVelocity, 0.18f, 2, deltaTime);
            viewRoll = Mathf.Lerp(viewRoll, Mathf.Clamp(-Vector3.Dot(planarVelocity, transform.right) * 0.2f, -0.65f, 0.65f),
                1 - Mathf.Exp(-deltaTime * 8));
            authoredEyePosition = new Vector3(lateralStep, cameraHeight + bob + landingOffset, EyeForwardOffset) + viewInertia;
            view.transform.localPosition = authoredEyePosition + embodiedEyeOffset;
            view.transform.localRotation = Quaternion.Euler(pitch, 0, viewRoll);
            // Magnification belongs to the optic's physical lens; peripheral vision stays broad.
            var fieldOfView = baseFieldOfView + (isSprinting && WorldSpeed > 2 ? 3 : 0);
            view.fieldOfView = Mathf.Lerp(view.fieldOfView, fieldOfView,
                1 - Mathf.Exp(-deltaTime * 5));
        }

        private bool TryGetInteraction(out RaycastHit hit, out bool waterHit)
        {
            var origin = view.transform.position;
            var direction = view.transform.forward;
            var physicalHit = Physics.Raycast(origin, direction, out hit,
                InteractionDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            waterHit = false;
            if (Mathf.Abs(direction.y) < 0.0001f || IsWaterAtPosition == null) return physicalHit;
            var distance = (WaterSurfaceLevel - origin.y) / direction.y;
            if (distance <= 0 || distance > InteractionDistance || (physicalHit && hit.distance <= distance)) return physicalHit;
            var point = origin + direction * distance;
            if (!IsWaterAtPosition(point)) return physicalHit;
            hit = new RaycastHit { point = point, normal = Vector3.up, distance = distance };
            waterHit = true;
            return true;
        }

        private void UpdateInteractionPrompt()
        {
            ObservedEntity = Physics.Raycast(view.transform.position, view.transform.forward, out var observed, 55,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? observed.collider.GetComponentInParent<World.LivingEntity>() : null;
            if (Carrying != null) { InteractionPrompt = "E  drop " + Carrying.DisplayName.ToLowerInvariant() + "   ·   LEFT MOUSE  throw"; return; }
            if (TryGetInteraction(out var hit, out var waterHit))
            {
                if (waterHit) { InteractionPrompt = "E  disturb the water   ·   CTRL  dive"; return; }
                var carryable = hit.collider.GetComponentInParent<CarryableProp>();
                if (grabber.CanGrab(carryable)) { InteractionPrompt = "E  pick up " + carryable.DisplayName.ToLowerInvariant(); return; }
                var interaction = hit.collider.GetComponentInParent<IInteractable>();
                if (interaction != null) { InteractionPrompt = "E  " + interaction.InteractionPrompt; return; }
            }
            InteractionPrompt = WorldInteractionPrompt?.Invoke() ?? string.Empty;
        }

        /// <summary>The guarded action route used by E and native interaction checks.</summary>
        internal bool UseTarget()
        {
            if (!initialized || IsPaused || !Vitals.IsAlive || inputCaptured || Time.frameCount <= suppressInputThroughFrame) return false;
            if (Carrying != null) return grabber.Release(false);
            if (TryGetInteraction(out var hit, out var waterHit))
            {
                if (waterHit) { Impact?.Invoke(hit.point, hit.normal); return true; }
                if (grabber.TryGrab(hit.collider.GetComponentInParent<CarryableProp>())) return true;
                var interaction = hit.collider.GetComponentInParent<IInteractable>();
                if (interaction != null)
                {
                    interaction.Interact(hit.point, hit.normal); Impact?.Invoke(hit.point, hit.normal); return true;
                }
            }
            return TryWorldInteraction?.Invoke() ?? false;
        }

        private void Strike()
        {
            if (!TryGetInteraction(out var hit, out var waterHit)) return;
            if (!waterHit)
            {
                hit.collider.GetComponentInParent<IInteractable>()?.Interact(hit.point, hit.normal);
                hit.collider.GetComponentInParent<World.LivingEntity>()?.ApplyDamage(12, hit.point, view.transform.forward);
                if (hit.rigidbody != null && !hit.rigidbody.isKinematic)
                    hit.rigidbody.AddForceAtPosition((view.transform.forward + Vector3.up * 0.25f) * 5, hit.point, ForceMode.Impulse);
            }
            Impact?.Invoke(hit.point, hit.normal);
        }

        public void ReportImpact(Vector3 point, Vector3 normal) { Impact?.Invoke(point, normal); }
        public void ReportBallisticImpact(Vector3 point, Vector3 normal)
        {
            BallisticImpact?.Invoke(point, normal);
            NoiseEmitted?.Invoke(point, 18);
        }

        public void AddViewRecoil(float pitchUp, float yawDelta)
        {
            if (!initialized || !float.IsFinite(pitchUp) || !float.IsFinite(yawDelta)) return;
            yaw += yawDelta;
            pitch = Mathf.Clamp(pitch - pitchUp, -84, 84);
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            view.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
        }
        public void EmitNoise(float radius) { NoiseEmitted?.Invoke(transform.position, radius); }
        public bool TryGrab(CarryableProp prop) => initialized && !IsPaused && grabber.TryGrab(prop);
        public bool ReleaseCarried(bool throwForward) => initialized && grabber.Release(throwForward);

        public void SelectWeapon(bool useRifle)
        {
            rifleSelected = useRifle;
            if (Carrying != null) grabber.Release(false);
            rifle.CancelReload();
            rifle.SetVisible(useRifle);
            stick.gameObject.SetActive(!useRifle);
        }

        public void ShiftOrigin(Vector3 shift) { safePosition -= shift; rifle.ShiftOrigin(shift); }

        public void SetViewAngles(float heading, float inclination)
        {
            yaw = heading;
            pitch = Mathf.Clamp(inclination, -84, 84);
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            view.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
        }

        public void ConfigureControls(float sensitivity, float aimMultiplier, float fieldOfView, float flashlightPower)
        {
            if (!float.IsFinite(sensitivity) || !float.IsFinite(aimMultiplier) || !float.IsFinite(fieldOfView) || !float.IsFinite(flashlightPower))
                throw new ArgumentException("Control settings must be finite.");
            mouseSensitivity = Mathf.Clamp(sensitivity, 0.02f, 0.5f);
            aimSensitivityMultiplier = Mathf.Clamp(aimMultiplier, 0.15f, 1);
            baseFieldOfView = Mathf.Clamp(fieldOfView, 50, 95);
            if (view != null) view.fieldOfView = baseFieldOfView;
            if (flashlight != null)
            {
                flashlight.intensity = 12000 * Mathf.Clamp(flashlightPower, 1, 4);
                flashlight.range = 40 + 10 * Mathf.Clamp(flashlightPower, 1, 4);
            }
        }

        public void CaptureInterfaceInput(bool captured)
        {
            inputCaptured = captured;
            suppressInputThroughFrame = Time.frameCount;
        }

        public void Respawn()
        {
            grabber.Release(false);
            Vitals.Restore();
            Respawning?.Invoke(safePosition);
            Teleport(safePosition + Vector3.up * 0.15f);
            SetPaused(false);
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            var rigidbody = hit.rigidbody;
            if (rigidbody == null || rigidbody.isKinematic || rigidbody.mass > 30 || hit.moveDirection.y < -0.45f) return;
            var impulse = new Vector3(hit.moveDirection.x, 0.06f, hit.moveDirection.z) * Mathf.Min(WorldSpeed, 4.5f) * 0.55f;
            rigidbody.AddForceAtPosition(impulse, hit.point, ForceMode.Impulse);
        }

        /// <summary>Starts the same cooldown-limited stick swing used by the primary action.</summary>
        public bool SwingStick()
        {
            return initialized && !IsPaused && stick.BeginSwing();
        }

        /// <summary>Pauses player input while leaving scene streaming and environmental animation alive.</summary>
        public void SetPaused(bool paused)
        {
            IsPaused = paused;
            if (!paused) primaryActionRequiresRelease = ExplorerInput.FireHeld;
            if (!paused) HasStarted = true;
            Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = paused;
            skipLookFrame = true;
            planarVelocity = Vector3.zero;
            WorldSpeed = 0;
            actualVelocity = motionAcceleration = Vector3.zero;
            ViewAngularVelocity = Vector2.zero;
            viewInertia = Vector3.zero;
            gaitAmplitude = 0;
            if (paused && footsteps != null) footsteps.Pause();
            PauseChanged?.Invoke(paused);
        }

        public void Teleport(Vector3 position)
        {
            if (!initialized) throw new InvalidOperationException("Initialize the explorer before teleporting.");
            motor.enabled = false;
            transform.position = position;
            motor.enabled = true;
            planarVelocity = Vector3.zero;
            verticalVelocity = 0;
            landingOffset = landingVelocity = viewRoll = 0;
            airborneSeconds = 0;
            actualVelocity = motionAcceleration = Vector3.zero;
            ViewAngularVelocity = Vector2.zero;
            viewInertia = Vector3.zero;
            gaitAmplitude = 0;
            groundNormal = Vector3.up;
            lastGroundedTime = float.NegativeInfinity;
            lastJumpTime = float.NegativeInfinity;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && initialized) SetPaused(true);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && initialized) SetPaused(true);
        }

        private void OnDisable()
        {
            if (!initialized) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}

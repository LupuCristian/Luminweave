using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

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
        private AudioSource audioSource;
        private AudioClip shotSound;
        private AudioClip reloadSound;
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
        public int Ammunition { get; private set; } = MagazineCapacity;
        public int Reserve { get; private set; } = 150;
        public bool IsReloading => reloadRemaining > 0;
        public Vector3 RightGripPosition => rightGrip != null ? rightGrip.position : transform.TransformPoint(new Vector3(0, -0.1f, 0));
        public Vector3 LeftGripPosition => leftGrip != null
            ? leftGrip.position - transform.forward * 0.055f
            : transform.TransformPoint(new Vector3(0, -0.035f, 0.15f));
        public Quaternion GripRotation => transform.rotation;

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
                }
                foreach (var shape in visual.GetComponentsInChildren<Collider>()) shape.enabled = false;
                foreach (var renderer in visual.GetComponentsInChildren<Renderer>()) renderer.shadowCastingMode = ShadowCastingMode.Off;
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
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.spatialBlend = 0;
            audioSource.playOnAwake = false;
            shotSound = CreateSound(false);
            reloadSound = CreateSound(true);
            CreateCases();
            UpdatePose(0, 0);
        }

        public void Tick(float seconds, bool aiming, bool firing, bool reload, float gait, float speed)
        {
            cooldown = Mathf.Max(0, cooldown - seconds);
            recoil = Mathf.MoveTowards(recoil, 0, seconds * 5);
            aimBlend = Mathf.Lerp(aimBlend, aiming ? 1 : 0, 1 - Mathf.Exp(-seconds * 11));
            if (reload) BeginReload();
            if (reloadRemaining > 0)
            {
                reloadRemaining = Mathf.Max(0, reloadRemaining - seconds);
                if (reloadRemaining <= 0)
                {
                    var count = Mathf.Min(MagazineCapacity - Ammunition, Reserve);
                    Ammunition += count;
                    Reserve -= count;
                }
            }
            else if (firing) TryFire();
            UpdatePose(gait, speed);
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
            cooldown = 0.14f;
            recoil = Mathf.Min(1.5f, recoil + 0.8f);
            flashRemaining = 0.045f;
            audioSource.pitch = Random.Range(0.95f, 1.04f);
            audioSource.PlayOneShot(shotSound, 0.65f);
            explorer.EmitNoise(70);
            var direction = (view.transform.forward + view.transform.up * recoil * 0.003f).normalized;
            ResolveHit(direction);
            var casing = cases[caseCursor];
            casing.gameObject.SetActive(true);
            casing.position = transform.TransformPoint(new Vector3(0.06f, 0.05f, 0.06f));
            casing.rotation = transform.rotation;
            casing.linearVelocity = transform.right * 1.8f + Vector3.up * 1.1f;
            casing.angularVelocity = transform.forward * 16;
            caseExpiry[caseCursor] = Time.time + 4;
            caseCursor = (caseCursor + 1) % cases.Length;
        }

        private void ResolveHit(Vector3 direction)
        {
            var origin = view.transform.position;
            var physicalHit = Physics.Raycast(origin, direction, out var hit, 150,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var barrelPath = muzzle.position - origin;
            if (barrelPath.sqrMagnitude > 0.001f
                && Physics.SphereCast(origin, 0.035f, barrelPath.normalized, out var obstruction, barrelPath.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && (!physicalHit || obstruction.distance < hit.distance))
            {
                hit = obstruction;
                physicalHit = true;
            }
            if (Mathf.Abs(direction.y) > 0.0001f && explorer.IsWaterAtPosition != null)
            {
                var waterDistance = (explorer.WaterSurfaceLevel - origin.y) / direction.y;
                var waterPoint = origin + direction * waterDistance;
                if (waterDistance > 0 && waterDistance <= 150 && (!physicalHit || waterDistance < hit.distance)
                    && explorer.IsWaterAtPosition(waterPoint))
                {
                    explorer.ReportImpact(waterPoint, Vector3.up);
                    return;
                }
            }
            if (physicalHit)
            {
                hit.collider.GetComponentInParent<World.LivingEntity>()?.ApplyDamage(34, hit.point, direction);
                if (hit.rigidbody != null && !hit.rigidbody.isKinematic)
                    hit.rigidbody.AddForceAtPosition(direction * 7, hit.point, ForceMode.Impulse);
                explorer.ReportImpact(hit.point, hit.normal);
            }
        }

        public bool TryFire()
        {
            if (explorer.IsPaused || !explorer.Vitals.IsAlive || explorer.IsUnderwater || IsReloading || cooldown > 0 || Ammunition <= 0) return false;
            Fire();
            return true;
        }

        public bool BeginReload()
        {
            if (reloadRemaining > 0 || Ammunition >= MagazineCapacity || Reserve <= 0) return false;
            reloadRemaining = 2.05f;
            audioSource.pitch = 1;
            audioSource.PlayOneShot(reloadSound, 0.4f);
            return true;
        }

        private void UpdatePose(float gait, float speed)
        {
            var bob = Mathf.Clamp01(speed / 4) * (1 - aimBlend * 0.85f);
            var reloadPhase = IsReloading ? Mathf.Sin(Mathf.Clamp01(reloadRemaining / 2.05f) * Mathf.PI) : 0;
            transform.localPosition = Vector3.Lerp(new Vector3(0.17f, -0.1f, 0.45f), new Vector3(0, -0.075f, 0.28f), aimBlend)
                + new Vector3(Mathf.Sin(gait) * bob * 0.008f, Mathf.Sin(gait * 2) * bob * 0.007f - reloadPhase * 0.15f, -recoil * 0.045f);
            transform.localRotation = Quaternion.Euler(-recoil * 3.5f + reloadPhase * 20,
                (1 - aimBlend) * -10 + reloadPhase * -23, reloadPhase * -28);
        }

        public void CancelReload() { reloadRemaining = 0; if (flash != null) flash.enabled = false; }
        public void SetVisible(bool visible)
        {
            if (model != null) model.gameObject.SetActive(visible);
            if (!visible) { flashRemaining = 0; if (flash != null) flash.enabled = false; }
        }
        public void ShiftOrigin(Vector3 shift)
        {
            foreach (var casing in cases) if (casing != null) casing.position -= shift;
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

        private static AudioClip CreateSound(bool reload)
        {
            const int rate = 24000;
            var samples = new float[reload ? rate : rate / 2];
            var noise = new System.Random(reload ? 915 : 731);
            for (var i = 0; i < samples.Length; i++)
            {
                var t = (float)i / rate;
                var envelope = reload
                    ? Mathf.Exp(-Mathf.Abs(t - 0.08f) * 100) + Mathf.Exp(-Mathf.Abs(t - 0.68f) * 85)
                    : Mathf.Exp(-t * 25) * 0.8f + Mathf.Exp(-t * 8) * 0.14f;
                samples[i] = ((float)noise.NextDouble() * 2 - 1) * envelope * 0.6f
                    + (reload ? 0 : Mathf.Sin(t * 2 * Mathf.PI * (105 - t * 40)) * Mathf.Exp(-t * 18) * 0.25f);
            }
            var clip = AudioClip.Create(reload ? "Rifle magazine and bolt" : "Rifle report", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDestroy()
        {
            foreach (var casing in cases) if (casing != null) Destroy(casing.gameObject);
            if (shotSound != null) Destroy(shotSound);
            if (reloadSound != null) Destroy(reloadSound);
            if (brass != null) Destroy(brass);
        }
    }
}

using System;
using UnityEngine;

namespace ForestExpedition.Player
{
    /// <summary>Distance-driven contacts with recorded sole/ground detail and a shared left/right gait phase.</summary>
    public sealed class ExplorerFootsteps : MonoBehaviour
    {
        public const int ExpectedRecordedClipCount = 43;
        private const int ContactVoices = 6, ClothingVoices = 2;
        private readonly AudioSource[] contacts = new AudioSource[ContactVoices];
        private readonly AudioSource[] clothing = new AudioSource[ClothingVoices];
        private readonly WeaponAudioMeter[] contactMeters = new WeaponAudioMeter[ContactVoices];
        private readonly WeaponAudioMeter[] clothingMeters = new WeaponAudioMeter[ClothingVoices];
        private readonly System.Random variation = new System.Random(75419);
        private ClipBank forestWalk, forestRun, stone, gravel, wood, mud, water, cloth;
        private float nextContact = Mathf.PI, stepVariation = 1;
        private int contactCursor, clothingCursor;

        // Contacts fall at multiples of PI; a complete left/right cycle is 2PI.
        // Surface changes never reset this phase. Stationary/airborne players do not advance it.
        public float GaitPhase { get; private set; }
        public int TotalContacts { get; private set; }
        public int LoadedRecordings { get; private set; }
        public int UniqueClipsPlayed { get; private set; }
        public int TotalClothingCues { get; private set; }
        public string SurfaceLabel { get; private set; } = "Forest floor";
        public string LastClipName { get; private set; } = string.Empty;
        public Vector3 LastContactPosition { get; private set; }
        public float FootfallPeak => Maximum(contactMeters, false);
        public float FootfallRms => Maximum(contactMeters, true);
        public float ClothingPeak => Maximum(clothingMeters, false);
        public float ClothingRms => Maximum(clothingMeters, true);
        public int VoiceCapacity => ContactVoices + ClothingVoices;
        public int ActiveVoices => Playing(contacts) + Playing(clothing);

        private sealed class ClipBank
        {
            public readonly AudioClip[] Clips;
            public readonly int[] Order;
            public readonly bool[] Played;
            public int Cursor, Previous = -1;
            public ClipBank(int count) { Clips = new AudioClip[count]; Order = new int[count]; Played = new bool[count]; Cursor = count; }
            public int Next(System.Random random)
            {
                if (Cursor >= Order.Length)
                {
                    for (int i = 0; i < Order.Length; i++) Order[i] = i;
                    for (int i = Order.Length - 1; i > 0; i--)
                    {
                        int j = random.Next(i + 1);
                        int value = Order[i]; Order[i] = Order[j]; Order[j] = value;
                    }
                    if (Order.Length > 1 && Order[0] == Previous)
                    {
                        int value = Order[0]; Order[0] = Order[1]; Order[1] = value;
                    }
                    Cursor = 0;
                }
                return Previous = Order[Cursor++];
            }
        }

        private void Awake()
        {
            forestWalk = LoadBank("forest_walk", 8); forestRun = LoadBank("forest_run", 8);
            stone = LoadBank("stone", 6); gravel = LoadBank("gravel", 8);
            wood = LoadBank("wood", 3); mud = LoadBank("mud", 1);
            water = LoadBank("water", 5); cloth = LoadBank("cloth", 4);
            for (int i = 0; i < contacts.Length; i++)
            {
                contacts[i] = CreateVoice("Recorded sole contact " + i, .32f);
                contactMeters[i] = contacts[i].gameObject.AddComponent<WeaponAudioMeter>();
            }
            for (int i = 0; i < clothing.Length; i++)
            {
                clothing[i] = CreateVoice("Quiet fabric movement " + i, 0);
                clothingMeters[i] = clothing[i].gameObject.AddComponent<WeaponAudioMeter>();
            }
        }

        private ClipBank LoadBank(string prefix, int count)
        {
            var result = new ClipBank(count);
            for (int i = 0; i < count; i++)
            {
                result.Clips[i] = Resources.Load<AudioClip>("ForestFoley/Steps/" + prefix + (i + 1).ToString("00"));
                if (result.Clips[i] != null) LoadedRecordings++;
                else Debug.LogWarning("Missing recorded contact: " + prefix + (i + 1));
            }
            return result;
        }

        public bool Tick(float distance, bool grounded, bool sprinting, bool crouching, bool wet, bool swimming)
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            if (dt <= 0 || distance < .0005f || !float.IsFinite(distance) || (!grounded && !swimming)) return false;
            float speed = distance / dt;
            float cadence = swimming ? Mathf.Lerp(.9f, 1.5f, Mathf.Clamp01(speed / 3))
                : crouching ? Mathf.Lerp(1.15f, 1.8f, Mathf.Clamp01(speed / 1.8f))
                : sprinting ? Mathf.Lerp(2.75f, 3.5f, Mathf.InverseLerp(3, 6.5f, speed))
                : Mathf.Lerp(1.65f, 2.35f, Mathf.InverseLerp(.8f, 3, speed));
            float stride = Mathf.Max(crouching ? .55f : .68f, speed / cadence) * stepVariation;
            GaitPhase += distance / stride * Mathf.PI;
            if (GaitPhase < nextContact) return false;
            // No catch-up sound burst after a hitch or an external transform correction.
            nextContact = (Mathf.Floor(GaitPhase / Mathf.PI) + 1) * Mathf.PI;
            stepVariation = Mathf.Lerp(.97f, 1.03f, (float)variation.NextDouble());
            float gain = swimming ? .27f : crouching ? .16f
                : sprinting ? Mathf.Lerp(.41f, .55f, Mathf.Clamp01(speed / 5.5f)) : Mathf.Lerp(.24f, .42f, Mathf.Clamp01(speed / 2.6f));
            EmitContact(wet, sprinting && speed > 3, gain, false);
            // Each contact already includes heel, sole and ground release. Fabric is occasional
            // high-passed rustle, never a second full footstep over every contact.
            if (!swimming && !crouching && variation.NextDouble() < (sprinting ? .38 : .18))
            {
                int index = cloth.Next(variation);
                Play(clothing[clothingCursor++ % clothing.Length], cloth.Clips[index], transform.position,
                    sprinting ? .13f : .085f, 1, .025f);
                TotalClothingCues++;
            }
            return true;
        }

        public void Land(float speed, bool wet)
        {
            if (speed < 3) return;
            GaitPhase = (Mathf.Floor(GaitPhase / Mathf.PI) + 1) * Mathf.PI;
            nextContact = GaitPhase + Mathf.PI;
            EmitContact(wet, false, Mathf.Clamp(.24f + speed * .025f, .32f, .65f), true);
        }

        private void EmitContact(bool wet, bool running, float gain, bool landing)
        {
            float side = TotalContacts % 2 == 0 ? -1 : 1;
            Vector3 origin = transform.position + transform.right * side * .1f + Vector3.up * .4f;
            ClipBank bank = ContactSurface(origin, wet, running);
            int index = bank.Next(variation);
            AudioClip clip = bank.Clips[index];
            float pitch = Mathf.Lerp(.97f, 1.025f, (float)variation.NextDouble()) * (landing ? .95f : 1);
            float variedGain = gain * Mathf.Lerp(.9f, 1.04f, (float)variation.NextDouble());
            AudioSource voice = contacts[contactCursor++ % contacts.Length];
            voice.panStereo = side * .045f;
            Play(voice, clip, LastContactPosition, variedGain, pitch, 0);
            if (clip != null)
            {
                if (!bank.Played[index]) { bank.Played[index] = true; UniqueClipsPlayed++; }
                LastClipName = clip.name;
            }
            TotalContacts++;
        }

        private ClipBank ContactSurface(Vector3 origin, bool wet, bool running)
        {
            LastContactPosition = origin - Vector3.up * .52f;
            if (wet) { SurfaceLabel = "Water"; return water; }
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1.2f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                LastContactPosition = hit.point;
                string name = hit.collider.name;
                if (Contains(name, "rock") || Contains(name, "stone")) { SurfaceLabel = "Stone"; return stone; }
                if (Contains(name, "log") || Contains(name, "tree") || Contains(name, "branch")
                    || Contains(name, "bark") || Contains(name, "wood")) { SurfaceLabel = "Wood"; return wood; }
                if (hit.collider is TerrainCollider && hit.collider.TryGetComponent(out Terrain terrain))
                {
                    TerrainData data = terrain.terrainData;
                    Vector3 local = hit.point - terrain.transform.position;
                    int x = Mathf.Clamp((int)(local.x / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
                    int z = Mathf.Clamp((int)(local.z / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
                    float[,,] weights = data.GetAlphamaps(x, z, 1, 1);
                    if (weights.GetLength(2) > 2 && weights[0, 0, 2] > .45f) { SurfaceLabel = "Gravel"; return gravel; }
                    if (hit.point.y < .8f) { SurfaceLabel = "Wet earth"; return mud; }
                }
            }
            SurfaceLabel = "Forest floor";
            return running ? forestRun : forestWalk;
        }

        private static bool Contains(string value, string word) => value.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
        private AudioSource CreateVoice(string name, float spatial)
        {
            var node = new GameObject(name); node.transform.SetParent(transform, false);
            var source = node.AddComponent<AudioSource>();
            source.playOnAwake = false; source.spatialBlend = spatial;
            source.minDistance = 1.8f; source.maxDistance = 14; source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Logarithmic; source.priority = 90;
            return source;
        }
        private static void Play(AudioSource source, AudioClip clip, Vector3 position, float gain, float pitch, float delay)
        {
            if (clip == null) return;
            source.Stop(); source.clip = clip; source.volume = gain; source.pitch = pitch;
            source.transform.position = position;
            if (delay > 0) source.PlayDelayed(delay); else source.Play();
        }
        private static int Playing(AudioSource[] sources)
        {
            int count = 0;
            foreach (AudioSource source in sources) if (source != null && source.isPlaying) count++;
            return count;
        }
        private static float Maximum(WeaponAudioMeter[] meters, bool rms)
        {
            float result = 0;
            foreach (WeaponAudioMeter meter in meters) if (meter != null) result = Mathf.Max(result, rms ? meter.Rms : meter.Peak);
            return result;
        }
        public void Pause()
        {
            foreach (AudioSource source in contacts) if (source != null) source.Stop();
            foreach (AudioSource source in clothing) if (source != null) source.Stop();
        }
        // Child voices belong to this component. Resources owns all preprocessed recordings.
    }
}

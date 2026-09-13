using UnityEngine;

namespace ForestExpedition.Player
{
    /// <summary>Finite recorded report, outdoor tail and mechanical voices; no per-shot allocations.</summary>
    public sealed class RifleAudio : MonoBehaviour
    {
        public const int ExpectedRecordedClipCount = 11;
        private const int ReportVoices = 4, TailVoices = 4, HandlingVoices = 2, ActionVoices = 2;
        private readonly AudioSource[] reports = new AudioSource[ReportVoices];
        private readonly AudioSource[] tails = new AudioSource[TailVoices];
        private readonly AudioSource[] handling = new AudioSource[HandlingVoices];
        private readonly AudioSource[] actions = new AudioSource[ActionVoices];
        private readonly bool[] pausedHandling = new bool[HandlingVoices];
        private readonly WeaponAudioMeter[] reportMeters = new WeaponAudioMeter[ReportVoices];
        private readonly WeaponAudioMeter[] handlingMeters = new WeaponAudioMeter[HandlingVoices];
        private readonly WeaponAudioMeter[] tailMeters = new WeaponAudioMeter[TailVoices];
        private readonly AudioClip[] reportClips = new AudioClip[3];
        private readonly AudioClip[] tailClips = new AudioClip[2];
        private readonly AudioClip[] handlingClips = new AudioClip[4];
        private readonly AudioClip[] actionClips = new AudioClip[2];
        private readonly float[] cueTimes = { 0.12f, 1.27f, 1.54f, 1.77f };
        private readonly System.Random variation = new System.Random(5179);
        private AudioClip fallbackReport, fallbackHandling;
        private int shotCursor, handlingCursor, tailCursor, nextCue, previousReport = -1;
        private bool reflectionPending;
        private double reflectionTime;
        private Vector3 reflectionPosition;
        private int reflectionVariant;
        public int RecordedClipCount { get; private set; }
        public int PlayedReports { get; private set; }
        public int PlayedHandlingCues { get; private set; }
        public int PlayedMechanicalShots { get; private set; }
        public int PlayedReflections { get; private set; }
        public bool ReflectionPending => reflectionPending;
        public int VoiceCapacity => ReportVoices + TailVoices + HandlingVoices + ActionVoices;
        public int ActiveVoices => Playing(reports) + Playing(tails) + Playing(handling) + Playing(actions);
        public float ShotPeak => Maximum(reportMeters, false);
        public float ShotRms => Maximum(reportMeters, true);
        public float HandlingPeak => Maximum(handlingMeters, false);
        public float HandlingRms => Maximum(handlingMeters, true);
        public float ReflectionPeak => Maximum(tailMeters, false);
        public float ReflectionRms => Maximum(tailMeters, true);
        public int ActiveHandlingVoices
        {
            get
            {
                var count = 0;
                foreach (var source in handling) if (source != null && source.isPlaying) count++;
                return count;
            }
        }

        public void Initialize()
        {
            for (var i = 0; i < reportClips.Length; i++) reportClips[i] = Load("report0" + (i + 1));
            for (var i = 0; i < tailClips.Length; i++) tailClips[i] = Load("reflection0" + (i + 1));
            handlingClips[0] = Load("magazine_out"); handlingClips[1] = Load("magazine_in");
            handlingClips[2] = Load("bolt_back"); handlingClips[3] = Load("bolt_forward");
            actionClips[0] = Load("mechanism01"); actionClips[1] = Load("mechanism02");
            for (var i = 0; i < reports.Length; i++)
            {
                reports[i] = CreateVoice("Recorded report " + i, 0.12f, 2, 90);
                reportMeters[i] = reports[i].gameObject.AddComponent<WeaponAudioMeter>();
            }
            for (var i = 0; i < tails.Length; i++)
            {
                tails[i] = CreateVoice("Outdoor reflection " + i, 0.95f, 5, 110);
                tailMeters[i] = tails[i].gameObject.AddComponent<WeaponAudioMeter>();
            }
            for (var i = 0; i < actions.Length; i++) actions[i] = CreateVoice("Quiet recorded cycling " + i, 0.05f, 1, 10);
            for (var i = 0; i < handling.Length; i++)
            {
                handling[i] = CreateVoice("Mechanical handling " + i, 0, 1, 8);
                handlingMeters[i] = handling[i].gameObject.AddComponent<WeaponAudioMeter>();
            }
        }

        private AudioClip Load(string name)
        {
            var clip = Resources.Load<AudioClip>("WeaponAudio/" + name);
            if (clip != null) { RecordedClipCount++; return clip; }
            if (name.StartsWith("reflection")) return null;
            if (name.StartsWith("report")) return fallbackReport != null ? fallbackReport : (fallbackReport = CreateFallback(false));
            return fallbackHandling != null ? fallbackHandling : (fallbackHandling = CreateFallback(true));
        }

        public void PlayShot(Vector3 position, Vector3 right)
        {
            var index = shotCursor++;
            var source = reports[index % reports.Length];
            previousReport = (previousReport + 1 + variation.Next(2)) % reportClips.Length;
            Play(source, reportClips[previousReport], position, Range(.74f, .78f), Range(.992f, 1.008f));
            var mechanism = actions[index % actions.Length];
            mechanism.Stop(); mechanism.clip = actionClips[index % actionClips.Length];
            mechanism.transform.position = position; mechanism.volume = .085f; mechanism.pitch = 1;
            mechanism.PlayDelayed(.027f);
            PlayedMechanicalShots++;
            // Coalesce the late forest decay after rapid fire. The original report retains its
            // immediate recorded crack/body; long tails do not accumulate into a second barrage.
            reflectionPending = true;
            reflectionTime = AudioSettings.dspTime + .19;
            reflectionVariant = index % tailClips.Length;
            reflectionPosition = position + right * ((index % 2 == 0 ? -1 : 1) * Range(5, 8));
            PlayedReports++;
        }

        private void Update()
        {
            if (!reflectionPending || AudioSettings.dspTime < reflectionTime) return;
            reflectionPending = false;
            AudioClip clip = tailClips[reflectionVariant];
            if (clip == null) return;
            Play(tails[tailCursor++ % tails.Length], clip, reflectionPosition, .15f, Range(.985f, 1.005f));
            PlayedReflections++;
        }

        public void BeginReload() { CancelReload(); nextCue = 0; }

        public void TickReload(float elapsed, Vector3 position)
        {
            while (nextCue < cueTimes.Length && elapsed >= cueTimes[nextCue])
            {
                Play(handling[handlingCursor++ % handling.Length], handlingClips[nextCue], position, 0.28f, 1);
                nextCue++;
                PlayedHandlingCues++;
            }
        }

        public void CancelReload()
        {
            nextCue = cueTimes.Length;
            for (var i = 0; i < handling.Length; i++)
            {
                if (handling[i] != null) handling[i].Stop();
                pausedHandling[i] = false;
            }
        }

        public void SetReloadPaused(bool paused)
        {
            for (var i = 0; i < handling.Length; i++)
            {
                var source = handling[i];
                if (source == null) continue;
                if (paused && source.isPlaying)
                {
                    pausedHandling[i] = true;
                    source.Pause();
                }
                else if (!paused && pausedHandling[i])
                {
                    pausedHandling[i] = false;
                    source.UnPause();
                }
            }
        }

        public void ShiftOrigin(Vector3 shift)
        {
            foreach (var source in reports) source.transform.position -= shift;
            foreach (var source in tails) source.transform.position -= shift;
            foreach (var source in handling) source.transform.position -= shift;
            foreach (var source in actions) source.transform.position -= shift;
            reflectionPosition -= shift;
        }

        private float Range(float minimum, float maximum) => Mathf.Lerp(minimum, maximum, (float)variation.NextDouble());

        private static int Playing(AudioSource[] sources)
        {
            var count = 0;
            foreach (var source in sources) if (source != null && source.isPlaying) count++;
            return count;
        }

        private AudioSource CreateVoice(string name, float spatialBlend, float near, float far)
        {
            var node = new GameObject(name); node.transform.SetParent(transform, false);
            var source = node.AddComponent<AudioSource>();
            source.playOnAwake = false; source.spatialBlend = spatialBlend;
            source.minDistance = near; source.maxDistance = far;
            source.rolloffMode = AudioRolloffMode.Logarithmic; source.dopplerLevel = 0;
            source.priority = 70;
            return source;
        }

        private static void Play(AudioSource source, AudioClip clip, Vector3 position, float volume, float pitch)
        {
            source.Stop(); source.clip = clip; source.volume = volume; source.pitch = pitch;
            source.transform.position = position; source.Play();
        }

        private static float Maximum(WeaponAudioMeter[] meters, bool rms)
        {
            var result = 0f;
            foreach (var meter in meters) if (meter != null) result = Mathf.Max(result, rms ? meter.Rms : meter.Peak);
            return result;
        }

        private static AudioClip CreateFallback(bool mechanism)
        {
            const int rate = 24000;
            var data = new float[mechanism ? 7200 : 12000];
            var random = new System.Random(mechanism ? 915 : 731);
            var low = 0f;
            for (var i = 0; i < data.Length; i++)
            {
                var t = (float)i / rate;
                var noise = (float)random.NextDouble() * 2 - 1;
                low = Mathf.Lerp(low, noise, 0.065f);
                data[i] = mechanism
                    ? noise * (Mathf.Exp(-Mathf.Abs(t - 0.015f) * 130) + Mathf.Exp(-Mathf.Abs(t - 0.12f) * 110)) * 0.42f
                    : Mathf.Clamp(noise * Mathf.Exp(-t * 125) * 0.65f + low * Mathf.Exp(-t * 9) * 0.5f, -0.72f, 0.72f);
            }
            var clip = AudioClip.Create(mechanism ? "Fallback mechanical clack" : "Fallback report", data.Length, 1, rate, false);
            clip.SetData(data, 0); return clip;
        }

        private void OnDestroy()
        {
            if (fallbackReport != null) Destroy(fallbackReport);
            if (fallbackHandling != null) Destroy(fallbackHandling);
            // Resources owns recorded clips; destroying them would invalidate other scene consumers.
        }
    }
}

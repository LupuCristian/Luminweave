using UnityEngine;
using ForestExpedition.Rendering;

namespace ForestExpedition.Player
{
    /// <summary>Finite recorded report, outdoor tail and mechanical voices; no per-shot allocations.</summary>
    public sealed class RifleAudio : MonoBehaviour
    {
        public const int ExpectedRecordedClipCount = 12;
        // Seven voices preserve 640 ms reports at the 100 ms firing interval.
        private const int ReportVoices = 7, TailVoices = 4, HandlingVoices = 2, CyclingVoices = 2;
        private readonly AudioSource[] reports = new AudioSource[ReportVoices];
        private readonly AudioSource[] tails = new AudioSource[TailVoices];
        private readonly AudioSource[] handling = new AudioSource[HandlingVoices];
        private readonly AudioSource[] cycling = new AudioSource[CyclingVoices];
        private readonly WeaponAudioMeter[] cyclingMeters = new WeaponAudioMeter[CyclingVoices];
        private readonly bool[] pausedHandling = new bool[HandlingVoices];
        private readonly WeaponAudioMeter[] reportMeters = new WeaponAudioMeter[ReportVoices];
        private readonly WeaponAudioMeter[] handlingMeters = new WeaponAudioMeter[HandlingVoices];
        private readonly WeaponAudioMeter[] tailMeters = new WeaponAudioMeter[TailVoices];
        private readonly WeaponReportEnvelope[] reportEnvelopes = new WeaponReportEnvelope[ReportVoices];
        private readonly WeaponReportEnvelope[] reflectionEnvelopes = new WeaponReportEnvelope[TailVoices];
        private readonly AcousticEmitter[] reflectionEmitters = new AcousticEmitter[TailVoices];
        private readonly AudioClip[] reportClips = new AudioClip[5];
        private readonly AudioClip[] tailClips = new AudioClip[2];
        private readonly AudioClip[] handlingClips = new AudioClip[4];
        private readonly float[] cueTimes = { 0.12f, 1.27f, 1.54f, 1.77f };
        private readonly System.Random variation = new System.Random(5179);
        private AudioClip fallbackReport, fallbackHandling, cyclingClip;
        private int shotCursor, handlingCursor, tailCursor, nextCue, previousReport = -1;
        private bool reflectionPending;
        private System.Action<AcousticReflection, AcousticReflection> reflectionReceiver;
        public int RecordedClipCount { get; private set; }
        public int PlayedReports { get; private set; }
        public int PlayedHandlingCues { get; private set; }
        public int ScheduledCycles { get; private set; }
        public int ActiveCyclingVoices => Playing(cycling);
        public float CyclingPeak => Maximum(cyclingMeters, false);
        public float CyclingRms => Maximum(cyclingMeters, true);
        public int PlayedReflections { get; private set; }
        public bool ReflectionPending => reflectionPending;
        public int LastReflectionCount { get; private set; }
        public AcousticReflection PrimaryReflection { get; private set; }
        public AcousticReflection SecondaryReflection { get; private set; }
        public int VoiceCapacity => ReportVoices + TailVoices + HandlingVoices + CyclingVoices;
        public int ActiveVoices => Playing(reports) + Playing(tails) + Playing(handling) + Playing(cycling);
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
            cyclingClip = Load("cycling_action");
            for (var i = 0; i < reports.Length; i++)
            {
                reports[i] = CreateVoice("Recorded report " + i, 0, 2, 90);
                reportEnvelopes[i] = reports[i].gameObject.AddComponent<WeaponReportEnvelope>();
                reportEnvelopes[i].Initialize(AudioSettings.outputSampleRate);
                reportMeters[i] = reports[i].gameObject.AddComponent<WeaponAudioMeter>();
            }
            for (var i = 0; i < tails.Length; i++)
            {
                tails[i] = CreateVoice("Outdoor reflection " + i, 1, 25, 320);
                reflectionEmitters[i] = tails[i].GetComponent<AcousticEmitter>();
                reflectionEnvelopes[i] = tails[i].gameObject.AddComponent<WeaponReportEnvelope>();
                reflectionEnvelopes[i].Initialize(AudioSettings.outputSampleRate);
                tailMeters[i] = tails[i].gameObject.AddComponent<WeaponAudioMeter>();
            }
            reflectionReceiver = ReceiveReflections;
            for (var i = 0; i < handling.Length; i++)
            {
                handling[i] = CreateVoice("Mechanical handling " + i, 0, 1, 8);
                handlingMeters[i] = handling[i].gameObject.AddComponent<WeaponAudioMeter>();
            }
            for (var i = 0; i < cycling.Length; i++)
            {
                cycling[i] = CreateVoice("Recorded receiver cycle " + i, 0, 1, 8);
                cyclingMeters[i] = cycling[i].gameObject.AddComponent<WeaponAudioMeter>();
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
            foreach (var envelope in reportEnvelopes) envelope.SoftenPreviousReport();
            reportEnvelopes[index % reports.Length].BeginReport();
            previousReport = (previousReport + 1 + variation.Next(reportClips.Length - 1)) % reportClips.Length;
            Play(source, reportClips[previousReport], position, Range(.98f, 1.0f), Range(.994f, 1.006f));
            AudioSource cycle = cycling[index % cycling.Length];
            cycle.Stop(); cycle.clip = cyclingClip; cycle.pitch = 1; cycle.volume = .65f;
            cycle.transform.position = position;
            // The recording's rear-stop transient occurs 18.6 ms into the excerpt,
            // matching the animated receiver's rear-most position about 40 ms after Fire.
            cycle.PlayScheduled(AudioSettings.dspTime + .022);
            ScheduledCycles++;
            // New shots replace not-yet-arrived distant reflections and make room in
            // already-playing tails. The accepted close report and ambience are untouched.
            foreach (AcousticEmitter emitter in reflectionEmitters) if (emitter.Pending) emitter.Stop();
            foreach (WeaponReportEnvelope envelope in reflectionEnvelopes) envelope.SoftenPreviousReport();
            LastReflectionCount = 0; PrimaryReflection = SecondaryReflection = default;
            ForestAcoustics acoustics = ForestAcoustics.Current;
            reflectionPending = acoustics != null && acoustics.RequestReflection(this, position, right,
                AudioSettings.dspTime, reflectionReceiver);
            PlayedReports++;
        }

        private void ReceiveReflections(AcousticReflection first, AcousticReflection second)
        {
            reflectionPending = false;
            PrimaryReflection = first; SecondaryReflection = second;
            LastReflectionCount = (first.Valid ? 1 : 0) + (second.Valid ? 1 : 0);
            float total = Mathf.Max(1, first.Strength + second.Strength);
            if (first.Valid) PlayReflection(first, .44f * first.Strength / total);
            if (second.Valid) PlayReflection(second, .44f * second.Strength / total);
        }

        private void PlayReflection(AcousticReflection reflection, float gain)
        {
            int index = tailCursor++ % tails.Length;
            AudioClip clip = tailClips[index % tailClips.Length];
            if (clip == null) return;
            tails[index].transform.position = reflection.Point;
            reflectionEnvelopes[index].BeginReport();
            reflectionEmitters[index].PlayReflected(clip, gain, Range(.992f, 1.008f), reflection);
            PlayedReflections++;
        }

        public void CancelEnvironmentalReflections()
        {
            ForestAcoustics.Current?.CancelReflection(this);
            reflectionPending = false;
            foreach (AcousticEmitter emitter in reflectionEmitters) if (emitter != null) emitter.Stop();
        }

        public void CancelCycling()
        {
            foreach (AudioSource source in cycling) if (source != null) source.Stop();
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
            foreach (var source in cycling) source.transform.position -= shift;
            PrimaryReflection = PrimaryReflection.Shifted(shift);
            SecondaryReflection = SecondaryReflection.Shifted(shift);
            ForestAcoustics.Current?.ShiftReflectionRequest(this, shift);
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
            if (spatialBlend > .5f) node.AddComponent<AcousticEmitter>().Initialize(source);
            return source;
        }

        private static void Play(AudioSource source, AudioClip clip, Vector3 position, float volume, float pitch)
        {
            source.Stop(); source.clip = clip; source.volume = volume; source.pitch = pitch;
            source.transform.position = position;
            var propagation = source.GetComponent<AcousticEmitter>();
            if (propagation != null) propagation.Play(clip, volume, pitch); else source.Play();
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
            CancelEnvironmentalReflections();
            CancelCycling();
            if (fallbackReport != null) Destroy(fallbackReport);
            if (fallbackHandling != null) Destroy(fallbackHandling);
            // Resources owns recorded clips; destroying them would invalidate other scene consumers.
        }
    }
}

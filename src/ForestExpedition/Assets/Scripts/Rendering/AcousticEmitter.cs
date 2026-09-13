using System;
using UnityEngine;

namespace ForestExpedition.Rendering
{
    /// <summary>Owns propagation scheduling and filtering, while its caller retains the audio voice and clip lifetime.</summary>
    public sealed class AcousticEmitter : MonoBehaviour
    {
        private ForestAcoustics acoustics;
        private AudioLowPassFilter filter;
        private bool ownsFilter, initialized, registered, snapNextPath, suddenArrival;
        private float baseGain, openCutoff, signalCutoff, outboundDistance, targetOcclusion, targetDistance, occlusion;
        private double scheduledAt;
        public AudioSource Source { get; private set; }
        public Transform IgnoredRoot { get; private set; }
        public float NextProbe { get; internal set; }
        public float Occlusion => occlusion;
        public float CurrentCutoff => filter != null ? filter.cutoffFrequency : openCutoff;
        public float LastPropagationDelay { get; private set; }
        public double LastScheduledTime => scheduledAt;
        public bool Pending => initialized && AudioSettings.dspTime < scheduledAt;
        public bool HasSignal => initialized && Source != null && (Source.isPlaying || Pending);

        public void Initialize(AudioSource source, float maximumCutoff = 19000, Transform ignoredRoot = null)
        {
            if (initialized) throw new InvalidOperationException("Acoustic emitter is already initialized.");
            Source = source != null ? source : throw new ArgumentNullException(nameof(source));
            if (Source.gameObject != gameObject) throw new ArgumentException("The acoustic emitter must share its source's GameObject.");
            IgnoredRoot = ignoredRoot;
            filter = GetComponent<AudioLowPassFilter>(); ownsFilter = filter == null;
            if (filter == null) filter = gameObject.AddComponent<AudioLowPassFilter>();
            openCutoff = Mathf.Clamp(ownsFilter ? maximumCutoff : Mathf.Min(maximumCutoff, filter.cutoffFrequency), 500, 22000);
            filter.cutoffFrequency = openCutoff; filter.lowpassResonanceQ = 1;
            signalCutoff = openCutoff;
            baseGain = Source.volume; initialized = true;
            EnsureRegistered();
        }

        public void Play(AudioClip clip, float gain, float pitch = 1, bool sudden = false)
        {
            outboundDistance = 0; signalCutoff = openCutoff;
            Schedule(clip, gain, pitch, sudden, AudioSettings.dspTime, false);
        }

        public void PlayReflected(AudioClip clip, float gain, float pitch, AcousticReflection reflection)
        {
            if (!reflection.Valid) return;
            outboundDistance = reflection.OutboundDistance;
            signalCutoff = Mathf.Min(openCutoff, reflection.Cutoff);
            Schedule(clip, gain, pitch, false, reflection.EmittedAt, true);
        }

        private void Schedule(AudioClip clip, float gain, float pitch, bool sudden, double emittedAt, bool reflected)
        {
            if (!initialized || clip == null) return;
            EnsureRegistered();
            Source.Stop(); Source.clip = clip; Source.loop = false; Source.pitch = Mathf.Clamp(pitch, .25f, 3);
            baseGain = Mathf.Clamp01(gain); NextProbe = 0; snapNextPath = true; suddenArrival = sudden;
            targetDistance = acoustics != null ? acoustics.DistanceTo(transform.position) : 0;
            float pathDistance = outboundDistance + targetDistance;
            LastPropagationDelay = !reflected && pathDistance <= 2 ? 0 : Mathf.Min(4, pathDistance / ForestAcoustics.SoundSpeed);
            scheduledAt = emittedAt + LastPropagationDelay;
            if (reflected) scheduledAt = Math.Max(scheduledAt, AudioSettings.dspTime + .005);
            Source.volume = baseGain * Mathf.Lerp(1, .30f, occlusion);
            if (LastPropagationDelay > 0) Source.PlayScheduled(scheduledAt); else Source.Play();
        }

        public void SetContinuousGain(float value)
        {
            if (!initialized) return;
            EnsureRegistered(); baseGain = Mathf.Clamp01(value);
            Source.volume = baseGain * Mathf.Lerp(1, .30f, occlusion);
        }

        public void Stop()
        {
            scheduledAt = 0; suddenArrival = false;
            if (Source != null) Source.Stop();
        }

        internal void SetPath(float obstruction, float distance)
        {
            targetOcclusion = Mathf.Clamp01(obstruction); targetDistance = Mathf.Max(0, distance);
            if (snapNextPath) { occlusion = targetOcclusion; snapNextPath = false; }
        }

        internal void ApplyPath(float deltaTime)
        {
            if (!initialized || Source == null || filter == null) return;
            occlusion = Mathf.Lerp(occlusion, targetOcclusion, 1 - Mathf.Exp(-Mathf.Min(deltaTime, .1f) * 9));
            float airCutoff = Mathf.Lerp(signalCutoff, Mathf.Min(signalCutoff, 6500), Mathf.Clamp01((outboundDistance + targetDistance) / 160));
            filter.cutoffFrequency = Mathf.Lerp(airCutoff, Mathf.Min(signalCutoff, 650), occlusion);
            Source.volume = baseGain * Mathf.Lerp(1, .30f, occlusion);
            if (suddenArrival && AudioSettings.dspTime >= scheduledAt && Source.isPlaying)
            {
                suddenArrival = false;
                if (targetDistance > 3 && targetDistance < Source.maxDistance && !AudioListener.pause)
                {
                    float distanceGain = Source.rolloffMode == AudioRolloffMode.Linear
                        ? 1 - Mathf.InverseLerp(Source.minDistance, Source.maxDistance, targetDistance)
                        : Mathf.Min(1, Source.minDistance / Mathf.Max(.01f, targetDistance));
                    float audible = Source.volume * distanceGain * AudioListener.volume;
                    if (audible > .035f && acoustics != null) acoustics.ReportSuddenArrival(audible);
                }
            }
        }

        internal void ClearPath()
        {
            registered = false; acoustics = null; targetOcclusion = occlusion = 0;
            if (Source != null) Source.volume = baseGain;
            if (filter != null) filter.cutoffFrequency = openCutoff;
        }

        private void EnsureRegistered()
        {
            ForestAcoustics current = ForestAcoustics.Current;
            if (!initialized || current == null || (registered && acoustics == current)) return;
            if (registered && acoustics != null) acoustics.Unregister(this);
            acoustics = current; registered = acoustics.Register(this);
        }
        private void OnEnable() { if (initialized) { NextProbe = 0; EnsureRegistered(); } }
        // Bootstrap constructs some permanent weapon voices before the acoustic
        // service. Count their ownership after construction, before first playback.
        private void Start() { EnsureRegistered(); }
        private void OnDisable()
        {
            Stop();
            if (registered && acoustics != null) acoustics.Unregister(this);
            ClearPath();
        }
        private void OnDestroy()
        {
            if (registered && acoustics != null) acoustics.Unregister(this);
            if (ownsFilter && filter != null) Destroy(filter);
        }
    }
}

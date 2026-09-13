using System;
using ForestExpedition.Rendering;
using ForestExpedition.Survival;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ForestExpedition.Player
{
    /// <summary>Subtle bodily feedback driven by condition and sounds received by the player.</summary>
    public sealed class ExplorerStressPresentation : MonoBehaviour
    {
        private FirstPersonExplorer explorer;
        private SurvivalController survival;
        private ForestAcoustics acoustics;
        private AudioSource pulse;
        private AudioClip pulseClip;
        private float previousHealth, nextPulse, nextSound;
        private bool simulationEnabled;
        public ExplorerStress State { get; } = new ExplorerStress();
        public float EffectsVolume { get; set; } = 0.65f;
        public bool IsSteadying { get; private set; }
        public int PulseCount { get; private set; }
        public void SetSimulationEnabled(bool value) { simulationEnabled = value; if (!value && pulse != null) pulse.Stop(); }
        public void RestoreSnapshot(ExplorerStressSnapshot snapshot)
        {
            State.RestoreSnapshot(snapshot); previousHealth = explorer.Vitals.Health; nextSound = 0; nextPulse = 0;
            if (pulse != null) pulse.Stop();
        }
        public string Condition => State.Arousal < 0.15 ? "SETTLED" : State.Arousal < 0.42 ? "ALERT" : State.Arousal < 0.7 ? "TENSE" : "OVERWHELMED";
        public string Sensation
        {
            get
            {
                if (IsSteadying) return "Slowing your breathing";
                switch (State.Cause)
                {
                    case StressCause.Breathlessness: return explorer.IsUnderwater ? "Need air · reach the surface" : "Catch your breath";
                    case StressCause.Cold: return "Shivering · find shelter and warmth";
                    case StressCause.Injury: return "Injured · rest somewhere safe";
                    case StressCause.Exertion: return "Heart racing · slow down";
                    case StressCause.SuddenSound: return "Startled · listening to the forest";
                    default: return "";
                }
            }
        }

        public void Initialize(FirstPersonExplorer player, SurvivalController conditions, bool enableSimulation)
        {
            explorer = player; survival = conditions; simulationEnabled = enableSimulation; previousHealth = player.Vitals.Health;
            DistantStorm.ThunderHeard += HearSuddenSound;
            acoustics = ForestAcoustics.Current; if (acoustics != null) acoustics.SuddenSoundHeard += HearSuddenSound;
            explorer.Respawning += OnRespawn;
            var node = new GameObject("Explorer pulse"); node.transform.SetParent(player.transform, false);
            pulse = node.AddComponent<AudioSource>(); pulse.playOnAwake = false; pulse.spatialBlend = 0;
            pulse.priority = 150; pulse.dopplerLevel = 0;
            pulseClip = CreatePulse(); pulse.clip = pulseClip;
        }

        private void Update()
        {
            if (explorer == null || !simulationEnabled || !explorer.HasStarted || explorer.IsPaused || !explorer.Vitals.IsAlive)
            { IsSteadying = false; if (pulse != null && pulse.isPlaying) pulse.Stop(); return; }
            float health = explorer.Vitals.Health;
            if (health < previousHealth - 0.035f) State.HearSuddenSound(Mathf.Clamp01((previousHealth - health) * 2));
            previousHealth = health;
            IsSteadying = SteadyPressed() && explorer.WorldSpeed < 0.3f && !explorer.IsUnderwater && !explorer.IsAimingRifle;
            var condition = new StressConditions(Mathf.Clamp01(1 - explorer.Vitals.Breath),
                Math.Clamp((36.0 - survival.State.BodyTemperatureC) / 2.8, 0, 1), 1 - health,
                Math.Max(explorer.IsSprinting ? 0.8 : 0, 1 - explorer.Vitals.Stamina),
                Math.Clamp(survival.HeatExposure * 0.7 + (survival.IsSheltered ? 0.3 : 0), 0, 1), IsSteadying);
            State.Tick(Mathf.Min(Time.deltaTime, 0.1f), condition);
            if (Time.unscaledTime < nextPulse || State.Arousal < 0.3 || EffectsVolume <= 0) return;
            nextPulse = Time.unscaledTime + Mathf.Lerp(0.92f, 0.46f, (float)State.Arousal);
            pulse.pitch = Mathf.Lerp(0.96f, 1.10f, (float)State.Arousal);
            pulse.volume = Mathf.Clamp01(EffectsVolume) * Mathf.Lerp(0.025f, 0.095f, (float)State.Arousal); pulse.Play();
            PulseCount++;
        }
        public void HearSuddenSound(float strength)
        {
            if (!simulationEnabled || explorer.IsPaused || !explorer.HasStarted || !explorer.Vitals.IsAlive || Time.unscaledTime < nextSound) return;
            State.HearSuddenSound(Mathf.Clamp01(strength)); nextSound = Time.unscaledTime + 1.4f;
        }
        private void OnRespawn(Vector3 _) { State.Respawn(); previousHealth = 1; }
        private static AudioClip CreatePulse()
        {
            const int rate = 24000; var samples = new float[rate / 3];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate;
                samples[i] = Beat(t, 57, 33) + Beat(t - 0.105f, 72, 46) * 0.48f;
            }
            var clip = AudioClip.Create("Authored quiet double pulse", samples.Length, 1, rate, false); clip.SetData(samples, 0); return clip;
        }
        private static float Beat(float time, float frequency, float decay) => time < 0 ? 0
            : Mathf.Sin(time * frequency * Mathf.PI * 2) * Mathf.Exp(-time * decay) * Mathf.Min(1, time * 500);
        private void OnDestroy()
        {
            DistantStorm.ThunderHeard -= HearSuddenSound;
            if (acoustics != null) acoustics.SuddenSoundHeard -= HearSuddenSound;
            if (explorer != null) explorer.Respawning -= OnRespawn;
            if (pulse != null) { pulse.Stop(); Destroy(pulse.gameObject); } if (pulseClip != null) Destroy(pulseClip);
        }
#if ENABLE_INPUT_SYSTEM
        private static bool SteadyPressed() => Keyboard.current?.bKey.isPressed == true;
#else
        private static bool SteadyPressed() => Input.GetKey(KeyCode.B);
#endif
    }
}

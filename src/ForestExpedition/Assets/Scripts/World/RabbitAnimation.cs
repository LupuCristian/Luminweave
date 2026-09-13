using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>Plays the rabbit's authored, baked skeletal clips without root-motion ownership.</summary>
    internal sealed class RabbitAnimation
    {
        private readonly Animation animation;
        private readonly AnimationState idle, run, alert, dead;
        private AnimationState current;

        public RabbitAnimation(Transform model)
        {
            animation = model.GetComponentInChildren<Animation>();
            if (animation == null) return;
            animation.playAutomatically = false;
            foreach (AnimationState state in animation)
            {
                state.wrapMode = WrapMode.Loop;
                if (state.name.Contains("RabbitIdle")) idle = state;
                else if (state.name.Contains("RabbitRun")) run = state;
                else if (state.name.Contains("RabbitAlert")) alert = state;
                else if (state.name.Contains("RabbitDead")) { dead = state; state.wrapMode = WrapMode.ClampForever; }
            }
        }

        public void Reset(float variation)
        {
            if (animation == null) return;
            animation.Stop(); current = null;
            if (idle != null) idle.time = Mathf.Repeat(variation, idle.length);
        }

        public void Tick(WildlifeMood mood, float speed)
        {
            if (animation == null) return;
            var selected = speed > 0.1f ? run : mood == WildlifeMood.Alert || mood == WildlifeMood.Suspicious ? alert : idle;
            if (selected == null) return;
            if (selected == run) selected.speed = Mathf.Clamp(speed / 1.8f, 0.7f, 2.2f);
            else selected.speed = 1;
            if (current == selected) return;
            animation.CrossFade(selected.name, 0.16f); current = selected;
        }

        public void FreezeDeath()
        {
            if (animation == null) return;
            if (dead != null)
            {
                animation.Play(dead.name); dead.time = dead.length;
                animation.Sample();
            }
            animation.Stop();
        }
    }
}

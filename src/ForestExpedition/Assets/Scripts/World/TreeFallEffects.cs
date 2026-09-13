using UnityEngine;
using ForestExpedition.Rendering;

namespace ForestExpedition.World
{
    /// <summary>Contact-driven sound and disturbance for a felled trunk, scoped to its owning terrain tile.</summary>
    public sealed class TreeFallEffects : MonoBehaviour
    {
        private ForestWorld world;
        private AudioSource sound;
        private AcousticEmitter propagation;
        private AudioClip creak, thud;
        private float nextContact;

        public void Initialize(ForestWorld forest)
        {
            world = forest;
            sound = gameObject.AddComponent<AudioSource>();
            sound.spatialBlend = 1;
            sound.playOnAwake = false;
            sound.minDistance = 5;
            sound.maxDistance = 100;
            sound.dopplerLevel = 0.15f;
            propagation = gameObject.AddComponent<AcousticEmitter>(); propagation.Initialize(sound, ignoredRoot: transform);
            creak = Resources.Load<AudioClip>("ForestAudio/tree_creak");
            thud = Resources.Load<AudioClip>("ForestFoley/wood03");
            sound.pitch = 0.75f;
            if (creak != null) propagation.Play(creak, 0.85f, .75f, true);
            world?.EmitNoise(transform.position, 45);
        }

        private void OnCollisionEnter(Collision collision)
        {
            float speed = collision.relativeVelocity.magnitude;
            var player = collision.gameObject.GetComponentInParent<Player.FirstPersonExplorer>();
            if (player != null && speed > 3) player.Vitals.Damage(Mathf.Min(0.5f, speed / 35));
            if (speed < 1.2f || Time.time < nextContact || collision.contactCount == 0) return;
            nextContact = Time.time + 0.65f;
            ContactPoint contact = collision.GetContact(0);
            sound.pitch = Mathf.Lerp(0.62f, 0.85f, Mathf.Clamp01(speed / 9));
            if (thud != null) propagation.Play(thud, Mathf.Clamp01(speed / 5), sound.pitch, true);
            world?.ReportImpact(contact.point, contact.normal, Mathf.Clamp(speed * 8, 12, 60));
        }
    }
}

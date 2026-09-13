using UnityEngine;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Temporary native witness; observes contacts without modifying the borrowed rigidbody.</summary>
    public sealed class StoneContactProbe : MonoBehaviour
    {
        private Collider platform;
        public int MaximumPlatformContacts { get; private set; }
        public int UnexpectedContacts { get; private set; }
        public string UnexpectedCollider { get; private set; }

        public void Initialize(Collider expectedPlatform) => platform = expectedPlatform;
        public void ResetPlatformCount() => MaximumPlatformContacts = 0;
        private void OnCollisionEnter(Collision collision) => Observe(collision);
        private void OnCollisionStay(Collision collision) => Observe(collision);

        private void Observe(Collision collision)
        {
            if (!enabled || platform == null) return;
            if (collision.collider == platform)
                MaximumPlatformContacts = Mathf.Max(MaximumPlatformContacts, collision.contactCount);
            else
            {
                UnexpectedContacts += collision.contactCount;
                if (UnexpectedCollider == null) UnexpectedCollider = collision.collider.name;
            }
        }
    }
}

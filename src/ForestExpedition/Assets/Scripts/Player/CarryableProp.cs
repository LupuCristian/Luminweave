using UnityEngine;

namespace ForestExpedition.Player
{
    /// <summary>Marks a small physical object that can be carried. The Rigidbody always owns its motion.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class CarryableProp : MonoBehaviour
    {
        private Collider[] shapes;
        private Collider ignoredPlayer;
        private float collisionRestoreAt;
        public Rigidbody Body { get; private set; }
        public string DisplayName { get; private set; } = "Object";
        public bool IsHeld { get; private set; }

        private void Awake()
        {
            Body = GetComponent<Rigidbody>();
            shapes = GetComponentsInChildren<Collider>();
        }

        public void Initialize(string displayName)
        {
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Object" : displayName;
        }

        public void SetHeld(bool held, Collider player)
        {
            IsHeld = held;
            if (held)
            {
                RestorePlayerCollision();
                ignoredPlayer = player;
                foreach (var shape in shapes) if (shape != null && player != null) Physics.IgnoreCollision(shape, player, true);
                Body.WakeUp();
            }
            else collisionRestoreAt = Time.time + 0.35f;
        }

        private void Update()
        {
            if (!IsHeld && ignoredPlayer != null && Time.time >= collisionRestoreAt) RestorePlayerCollision();
        }

        private void RestorePlayerCollision()
        {
            if (ignoredPlayer != null)
                foreach (var shape in shapes) if (shape != null) Physics.IgnoreCollision(shape, ignoredPlayer, false);
            ignoredPlayer = null;
        }

        private void OnDisable()
        {
            IsHeld = false;
            RestorePlayerCollision();
        }
    }
}

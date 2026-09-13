using System;
using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>Shared damage contract for wildlife; behavior and death presentation belong to their owner.</summary>
    public sealed class LivingEntity : MonoBehaviour
    {
        public string DisplayName { get; private set; }
        public float Health { get; private set; }
        public float MaxHealth { get; private set; }
        public bool IsAlive => Health > 0;
        public event Action<float, Vector3, Vector3> Damaged;
        public event Action<Vector3> Died;

        public void Initialize(string displayName, float maxHealth)
        {
            DisplayName = displayName;
            MaxHealth = Mathf.Max(1, maxHealth);
            Health = MaxHealth;
        }

        public void ApplyDamage(float amount, Vector3 point, Vector3 direction)
        {
            if (!IsAlive || amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount)) return;
            Health = Mathf.Max(0, Health - amount);
            Damaged?.Invoke(amount, point, direction);
            if (!IsAlive) Died?.Invoke(direction);
        }
    }
}

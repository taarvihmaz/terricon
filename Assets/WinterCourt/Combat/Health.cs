using System;
using UnityEngine;

namespace WinterCourtCombat
{
    public interface IIncomingDamageModifier
    {
        float ModifyDamage(float amount, Vector2? sourcePosition);
    }

    [DisallowMultipleComponent]
    public sealed class Health : MonoBehaviour
    {
        [SerializeField, Min(1f)] float maxHealth = 100f;
        [SerializeField, Min(0f)] float invulnerabilityDuration = 0.5f;

        float? currentHealth;
        double invulnerableUntil;
        float? runMaxHealth;
        float runDamageScale = 1f;
        float runInvulnerabilityBonus;

        public float MaxHealth => Mathf.Max(1f, runMaxHealth ?? maxHealth);
        public float CurrentHealth => currentHealth ?? MaxHealth;
        public float InvulnerabilityDuration => Mathf.Max(0f, invulnerabilityDuration) + runInvulnerabilityBonus;
        public bool IsDead => CurrentHealth <= 0f;
        public Vector2? LastDamageOrigin { get; private set; }

        public event Action<Health> HealthChanged;
        public event Action<Health> Damaged;
        public event Action<Health> Died;

        internal void ApplyMaxHealth(float value)
        {
            if (!IsPositiveFinite(value)) return;
            maxHealth = Mathf.Max(1f, value);
            if (currentHealth.HasValue)
                currentHealth = Mathf.Min(currentHealth.Value, maxHealth);
        }

        internal void ConfigureRunStats(float maximum, float incomingScale, float invulnerabilityBonus, float? restored = null)
        {
            if (!IsPositiveFinite(maximum))
                return;

            float previousMax = MaxHealth;
            float previousHealth = CurrentHealth;
            runMaxHealth = maximum;
            runDamageScale = Mathf.Clamp(incomingScale, 0.55f, 1f);
            runInvulnerabilityBonus = Mathf.Clamp(invulnerabilityBonus, 0f, 0.4f);
            float target = restored ?? (previousHealth > 0f ?
                previousHealth + Mathf.Max(0f, MaxHealth - previousMax) : 0f);
            currentHealth = Mathf.Clamp(target, 0f, MaxHealth);
            if (!Mathf.Approximately(previousMax, MaxHealth) || !Mathf.Approximately(previousHealth, CurrentHealth))
                HealthChanged?.Invoke(this);
        }

        internal void ClearRunStats()
        {
            if (!runMaxHealth.HasValue)
                return;

            float previousMax = MaxHealth;
            float previousHealth = CurrentHealth;
            runMaxHealth = null;
            runDamageScale = 1f;
            runInvulnerabilityBonus = 0f;
            currentHealth = Mathf.Min(previousHealth, MaxHealth);
            if (!Mathf.Approximately(previousMax, MaxHealth) || !Mathf.Approximately(previousHealth, CurrentHealth))
                HealthChanged?.Invoke(this);
        }

        internal void ProtectFor(float duration)
        {
            if (IsPositiveFinite(duration))
                invulnerableUntil = Math.Max(invulnerableUntil, Time.timeAsDouble + duration);
        }

        public bool TryDamage(float amount) => TryDamage(amount, null);

        public bool TryDamage(float amount, Vector2? sourcePosition)
        {
            double now = Time.timeAsDouble;
            if (!isActiveAndEnabled || IsDead || !IsPositiveFinite(amount) || now < invulnerableUntil)
                return false;

            if (TryGetComponent(out IIncomingDamageModifier defense))
            {
                amount = defense.ModifyDamage(amount, sourcePosition);
                if (!IsPositiveFinite(amount)) return false;
            }

            float previousHealth = CurrentHealth;
            float remainingHealth = Mathf.Max(0f, previousHealth - amount * runDamageScale);
            if (remainingHealth >= previousHealth)
                return false;

            currentHealth = remainingHealth;
            LastDamageOrigin = sourcePosition;
            invulnerableUntil = now + InvulnerabilityDuration;
            HealthChanged?.Invoke(this);
            Damaged?.Invoke(this);
            if (remainingHealth <= 0f)
                Died?.Invoke(this);

            return true;
        }

        public bool TryHeal(float amount)
        {
            if (!isActiveAndEnabled || IsDead || !IsPositiveFinite(amount))
                return false;

            float previousHealth = CurrentHealth;
            float healedHealth = Mathf.Min(MaxHealth, previousHealth + amount);
            if (healedHealth <= previousHealth)
                return false;

            currentHealth = healedHealth;
            HealthChanged?.Invoke(this);
            return true;
        }

        static bool IsPositiveFinite(float amount) => amount > 0f && !float.IsInfinity(amount);
    }
}

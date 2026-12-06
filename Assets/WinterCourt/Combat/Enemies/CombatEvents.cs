using System;
using UnityEngine;

namespace WinterCourtCombat
{
    public static class CombatEvents
    {
        public static event Action<EnemyBrain> EnemySpawned;
        public static event Action<EnemyBrain> EnemyDamaged;
        public static event Action<EnemyBrain> EnemyKilled;
        public static event Action<Health> PlayerDamaged;
        public static event Action<Health> PlayerDied;
        public static event Action<EnemyBrain, string> EnemyCue;
        public static event Action<KingBrain> BossActivated;
        public static event Action<KingBrain> BossPhaseChanged;
        public static event Action<KingBrain> BossDefeated;

        internal static void Spawned(EnemyBrain enemy) => EnemySpawned?.Invoke(enemy);
        internal static void Damaged(EnemyBrain enemy) => EnemyDamaged?.Invoke(enemy);
        internal static void Killed(EnemyBrain enemy) => EnemyKilled?.Invoke(enemy);
        internal static void DamagedPlayer(Health player) => PlayerDamaged?.Invoke(player);
        internal static void KilledPlayer(Health player) => PlayerDied?.Invoke(player);
        internal static void Cue(EnemyBrain enemy, string name) => EnemyCue?.Invoke(enemy, name);
        internal static void ActivatedBoss(KingBrain boss) => BossActivated?.Invoke(boss);
        internal static void ChangedBossPhase(KingBrain boss) => BossPhaseChanged?.Invoke(boss);
        internal static void DefeatedBoss(KingBrain boss) => BossDefeated?.Invoke(boss);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            EnemySpawned = null;
            EnemyDamaged = null;
            EnemyKilled = null;
            PlayerDamaged = null;
            PlayerDied = null;
            EnemyCue = null;
            BossActivated = null;
            BossPhaseChanged = null;
            BossDefeated = null;
        }
    }
}

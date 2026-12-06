using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtCombat;

namespace WinterCourtRun
{
    sealed class RunWaveDirector
    {
        static readonly float[] SpawnRadii = { 5.1f, 4.4f, 5.8f, 3.6f, 6.4f, 2.7f };
        static readonly Vector2[] ServiceYardSpawns =
        {
            new(-9.1f, -14.2f), new(8.7f, -14.3f), new(-8.9f, -21.4f),
            new(8.7f, -21.4f), new(.1f, -12.5f), new(-.1f, -22.1f)
        };
        const int RingSectors = 16;
        const float SpawnFootprint = 0.56f;
        const float SpawnSeparationSquared = 1.45f * 1.45f;

        readonly RunWaveSettings settings;
        readonly HashSet<EnemyBrain> targets = new HashSet<EnemyBrain>();
        readonly Queue<GameObject> pending = new Queue<GameObject>();
        readonly List<Vector2> recoveryRoute = new List<Vector2>();
        readonly List<EnemyBrain> obsolete = new List<EnemyBrain>();
        readonly Scene scene;
        readonly EnemyNavigation navigation;
        readonly OrbiWalker player;
        float nextSpawn;
        float nextRecovery;
        int spawnIndex;

        public int Remaining => pending.Count + targets.Count;

        public RunWaveDirector(RunWaveSettings settings, OrbiWalker player)
        {
            this.settings = settings;
            this.player = player;
            scene = player.gameObject.scene;
            navigation = EnemyNavigation.For(scene);
            DelayRecovery();
        }

        public void BeginTutorial()
        {
            pending.Enqueue(settings.infantry);
            nextSpawn = Time.time;
            DelayRecovery();
        }

        public void BeginWave(WaveComposition wave)
        {
            int rounds = Mathf.Max(Mathf.Max(wave.infantry, wave.shooters), Mathf.Max(wave.guards, wave.snowmen));
            for (int index = 0; index < rounds; index++)
            {
                if (index < wave.infantry) pending.Enqueue(settings.infantry);
                if (index < wave.shooters) pending.Enqueue(settings.shooter);
                if (index < wave.guards) pending.Enqueue(settings.guard);
                if (index < wave.snowmen) pending.Enqueue(settings.snowman);
            }

            nextSpawn = Time.time;
            DelayRecovery();
        }

        public bool RemoveDefeated(EnemyBrain enemy)
        {
            if (!targets.Remove(enemy)) return false;
            DelayRecovery();
            return true;
        }

        public void Tick()
        {
            if (pending.Count > 0 && Time.time >= nextSpawn)
            {
                if (TryFindSpot(out Vector2 point))
                {
                    GameObject prefab = pending.Dequeue();
                    GameObject instance = Object.Instantiate(prefab, point, Quaternion.identity);
                    if (instance.gameObject.scene != scene)
                        SceneManager.MoveGameObjectToScene(instance, scene);

                    if (instance.TryGetComponent(out EnemyBrain enemy))
                    {
                        targets.Add(enemy);
                        ShowSpawn(point, enemy);
                    }

                    spawnIndex++;
                    nextSpawn = Time.time + Mathf.Max(0.15f, settings.spawnInterval);
                }
                else
                {
                    // Retry as Orbi moves and new in-bounds spawn points become available.
                    nextSpawn = Time.time + 0.3f;
                }
            }

            if (Time.time < nextRecovery) return;
            RepairRemainingTargets();
            DelayRecovery();
        }

        void RepairRemainingTargets()
        {
            obsolete.Clear();
            foreach (EnemyBrain enemy in targets)
            {
                if (enemy == null || enemy.Health.IsDead || !enemy.gameObject.activeInHierarchy)
                {
                    obsolete.Add(enemy);
                    continue;
                }

                // An enemy out of sight may still have a path to Orbi.
                if (enemy.Motor.IsWalkable(enemy.Position) && navigation.FindRoute(enemy.Position,
                    player.transform.position, enemy.Motor.WorldRadius, recoveryRoute)) continue;
                if (!TryFindSpot(out Vector2 point)) continue;

                enemy.GetComponent<Rigidbody2D>().position = point;
                enemy.transform.position = point;
                enemy.Motor.Stop();
                enemy.Motor.RefreshNavigation();
                ShowSpawn(point, enemy);
            }

            foreach (EnemyBrain enemy in obsolete) targets.Remove(enemy);
        }

        void DelayRecovery() => nextRecovery = Time.time + Mathf.Max(5f, settings.unreachableRecoveryAfter);

        bool TryFindSpot(out Vector2 point)
        {
            Vector2 origin = player.transform.position;
            if (origin.y < -11.5f && spawnIndex % 2 == 1)
            {
                for (int i = 0; i < ServiceYardSpawns.Length; i++)
                {
                    Vector2 candidate = ServiceYardSpawns[(spawnIndex + i) % ServiceYardSpawns.Length];
                    float distance = (candidate - origin).sqrMagnitude;
                    if (distance < 3.8f * 3.8f || distance > 8.5f * 8.5f || NearLivingEnemy(candidate) ||
                        !navigation.CanStand(candidate, SpawnFootprint) || !navigation.ClearSight(candidate, origin))
                        continue;

                    point = candidate;
                    return true;
                }
            }

            // Start toward the courtyard entrance, then rotate around Orbi.
            int startSector = (4 + spawnIndex * 5) % RingSectors;
            foreach (float radius in SpawnRadii)
                for (int i = 0; i < RingSectors; i++)
                {
                    int sector = (startSector + i) % RingSectors;
                    float angle = sector * Mathf.PI * 2f / RingSectors;
                    Vector2 candidate = origin + radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    if (!navigation.CanStand(candidate, SpawnFootprint) || !navigation.ClearSight(candidate, origin) ||
                        NearLivingEnemy(candidate))
                        continue;

                    point = candidate;
                    return true;
                }

            point = default;
            return false;
        }

        bool NearLivingEnemy(Vector2 point)
        {
            foreach (EnemyBrain enemy in targets)
                if (enemy != null && !enemy.Health.IsDead && (enemy.Position - point).sqrMagnitude < SpawnSeparationSquared)
                    return true;
            return false;
        }

        void ShowSpawn(Vector2 point, EnemyBrain enemy)
        {
            if (settings.spawnEffect != null)
                SnowballProjectile.SpawnEffect(settings.spawnEffect, point, 0.7f, 0.55f, enemy.Actor.artwork);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtAnimation;
using WinterCourtCombat;

namespace WinterCourtAudio
{
    sealed class WinterCourtAudioEvents : IDisposable
    {
        sealed class Gait
        {
            // Heel contacts in the 16-frame Walk sheets fall on frames 1 and 9.
            const float FirstContact = 0f;
            const float SecondContact = 0.5f;
            int sequence = -1;
            string action;
            float phase;

            public bool Step(DirectionalActor actor, bool moving)
            {
                string nextAction = moving ? actor.CurrentAction : null;
                float next = moving ? actor.NormalizedTime : 0f;
                bool sameCycle = nextAction != null && action == nextAction && sequence == actor.Sequence;
                bool enteringContact = nextAction != null && action == null && next < 0.125f;
                bool crossed = enteringContact ||
                    (sameCycle && (Crossed(phase, next, FirstContact) || Crossed(phase, next, SecondContact)));
                action = nextAction;
                sequence = actor.Sequence;
                phase = next;
                return crossed;
            }

            static bool Crossed(float from, float to, float contact) => to >= from
                ? from < contact && to >= contact
                : from < contact || to >= contact;
        }

        readonly GameAudio audio;
        readonly Dictionary<EnemyBrain, Gait> enemies = new Dictionary<EnemyBrain, Gait>();
        readonly List<EnemyBrain> removed = new List<EnemyBrain>();
        Gait playerGait = new Gait();
        DirectionalActor player;
        OrbiWalker walker;
        Camera camera;
        string playerAction;
        int playerSequence;
        float nextPlayerSearch;

        public WinterCourtAudioEvents(GameAudio audio) => this.audio = audio;

        public Vector2 ListenerPosition => player != null ? player.transform.position
            : camera != null ? camera.transform.position
            : Vector2.zero;

        public void Start()
        {
            SceneManager.activeSceneChanged += OnSceneChanged;
            CombatEvents.EnemySpawned += OnEnemySpawned;
            CombatEvents.EnemyCue += OnEnemyCue;
            CombatEvents.EnemyDamaged += OnEnemyDamaged;
            CombatEvents.EnemyKilled += OnEnemyKilled;
            CombatEvents.PlayerDamaged += OnPlayerDamaged;
            CombatEvents.PlayerDied += OnPlayerDied;
            CombatEvents.BossActivated += OnBossActivated;
            CombatEvents.BossDefeated += OnBossDefeated;
            SnowballProjectile.AnyLaunched += OnProjectileLaunched;
            SnowballProjectile.AnyImpacted += OnProjectileImpacted;
            EnterScene(SceneManager.GetActiveScene());
        }

        public void Dispose()
        {
            BindPlayer(null);
            SceneManager.activeSceneChanged -= OnSceneChanged;
            CombatEvents.EnemySpawned -= OnEnemySpawned;
            CombatEvents.EnemyCue -= OnEnemyCue;
            CombatEvents.EnemyDamaged -= OnEnemyDamaged;
            CombatEvents.EnemyKilled -= OnEnemyKilled;
            CombatEvents.PlayerDamaged -= OnPlayerDamaged;
            CombatEvents.PlayerDied -= OnPlayerDied;
            CombatEvents.BossActivated -= OnBossActivated;
            CombatEvents.BossDefeated -= OnBossDefeated;
            SnowballProjectile.AnyLaunched -= OnProjectileLaunched;
            SnowballProjectile.AnyImpacted -= OnProjectileImpacted;
        }

        void OnSceneChanged(Scene previous, Scene next) => EnterScene(next);

        void EnterScene(Scene scene)
        {
            audio.ClearSceneEffects();
            BindPlayer(null);
            camera = Camera.main;
            enemies.Clear();
            foreach (var enemy in UnityEngine.Object.FindObjectsByType<EnemyBrain>())
                if (enemy.gameObject.scene == scene)
                    OnEnemySpawned(enemy);
            FindPlayer();
            // The active scene can change before Orbi spawns.
            nextPlayerSearch = Time.unscaledTime;

            bool combat = scene.name == "WinterCourt" || scene.name == "FrozenMine" ||
                scene.name == "WinterCarousel" || scene.name == "SnowGlobePlaza";
            bool menu = scene.name == "MainMenu" || scene.name == "Menu";
            audio.SetMusic(combat ? "music_combat_loop" : menu ? "music_main_menu_loop" : null);
            audio.SetAmbient(0, combat ? "ambient_winter_wind_loop" : null);
            audio.SetAmbient(1, scene.name == "FrozenMine" ? "ambient_industrial_hum_loop" : null);
        }

        void FindPlayer()
        {
            Scene scene = SceneManager.GetActiveScene();
            foreach (var walker in UnityEngine.Object.FindObjectsByType<OrbiWalker>())
            {
                if (walker.gameObject.scene != scene) continue;
                var actor = walker.GetComponentInChildren<DirectionalActor>();
                if (actor == null) continue;
                BindPlayer(actor, walker);
                break;
            }
        }

        void BindPlayer(DirectionalActor next, OrbiWalker nextWalker = null)
        {
            if (player != null)
                player.ActionFinished -= OnPlayerActionFinished;
            player = next;
            walker = nextWalker;
            playerGait = new Gait();
            playerAction = null;
            playerSequence = -1;
            if (player != null)
                player.ActionFinished += OnPlayerActionFinished;
        }

        public void Tick()
        {
            if (player == null && Time.unscaledTime >= nextPlayerSearch)
            {
                nextPlayerSearch = Time.unscaledTime + 0.5f;
                camera = Camera.main;
                FindPlayer();
            }

            if (player != null && player.isActiveAndEnabled)
                TickPlayer();

            foreach (var pair in enemies)
            {
                EnemyBrain enemy = pair.Key;
                if (enemy == null)
                {
                    removed.Add(enemy);
                    continue;
                }
                TickEnemy(enemy, pair.Value);
            }
            foreach (EnemyBrain enemy in removed)
                enemies.Remove(enemy);
            removed.Clear();
        }

        void TickPlayer()
        {
            string action = player.CurrentAction;
            if (player.Sequence != playerSequence || playerAction != action)
            {
                if (player.Sequence != playerSequence)
                {
                    string cue = action switch
                    {
                        "Snowball_Prepare" or "Snowball_Walk_Prepare" => "orbi_snowball_prepare",
                        "Dash" => "orbi_dash",
                        "Freeze" => "orbi_freeze",
                        "Victory" => "orbi_victory",
                        _ => null
                    };
                    if (cue != null)
                        audio.Play(cue, player.transform.position);
                    if (playerAction == "Freeze" && action != "Death" && action != "Freeze")
                        audio.Play("orbi_unfreeze", player.transform.position);
                }

                playerSequence = player.Sequence;
                playerAction = action;
            }

            bool walking = action is "Walk" or "Run" or "Snowball_Walk" or "Snowball_Run" or "Snowball_Walk_Prepare" or "Snowball_Walk_Throw";
            if (playerGait.Step(player, walking))
                audio.Play(walker != null && walker.IsSprinting ? "orbi_sprint_step" : "orbi_footstep_snow", player.transform.position);
        }

        void OnPlayerActionFinished(string action)
        {
            if (action is "Snowball_Prepare" or "Snowball_Walk_Prepare")
                audio.Play("orbi_snowball_ready", player.transform.position);
        }

        void OnEnemySpawned(EnemyBrain enemy)
        {
            if (!enemies.ContainsKey(enemy))
                enemies.Add(enemy, new Gait());
        }

        void TickEnemy(EnemyBrain enemy, Gait gait)
        {
            bool moving = enemy.isActiveAndEnabled && !enemy.Health.IsDead && enemy.Motor.Velocity.sqrMagnitude > 0.005f;
            if (enemy is SnowmanBrain)
            {
                audio.SetLoop("enemy_wheel_movement_loop", enemy.transform, moving);
                return;
            }

            string action = enemy.Actor.CurrentAction;
            bool walking = moving && (action is "Walk" or "GuardWalk" or "AimWalk" or "MoveFire" or "MoveReload");
            if (!gait.Step(enemy.Actor, walking)) return;
            string cue = enemy is KingBrain ? "boss_footstep_heavy" :
                enemy is GuardBrain ? "enemy_footstep_heavy" : "enemy_footstep_light";
            audio.Play(cue, enemy.transform.position);
        }

        void OnEnemyCue(EnemyBrain enemy, string name)
        {
            string cue;
            if (enemy is KingBrain)
            {
                cue = name switch
                {
                    "punch_windup" or "slam_windup" or "ram_windup" => "boss_attack_windup",
                    "ranged_windup" or "fan_windup" or "ring_windup" or "barrage_windup" => "boss_ranged_charge",
                    "KingPunchImpact" => "boss_power_punch",
                    "KingGroundImpact" => "boss_ground_slam",
                    "KingShockwave" => "boss_shockwave",
                    "KingRangedRelease" or "KingFanRelease" or "KingRingRelease" or "KingBarrageRelease" => "boss_ranged_attack",
                    "KingRamStart" => "boss_footstep_heavy",
                    "KingRamEnd" => "boss_ground_slam",
                    "PhaseShift" => "boss_phase_transition",
                    "Death" => "boss_shutdown",
                    _ => null
                };
            }
            else
            {
                cue = name switch
                {
                    "Activate" => enemy is SnowmanBrain ? "snowman_activation" : "enemy_activation",
                    "PrepareAttack" => "enemy_attack_windup",
                    "Aim" => "enemy_attack_windup",
                    "SnowballPrepare" => "orbi_snowball_prepare",
                    "SnowballRelease" => "orbi_snowball_throw",
                    "block" => "enemy_block",
                    "damage" => enemy is GuardBrain or SnowmanBrain ? "enemy_heavy_attack" : "enemy_punch",
                    "reload_done" => "enemy_reload",
                    _ => null
                };
            }

            if (cue != null)
                audio.Play(cue, enemy.transform.position);
        }

        void OnEnemyDamaged(EnemyBrain enemy)
        {
            if (!enemy.Health.IsDead && enemy is not KingBrain)
                audio.Play("enemy_armor_hit", enemy.transform.position);
        }

        void OnEnemyKilled(EnemyBrain enemy)
        {
            if (enemy is SnowmanBrain)
                audio.SetLoop("enemy_wheel_movement_loop", enemy.transform, false);
            if (enemy is not KingBrain)
                audio.Play("enemy_destroyed", enemy.transform.position);
        }

        void OnPlayerDamaged(Health health)
        {
            if (!health.IsDead) audio.Play("orbi_damage", health.transform.position);
        }

        void OnPlayerDied(Health health)
        {
            audio.Play("orbi_shutdown", health.transform.position);
            audio.SetMusic("music_defeat");
        }

        void OnBossActivated(KingBrain boss)
        {
            audio.Play("boss_activation", boss.transform.position);
            if (player == null || player.GetComponentInParent<Health>() is not Health health || !health.IsDead)
                audio.SetMusic("music_boss_loop");
        }

        void OnBossDefeated(KingBrain boss)
        {
            if (player == null || player.GetComponentInParent<Health>() is not Health health || !health.IsDead)
                audio.SetMusic("music_victory");
        }

        void OnProjectileLaunched(SnowballProjectile projectile)
        {
            Transform owner = projectile.Owner;
            if (owner == null) return;
            if (owner.GetComponent<OrbiWalker>() != null)
                audio.Play(projectile.Charge >= 0.67f ? "snowball_power_throw" : "orbi_snowball_throw",
                    projectile.transform.position);
            else if (owner.GetComponent<ShooterBrain>() != null)
                audio.Play("enemy_snow_cannon_fire", projectile.transform.position);
        }

        void OnProjectileImpacted(SnowballProjectile projectile, Collider2D collider, Vector3 position)
        {
            Transform owner = projectile.Owner;
            if (owner == null || owner.GetComponent<OrbiWalker>() == null || collider == null) return;
            string cue = collider.GetComponentInParent<EnemyBrain>() != null
                ? "snowball_hit_metal" : "snowball_hit_wall";
            audio.Play(cue, position);
        }
    }
}

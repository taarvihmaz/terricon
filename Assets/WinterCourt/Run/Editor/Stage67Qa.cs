using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WinterCourtAnimation;
using WinterCourtAudio;
using WinterCourtCombat;
using Object = UnityEngine.Object;

namespace WinterCourtRun.Editor
{
    [InitializeOnLoad]
    public static partial class Stage67Qa
    {
        const string StateKey = "WinterCourt.Stage67Qa.";
        const string BestScoreKey = "WinterCourt.Run.BestScore";
        const string TutorialKey = "WinterCourt.Run.TutorialCompleted";
        const string LanguageKey = "WinterCourt.Language";
        const float FrameStep = 1f / 30f;
        const float FullRunLimit = 620f;
        static readonly string[] Ballistics =
        {
            "impact", "mobility", "armor", "charge_speed", "mass", "servo", "overdrive", "charge_power", "health", "repair",
            "velocity", "pierce", "compression", "split", "barrage", "fortress", "freeze", "electric", "magnet", "critical"
        };
        static readonly string[] Frost =
        {
            "freeze", "mobility", "impact", "armor", "stamina_capacity", "health", "servo", "repair", "duration",
            "ice_shard", "overdrive", "frost_field", "deep_freeze", "ice_burst", "absolute_zero", "fortress", "electric", "magnet"
        };
        static readonly string[] Survival =
        {
            "mobility", "armor", "health", "repair", "servo", "overdrive", "fortress", "impact"
        };
        static readonly string[] Minimal = { "mobility", "armor", "health", "repair" };
        const int MinimalPurchaseLimit = 5;
        static readonly string[] Mixed =
        {
            "impact", "freeze", "mobility", "electric", "mass", "armor", "duration", "magnet",
            "velocity", "health", "conductivity", "deep_freeze", "overdrive", "capacitor", "prototype"
        };
        // These points are inset from the FrozenMine scene's walkable edge.
        static readonly Vector2[] MineLoop =
        {
            new(5.3f, 1.85f), new(6.05f, -0.35f), new(7.2f, -2.9f), new(4.65f, -3.28f),
            new(1.58f, -4.7f), new(-1.16f, -4.62f), new(-3.6f, -3.22f), new(-6.8f, -2.95f),
            new(-8.0f, -0.72f), new(-7.6f, 1.72f), new(-4.45f, 2.54f), new(0.8f, 2.18f)
        };
        static readonly float[] SteeringAngles = { 0, 25, -25, 50, -50, 75, -75, 100, -100, 130, -130, 160, -160, 180 };
        static readonly List<RaycastHit2D> SweepHits = new(8);
        static readonly ContactFilter2D SolidFilter = new() { useTriggers = false };
        static readonly HashSet<string> Cues = new(StringComparer.Ordinal);

        [Serializable]
        sealed class Report
        {
            public string unity = Application.unityVersion;
            public string environment = Application.isBatchMode ? "Unity Editor batch" : "Unity Editor";
            public string method = "Production campaign and scripted Orbi control calls with uGUI pointer handlers. " +
                (qaCaptureStep == 0 ? "Normal real-time game delta. " : "Fixed 1/30 s game delta except during explicit FPS windows. ") +
                "Click-to-result wall time includes cinematic, scene load, workshop and pause. " +
                "No test currency or injected damage enters campaign trials. The chest-free routes call the production gate guard after approaching on foot.";
            public string hardware = $"{SystemInfo.deviceModel}; {SystemInfo.processorType}; {SystemInfo.processorCount} logical cores; {SystemInfo.systemMemorySize} MB RAM";
            public string graphics = $"{SystemInfo.graphicsDeviceName}; {SystemInfo.graphicsDeviceType}";
            public string operatingSystem = SystemInfo.operatingSystem;
            public int screenWidth = Screen.width;
            public int screenHeight = Screen.height;
            public int runtimeNodes;
            public int bestScore;
            public bool naturalLossVerified;
            public bool syntheticLossVerified;
            public int upgradesVerified;
            public List<PurchaseCheck> purchases = new();
            public List<CutsceneCheck> cutscenes = new();
            public List<PerformanceCheck> performance = new();
            public bool restartVerified;
            public List<string> passed = new();
            public List<string> warnings = new();
            public List<string> errors = new();
            public List<string> editorDiagnostics = new();
            public List<string> observedCues = new();
            public List<Trial> trials = new();
        }

        [Serializable]
        sealed class Trial
        {
            public string loadout;
            public string outcome;
            public float gameplaySeconds;
            public float bossSeconds;
            public float storySeconds;
            public float totalRunSeconds;
            public float editorWallSeconds;
            public double clickToResultSeconds = -1;
            public string runEntry;
            public float firstPurchaseSeconds = -1;
            public int kills;
            public int openedChests;
            public int purchased;
            public int currency;
            public int collectedCurrency;
            public int score;
            public int shots;
            public int aimedShots;
            public int movingShots;
            public int visibleShots;
            public int solidImpacts;
            public int enemyImpacts;
            public int playerDamageEvents;
            public int maxLiveWaveFourEnemies;
            public List<int> wavesEntered = new();
            public List<int> chestRarities = new();
            public int acquired;
            public int seed;
            public int observedDirections;
            public int simulatedFrames;
            public float editorLoopFps;
            public float editorLoopP95FrameMilliseconds;
            public float finalPlayerHealth;
            public float finalBossHealth;
            public float bossEntryHealth;
            public float baseSnowballDamage;
            public float finalSnowballDamage;
            public float baseSpeed;
            public float finalSpeed;
            public float baseMaxHealth;
            public float finalMaxHealth;
            public bool enteredBossScene;
            public int bossPhase;
            public int reinforcementsSpawned;
            public int reinforcementTargetFrames;
            public int bossPunches;
            public int bossGroundSlams;
            public int bossRangedShots;
            public int bossFanVolleys;
            public int bossRingVolleys;
            public int bossRams;
            public int bossSnowBarrages;
            public bool tutorialCompleted;
            public bool pauseVerified;
            public bool clickedSkillPurchase;
            public List<string> boughtNodes = new();
            public string lastAction;
        }

        sealed class Pilot : IDisposable
        {
            readonly Trial trial;
            readonly HashSet<Direction8> directions = new();
            readonly List<(SnowballProjectile Projectile, float Speed)> threats = new(12);
            OrbiSnowballThrower thrower;
            Health health;
            float nextEnemySearch;
            EnemyBrain[] enemies = Array.Empty<EnemyBrain>();
            KingBrain king;
            KingAttacks kingAttacks;
            LineRenderer kingTelegraph;
            Vector2 lastKingLane;
            Vector2 lastKingLaneOrigin;
            bool hadKingTelegraph;
            float slamActiveUntil;
            Vector2 lastSlamOrigin;
            int mineWaypoint = -1;
            Rigidbody2D body;
            Vector2? aimTarget;
            public int LiveEnemies { get; private set; }
            float lastWaypointChange;

            public OrbiWalker Player { get; private set; }
            public OrbiAnimationDriver Driver { get; private set; }
            public Vector2 Position => Player.transform.position;
            public Health Health => health;

            public Pilot(Trial trial)
            {
                this.trial = trial;
                SnowballProjectile.AnyLaunched += OnAnyLaunch;
                SnowballProjectile.AnyImpacted += OnImpact;
            }

            public void Bind(OrbiWalker player)
            {
                if (Player == player) return;
                Unsubscribe();
                Player = player;
                body = Player.GetComponent<Rigidbody2D>();
                Player.KeyboardMouseInput = false;
                Driver = Player.GetComponentInChildren<OrbiAnimationDriver>();
                thrower = Player.GetComponent<OrbiSnowballThrower>();
                health = Player.GetComponent<Health>();
                Require(Driver != null && thrower != null && health != null, "Orbi misses the production combat components.");
                thrower.ProjectileSpawned += OnShot;
                health.Damaged += OnDamage;
                nextEnemySearch = 0;
                enemies = Array.Empty<EnemyBrain>();
            }

            public void Sample(bool before)
            {
                float damage = thrower != null && thrower.settings != null ? thrower.settings.damage : 0;
                if (before)
                {
                    trial.baseSnowballDamage = damage;
                    trial.baseSpeed = Player.speed;
                    trial.baseMaxHealth = health.MaxHealth;
                }
                else
                {
                    trial.finalSnowballDamage = damage;
                    trial.finalSpeed = Player.speed;
                    trial.finalMaxHealth = health.MaxHealth;
                    trial.finalPlayerHealth = health.CurrentHealth;
                }
            }

            public void RecordDirection() => directions.Add(Driver.actor.Facing);
            public int SeenDirections => directions.Count;

            public EnemyBrain NearestEnemy(EnemyBrain ignored = null)
            {
                if (Time.time >= nextEnemySearch)
                {
                    enemies = Object.FindObjectsByType<EnemyBrain>();
                    nextEnemySearch = Time.time + 0.15f;
                    LiveEnemies = enemies.Count(enemy => IsLiveEnemy(enemy));
                }

                EnemyBrain nearest = null;
                float best = float.PositiveInfinity;
                foreach (EnemyBrain enemy in enemies)
                {
                    if (enemy == ignored || !IsLiveEnemy(enemy)) continue;
                    float distance = (enemy.Position - Position).sqrMagnitude;
                    if (distance >= best) continue;
                    nearest = enemy;
                    best = distance;
                }
                return nearest;
            }

            bool IsLiveEnemy(EnemyBrain enemy) => enemy != null && enemy.Health != null && !enemy.Health.IsDead &&
                enemy.isActiveAndEnabled && enemy.gameObject.scene == Player.gameObject.scene;

            public bool TryInteract(EnemyBrain target = null, RunSession gate = null)
            {
                if (Driver.HasSnowball)
                {
                    // Replay the held throw so chest and gate interactions use the normal input gate.
                    
                    Vector2 point = target != null ? AimPoint(target) : Position + Vector2.up * 3;
                    Driver.SetAim(point - Position, worldTarget: point);
                    Driver.RequestThrow();
                    return false;
                }
                if (!Driver.CanInteract)
                    return false;
                if (gate != null)
                    return gate.TryGate();
                OrbiInteraction interaction = Player.GetComponent<OrbiInteraction>();
                return interaction != null && interaction.TryInteract();
            }


            public bool MoveTo(Vector2 point, float tolerance)
            {
                Vector2 offset = point - Position;
                if (offset.sqrMagnitude <= tolerance * tolerance)
                {
                    Player.SetMovement(Vector2.zero);
                    return true;
                }
                MoveSafe(offset.normalized);
                return false;
            }

            public void MoveSafe(Vector2 direction, bool fighting = false)
            {
                if (direction.sqrMagnitude < 0.001f)
                {
                    Player.SetMovement(Vector2.zero);
                    return;
                }
                var circle = Player.GetComponent<CircleCollider2D>();
                Vector2 center = circle ? (Vector2)circle.transform.TransformPoint(circle.offset) : Position;
                float radius = circle ? Mathf.Min(circle.bounds.extents.x, circle.bounds.extents.y) * 0.92f : 0.27f;
                Vector2 unit = DodgeFire(direction).normalized;
                Vector2 selected = unit;
                float selectedScore = float.NegativeInfinity;
                foreach (float angle in SteeringAngles)
                {
                    Vector2 heading = Quaternion.Euler(0, 0, angle) * unit;
                    float lookAhead = king != null ? 0.56f : fighting ? 0.42f : 0.14f;
                    int hits = Physics2D.CircleCast(center, radius, heading, SolidFilter, SweepHits,
                        Mathf.Max(0.26f, Player.speed * lookAhead));
                    bool blocked = false;
                    for (int i = 0; i < hits; i++)
                    {
                        Collider2D obstacle = SweepHits[i].collider;
                        if (!obstacle || (circle && obstacle.attachedRigidbody == circle.attachedRigidbody) ||
                            (obstacle.attachedRigidbody && obstacle.attachedRigidbody.bodyType != RigidbodyType2D.Static))
                            continue;
                        if (SweepHits[i].distance < 0.001f &&
                            Vector2.Dot(center - obstacle.ClosestPoint(center), heading) > 0.001f)
                            continue;
                        blocked = true;
                        break;
                    }
                    if (blocked) continue;
                    if (!fighting)
                    {
                        Player.SetMovement(heading);
                        return;
                    }

                    Vector2 projected = Position + heading * Mathf.Max(0.75f, Player.speed * 0.65f);
                    float score = Vector2.Dot(unit, heading) * 1.35f - ProjectileDanger(heading);
                    foreach (EnemyBrain enemy in enemies)
                    {
                        if (enemy == null || enemy.Health == null || enemy.Health.IsDead ||
                            !enemy.isActiveAndEnabled || enemy.gameObject.scene != Player.gameObject.scene)
                            continue;
                        float distance = Vector2.Distance(Position, enemy.Position);
                        float range = enemy is KingBrain ? 5.05f : king != null ? 3.6f : 2.9f;
                        if (distance > range + 2f) continue;
                        Vector2 predicted = king != null ? enemy.Position + enemy.Motor.Velocity * 0.36f : enemy.Position;
                        float future = Vector2.Distance(projected, predicted);
                        score -= Mathf.Pow(Mathf.Max(0f, range - future), 2f) * (enemy is KingBrain ? 2f : 3.4f);
                    }
                    Vector2 interior = new(0f, -0.7f);
                    float outward = Vector2.Distance(projected, interior);
                    score -= Mathf.Max(0f, outward - (king != null ? 5.5f : 4.3f)) * 0.65f;
                    if (king == null && outward > 8f)
                        score -= Mathf.Pow(outward - 8f, 2f) * 0.38f;
                    score -= KingTelegraphDanger(projected);
                    if (score > selectedScore)
                    {
                        selectedScore = score;
                        selected = heading;
                    }
                }
                Player.SetMovement(selected);
            }

            Vector2 DodgeFire(Vector2 motion)
            {
                Vector2 target = Position + Vector2.up * 0.31f;
                for (int i = threats.Count - 1; i >= 0; i--)
                {
                    SnowballProjectile projectile = threats[i].Projectile;
                    if (projectile == null)
                    {
                        threats.RemoveAt(i);
                        continue;
                    }
                    Vector2 heading = projectile.Direction;
                    Vector2 offset = target - (Vector2)projectile.transform.position;
                    float ahead = Vector2.Dot(offset, heading);
                    if (ahead < 0 || ahead > 2.6f) continue;
                    Vector2 side = new(-heading.y, heading.x);
                    float lateral = Vector2.Dot(offset, side);
                    if (Mathf.Abs(lateral) > 0.72f) continue;
                    float sign = Mathf.Abs(lateral) > 0.1f ? Mathf.Sign(lateral) :
                        Vector2.Dot(motion, side) < 0 ? -1f : 1f;
                    return motion * 0.6f + side * (sign * 1.3f);
                }
                return motion;
            }

            float ProjectileDanger(Vector2 path)
            {
                Vector2 ourVelocity = path * Player.speed;
                Vector2 bodyCenter = Position + Vector2.up * 0.26f;
                float penalty = 0f;
                foreach (var threat in threats)
                {
                    if (threat.Projectile == null) continue;
                    Vector2 offset = bodyCenter - (Vector2)threat.Projectile.transform.position;
                    if (offset.sqrMagnitude > 6f * 6f) continue;
                    Vector2 relative = ourVelocity - threat.Projectile.Direction * threat.Speed;
                    float impact = relative.sqrMagnitude > 0.1f
                        ? Mathf.Clamp(-Vector2.Dot(offset, relative) / relative.sqrMagnitude, 0f, 0.55f) : 0f;
                    float gap = (offset + relative * impact).magnitude;
                    float risk = Mathf.Max(0f, 0.85f - gap);
                    penalty += risk * risk * 18f;
                }
                return penalty;
            }

            float KingTelegraphDanger(Vector2 projected)
            {
                if (king == null || kingAttacks == null) return 0f;
                if (Time.time < slamActiveUntil)
                    return Mathf.Pow(Mathf.Max(0f, king.BossSettings.slamRadius + 0.45f -
                        Vector2.Distance(projected, lastSlamOrigin)), 2f) * 15f;
                if (!kingAttacks.HasTelegraph) return 0f;
                Vector2 offset = projected - king.Position;
                switch (king.CurrentAttack)
                {
                    case KingAttack.GroundSlam:
                        return Mathf.Pow(Mathf.Max(0f, king.BossSettings.slamRadius + 0.35f - offset.magnitude), 2f) * 7f;
                    case KingAttack.Punch:
                        float angle = Vector2.Angle(king.Forward, offset);
                        return angle < king.BossSettings.punchHalfAngle + 10f
                            ? Mathf.Pow(Mathf.Max(0f, king.BossSettings.punchRange + 0.35f - offset.magnitude), 2f) * 8f : 0f;
                    case KingAttack.RangedShot:
                        var perpendicular = new Vector2(-lastKingLane.y, lastKingLane.x);
                        Vector2 fromMuzzle = projected + Vector2.up * 0.31f - lastKingLaneOrigin;
                        float lateral = Mathf.Abs(Vector2.Dot(fromMuzzle, perpendicular));
                        return Vector2.Dot(lastKingLane, fromMuzzle) > 0f
                            ? Mathf.Pow(Mathf.Max(0f, 1.1f - lateral), 2f) * 12f : 0f;
                    default:
                        return 0f;
                }
            }

            public EnemyBrain PreferRanged(EnemyBrain nearest)
            {
                if (nearest == null || Vector2.Distance(nearest.Position, Position) < 2.7f)
                    return nearest;
                float best = 9f * 9f;
                EnemyBrain focus = nearest;
                foreach (EnemyBrain enemy in enemies)
                {
                    if (enemy is not ShooterBrain || enemy.Health == null || enemy.Health.IsDead ||
                        !enemy.isActiveAndEnabled || enemy.gameObject.scene != Player.gameObject.scene)
                        continue;
                    float distance = (enemy.Position - Position).sqrMagnitude;
                    if (distance >= best) continue;
                    best = distance;
                    focus = enemy;
                }
                return focus;
            }

            public void Attack(EnemyBrain enemy, bool boss)
            {
                Vector2 outward = Position - enemy.Position;
                float distance = outward.magnitude;
                Vector2 radial = distance > 0.01f ? outward / distance : Vector2.right;
                if (enemy is SnowmanBrain && enemy.State == EnemyState.Hidden && distance > 2.5f)
                {
                    MoveSafe(-radial);
                    ThrowAt(AimPoint(enemy));
                    return;
                }

                float preferred = boss ? 6f : enemy is ShooterBrain ? 3.8f : 4.2f;
                Vector2 tangent = new(-radial.y, radial.x);
                Vector2 motion = boss
                    ? tangent + radial * Mathf.Clamp((preferred - distance) * 0.8f, -1f, 1f)
                    : tangent * 0.59f + radial * Mathf.Clamp((preferred - distance) * 0.94f, -1.25f, 2.25f);
                MoveSafe(motion, fighting: true);
                if (distance < 9.8f)
                {
                    float projectileSpeed = thrower.settings != null ? thrower.settings.flightSpeed : 12f;
                    float travel = Mathf.Clamp(distance / Mathf.Max(1f, projectileSpeed), 0f, 0.48f);
                    ThrowAt(AimPoint(enemy) + (boss ? Vector2.zero : enemy.Motor.Velocity * travel));
                }
            }

            public string FightKing(KingBrain boss)
            {
                if (king != boss)
                {
                    king = boss;
                    kingAttacks = boss.GetComponent<KingAttacks>();
                    if (kingAttacks != null) kingAttacks.AttackResolved += OnKingAttack;
                }
                trial.bossPhase = boss.Phase;
                trial.reinforcementsSpawned = boss.TotalReinforcements;
                bool telegraph = kingAttacks != null && kingAttacks.HasTelegraph;
                if (telegraph && !hadKingTelegraph && boss.CurrentAttack == KingAttack.RangedShot)
                    ReadKingLane(boss);
                hadKingTelegraph = telegraph;

                if (trial.loadout == "survival" && trial.bossPunches == 0 && boss.Phase == 1 &&
                    trial.bossSeconds < 18f)
                {
                    Vector2 offset = boss.Position - Position;
                    bool evadePunch = telegraph && boss.CurrentAttack == KingAttack.Punch;
                    if (evadePunch || offset.magnitude > boss.BossSettings.punchRange * 0.86f)
                        MoveSafe(evadePunch ? -offset : offset);
                    else
                        Player.SetMovement(Vector2.zero);
                    return evadePunch ? "Retreat from the King's punch" : "Approach the King to exercise the close-range attack";
                }

                if (boss.Phase < 2 && trial.loadout is not ("minimal" or "frost"))
                {
                    Attack(boss, boss: true);
                    return "Read King warnings, orbit and throw";
                }

                RetreatAlongMine();
                EnemyBrain reinforcement = boss.LivingReinforcements > 0 ? NearestEnemy(boss) : null;
                float damage = thrower.settings != null ? thrower.settings.damage : 20f;
                float supportDistance = reinforcement != null ? Vector2.Distance(Position, reinforcement.Position) : float.PositiveInfinity;
                float supportPriorityRange = trial.loadout == "minimal" ? 2.9f : 5.8f;
                if (supportDistance > supportPriorityRange ||
                    (boss.Health.CurrentHealth <= 2f * damage && supportDistance > 2.4f))
                {
                    if (Vector2.Distance(Position, boss.Position) < 10.6f)
                        ThrowAt(AimPoint(boss));
                    return "Follow the mine interior loop and throw at King";
                }

                trial.reinforcementTargetFrames++;
                float projectileSpeed = thrower.settings != null ? thrower.settings.flightSpeed : 12f;
                float travel = Mathf.Clamp(supportDistance / Mathf.Max(1f, projectileSpeed), 0f, 0.48f);
                ThrowAt(AimPoint(reinforcement) + reinforcement.Motor.Velocity * travel);
                return "Lure summoned infantry around the mine and clear them while retreating";
            }

            void ReadKingLane(KingBrain boss)
            {
                if (kingTelegraph == null)
                {
                    Transform warning = boss.transform.Find("King Attack Warning");
                    kingTelegraph = warning != null ? warning.GetComponent<LineRenderer>() : null;
                }

                // The shot lane starts at the cannon muzzle.
                if (kingTelegraph != null && kingTelegraph.positionCount == 4)
                {
                    lastKingLaneOrigin = (kingTelegraph.GetPosition(0) + kingTelegraph.GetPosition(1)) * 0.5f;
                    Vector2 end = (kingTelegraph.GetPosition(2) + kingTelegraph.GetPosition(3)) * 0.5f;
                    lastKingLane = (end - lastKingLaneOrigin).normalized;
                }
                else
                {
                    lastKingLaneOrigin = boss.Position;
                    lastKingLane = (Position - boss.Position).normalized;
                }
            }

            void RetreatAlongMine()
            {
                if (mineWaypoint < 0)
                {
                    int closest = 0;
                    for (int i = 1; i < MineLoop.Length; i++)
                        if ((Position - MineLoop[i]).sqrMagnitude < (Position - MineLoop[closest]).sqrMagnitude)
                            closest = i;
                    mineWaypoint = (closest + 1) % MineLoop.Length;
                    lastWaypointChange = Time.time;
                }
                else if ((Position - MineLoop[mineWaypoint]).sqrMagnitude < 0.8f * 0.8f || Time.time - lastWaypointChange > 3.3f)
                {
                    mineWaypoint = (mineWaypoint + 1) % MineLoop.Length;
                    lastWaypointChange = Time.time;
                }
                MoveSafe((MineLoop[mineWaypoint] - Position).normalized, fighting: true);
            }

            void OnKingAttack(KingAttack attack)
            {
                switch (attack)
                {
                    case KingAttack.Punch: trial.bossPunches++; break;
                    case KingAttack.GroundSlam:
                        trial.bossGroundSlams++;
                        lastSlamOrigin = king.Position;
                        slamActiveUntil = Time.time + king.BossSettings.slamRadius / king.BossSettings.slamGrowthSpeed;
                        break;
                    case KingAttack.RangedShot: trial.bossRangedShots++; break;
                    case KingAttack.FanVolley: trial.bossFanVolleys++; break;
                    case KingAttack.RingVolley: trial.bossRingVolleys++; break;
                    case KingAttack.Ram: trial.bossRams++; break;
                    case KingAttack.SnowBarrage: trial.bossSnowBarrages++; break;
                }
            }

            static Vector2 AimPoint(EnemyBrain enemy)
            {
                BoxCollider2D hitbox = enemy.GetComponentInChildren<BoxCollider2D>();
                return hitbox != null && hitbox.enabled ? hitbox.bounds.center : enemy.Position + Vector2.up * 0.32f;
            }

            public void ThrowAt(Vector2 target)
            {
                Vector2 aim = target - Position;
                aimTarget = target;
                Player.SetAim(aim);
                if (Driver.CanInteract && !Driver.HasSnowball)
                    Driver.BeginPrepare();
                if (Driver.HasSnowball && (Driver.Charge01 >= .72f || aim.sqrMagnitude < 2.1f * 2.1f))
                {
                    Driver.SetAim(aim, worldTarget: target);
                    Driver.RequestThrow();
                }
            }

            void OnAnyLaunch(SnowballProjectile projectile)
            {
                if (Player != null && projectile != null && projectile.Owner != Player.transform &&
                    projectile.gameObject.scene == Player.gameObject.scene)
                {
                    var shooter = projectile.Owner != null ? projectile.Owner.GetComponent<ShooterBrain>() : null;
                    float speed = shooter != null && shooter.projectileSettings != null
                        ? shooter.projectileSettings.flightSpeed : 10f;
                    threats.Add((projectile, speed));
                }
            }

            void OnShot(SnowballProjectile projectile)
            {
                trial.shots++;
                if (body != null && body.linearVelocity.sqrMagnitude > 0.01f)
                    trial.movingShots++;
                var renderer = projectile.Renderer;
                if (renderer != null && renderer.enabled && renderer.sprite != null && renderer.color.a > 0 &&
                    renderer.bounds.size.x > 0.01f)
                    trial.visibleShots++;
                if (aimTarget is Vector2 target &&
                    Vector2.Dot((target - (Vector2)projectile.transform.position).normalized, projectile.Direction) > 0.85f)
                    trial.aimedShots++;
            }

            void OnImpact(SnowballProjectile projectile, Collider2D impact, Vector3 position)
            {
                if (Player == null || projectile == null || projectile.Owner != Player.transform || impact == null)
                    return;
                if (impact.GetComponentInParent<EnemyBrain>() != null)
                    trial.enemyImpacts++;
                else if (!impact.isTrigger)
                    trial.solidImpacts++;
            }

            void OnDamage(Health _) => trial.playerDamageEvents++;

            void Unsubscribe()
            {
                if (thrower != null) thrower.ProjectileSpawned -= OnShot;
                if (health != null) health.Damaged -= OnDamage;
            }

            public void Dispose()
            {
                SnowballProjectile.AnyLaunched -= OnAnyLaunch;
                SnowballProjectile.AnyImpacted -= OnImpact;
                if (kingAttacks != null) kingAttacks.AttackResolved -= OnKingAttack;
                threats.Clear();
                Unsubscribe();
                if (Player != null)
                {
                    Player.SetMovement(Vector2.zero);
                    Player.KeyboardMouseInput = true;
                }
            }
        }

        static Report report;
        static IEnumerator<object> steps;
        static GameAudio observedAudio;
        static double deadline;
        static int lastFrame;
        static float previousCapture;
        static float previousScale;
        static bool previousBackground;
        static bool preserveBest;
        static bool preserveTutorial;
        static int previousBest;
        static int previousTutorial;
        static bool preserveLanguage;
        static string previousLanguage;
        static UnityEngine.Random.State previousRandom;
        static float qaCaptureStep;
        static double runRequestedAt;
        static string currentRunEntry;

        static Stage67Qa() => EditorApplication.playModeStateChanged += PlayModeChanged;

        [MenuItem("WinterCourt/Testing/Verify campaign and all upgrades")]
        public static void Run() => Start(smoke: false);

        public static void RunBatch() => StartWhenEditorReady(smoke: false);

        [MenuItem("WinterCourt/Testing/Verify tutorial, workshop and restart")]
        public static void RunSmoke() => Start(smoke: true);

        public static void RunSmokeBatch() => StartWhenEditorReady(smoke: true);

        static void StartWhenEditorReady(bool smoke)
        {
            if (Application.isBatchMode)
            {
                Start(smoke);
                return;
            }

            // Let asset indexing finish before reloading into Play Mode.
            double readyAt = EditorApplication.timeSinceStartup + 2;
            EditorApplication.update += WaitForStartup;

            void WaitForStartup()
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                    EditorApplication.timeSinceStartup < readyAt)
                    return;
                EditorApplication.update -= WaitForStartup;
                Start(smoke);
            }
        }

        static void Start(bool smoke)
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play Mode before starting WinterCourt verification.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string menuPath = EditorBuildSettings.scenes.FirstOrDefault(item => item.enabled &&
                string.Equals(Path.GetFileNameWithoutExtension(item.path), "MainMenu", StringComparison.Ordinal))?.path;
            Require(!string.IsNullOrEmpty(menuPath), "MainMenu is not enabled in build settings.");
            var menu = AssetDatabase.LoadAssetAtPath<SceneAsset>(menuPath);
            Require(menu != null, $"Cannot open the production MainMenu at {menuPath}.");
            SessionState.SetString(StateKey + "previousScene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetBool(StateKey + "active", true);
            SessionState.SetBool(StateKey + "smoke", smoke);
            SessionState.SetBool(StateKey + "passed", false);
            EditorSceneManager.playModeStartScene = menu;
            EditorApplication.isPlaying = true;
        }

        static void PlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(StateKey + "active", false)) return;
            switch (state)
            {
                case PlayModeStateChange.EnteredPlayMode:
                    qaCaptureStep = Environment.GetEnvironmentVariable("WINTERCOURT_QA_REALTIME") == "1" ? 0 : FrameStep;
                    report = new Report();
                    Cues.Clear();
                    lastFrame = Time.frameCount;
                    deadline = EditorApplication.timeSinceStartup + 1500;
                    previousCapture = Time.captureDeltaTime;
                    previousScale = Time.timeScale;
                    previousBackground = Application.runInBackground;
                    previousBest = PlayerPrefs.GetInt(BestScoreKey, 0);
                    preserveBest = PlayerPrefs.HasKey(BestScoreKey);
                    previousTutorial = PlayerPrefs.GetInt(TutorialKey, 0);
                    preserveTutorial = PlayerPrefs.HasKey(TutorialKey);
                    preserveLanguage = PlayerPrefs.HasKey(LanguageKey);
                    previousLanguage = RunText.Language;
                    previousRandom = UnityEngine.Random.state;
                    Time.captureDeltaTime = qaCaptureStep;
                    Time.timeScale = 1;
                    Application.runInBackground = true;
                    Application.logMessageReceived += RecordLog;
                    steps = Verify(SessionState.GetBool(StateKey + "smoke", false)).GetEnumerator();
                    EditorApplication.update += Tick;
                    break;
                case PlayModeStateChange.ExitingPlayMode:
                    if (steps != null) Finish("Play Mode stopped before verification completed.");
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    string previous = SessionState.GetString(StateKey + "previousScene", "");
                    EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous)
                        ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
                    bool passed = SessionState.GetBool(StateKey + "passed", false);
                    SessionState.EraseString(StateKey + "previousScene");
                    SessionState.EraseBool(StateKey + "active");
                    SessionState.EraseBool(StateKey + "smoke");
                    SessionState.EraseBool(StateKey + "passed");
                    if (Application.isBatchMode || Environment.GetEnvironmentVariable("WINTERCOURT_QA_EXIT") == "1")
                        EditorApplication.Exit(passed ? 0 : 1);
                    break;
            }
        }

        static void Tick()
        {
            string failure = null;
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "WinterCourt QA exceeded 25 real minutes.");
                if (lastFrame == Time.frameCount)
                {
                    EditorApplication.QueuePlayerLoopUpdate();
                    return;
                }
                lastFrame = Time.frameCount;
                if (steps.MoveNext()) return;
            }
            catch (Exception exception) { failure = exception.ToString(); }
            Finish(failure);
            EditorApplication.isPlaying = false;
        }

        static void Finish(string failure)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= RecordLog;
            steps?.Dispose();
            steps = null;
            Time.captureDeltaTime = previousCapture;
            Time.timeScale = previousScale;
            Application.runInBackground = previousBackground;
            if (observedAudio != null)
                observedAudio.CuePlayed -= RecordCue;
            observedAudio = null;
            if (preserveBest) PlayerPrefs.SetInt(BestScoreKey, previousBest);
            else PlayerPrefs.DeleteKey(BestScoreKey);
            if (preserveTutorial) PlayerPrefs.SetInt(TutorialKey, previousTutorial);
            else PlayerPrefs.DeleteKey(TutorialKey);
            RunText.SetLanguage(previousLanguage);
            if (!preserveLanguage) PlayerPrefs.DeleteKey(LanguageKey);
            UnityEngine.Random.state = previousRandom;
            PlayerPrefs.Save();
            if (failure != null) report.errors.Add(failure);
            report.observedCues = Cues.OrderBy(x => x, StringComparer.Ordinal).ToList();
            bool passed = report.errors.Count == 0;
            SessionState.SetBool(StateKey + "passed", passed);
            string path = WriteReport();
            if (passed) Debug.Log($"WinterCourt verification passed {report.passed.Count} checks. {path}");
            else Debug.LogError($"WinterCourt verification found {report.errors.Count} errors. {path}\n{string.Join("\n", report.errors)}");
        }

        static void RecordLog(string message, string stack, LogType type)
        {
            if (type == LogType.Warning && !report.warnings.Contains(message)) report.warnings.Add(message);
            if (type is LogType.Error or LogType.Exception or LogType.Assert)
            {
                string entry = message + "\n" + stack;
                if (stack?.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup", StringComparison.Ordinal) == true)
                    report.editorDiagnostics.Add(entry);
                else
                    report.errors.Add(entry);
            }
        }

        static void RecordCue(string cue, AudioBus _) => Cues.Add(cue);

        static IEnumerable<object> Verify(bool smoke)
        {
            foreach (object frame in Until(() => SceneManager.GetActiveScene().name == "MainMenu" &&
                RunSession.Instance != null && ActiveButton("menu.play") != null, "Production main menu and Play button did not start."))
                yield return frame;

            RunSession session = RunSession.Instance;
            observedAudio = GameAudio.Instance;
            Require(observedAudio != null, "The production GameAudio singleton is missing.");
            observedAudio.CuePlayed += RecordCue;
            foreach (object frame in VerifySettings()) yield return frame;
            if (Capture("01-main-menu.png")) yield return null;
            report.screenWidth = Screen.width;
            report.screenHeight = Screen.height;
            report.runtimeNodes = session.Upgrades.Nodes.Count;
            Require(report.runtimeNodes is >= 37 and <= 41 && session.TotalWaves == 4, "Expected the shipping workshop and four waves.");
            PlayerPrefs.DeleteKey(BestScoreKey);
            if (smoke)
            {
                foreach (object frame in VerifyStage9Setup(session)) yield return frame;
                foreach (object frame in VerifyStage9KingMoves()) yield return frame;
            }

            var routes = new[]
            {
                (Name: "ballistics", Order: Ballistics, Seed: 3671),
                (Name: "unupgraded", Order: Array.Empty<string>(), Seed: 3672),
                (Name: "frost", Order: Frost, Seed: 3673),
                (Name: "survival", Order: Survival, Seed: 3674),
                (Name: "mixed", Order: Mixed, Seed: 3675)
            };
            string filter = Environment.GetEnvironmentVariable("WINTERCOURT_QA_RECIPE");
            if (smoke) routes = routes.Take(1).ToArray();
            else if (filter == "minimal") routes = new[] { (Name: "minimal", Order: Minimal, Seed: 3678) };
            else if (filter == "final") routes = new[] { routes[0], routes[2] };
            else if (filter == "challenge") routes = new[] { (Name: "minimal", Order: Minimal, Seed: 3678), routes[2] };
            else if (!string.IsNullOrEmpty(filter))
            {
                routes = routes.Where(route => route.Name == filter).ToArray();
                Require(routes.Length == 1, $"Unknown QA recipe '{filter}'.");
            }

            bool tutorial = routes[0].Name == "ballistics";
            if (!tutorial) Press("menu.skip_tutorial");
            UnityEngine.Random.InitState(routes[0].Seed);
            StartTimedRun("menu.play");
            foreach (object frame in ObserveCutscene(session, RunCutscene.Intro,
                skip: !tutorial || smoke, screenshot: tutorial && !smoke ? "02-intro.png" : null))
                yield return frame;
            Require(SceneManager.GetActiveScene().name == RunSession.CourtyardScene &&
                session.Phase == (tutorial ? RunPhase.Tutorial : RunPhase.Waves),
                "The menu did not respect its tutorial choice.");
            Require(!session.TryGate(), "The north gate opened before the four waves were cleared.");
            report.passed.Add("MainMenu Play loads the courtyard, honors the tutorial choice and leaves the north gate locked.");

            for (int i = 0; i < routes.Length; i++)
            {
                var route = routes[i];
                if (i > 0)
                    foreach (object frame in RetryCompletedRun(session, route.Seed)) yield return frame;
                foreach (object frame in DriveRun(session, route.Order, route.Name, route.Seed, smoke, verifyUi: i == 0))
                    yield return frame;
                WriteReport(inProgress: true);
            }

            if (!smoke)
            {
                int victories = report.trials.Count(trial => trial.outcome == "Victory");
                Trial[] completed = report.trials.Where(trial => trial.outcome is "Victory" or "Defeat").ToArray();
                if (completed.Length != routes.Length)
                    report.errors.Add($"{completed.Length}/{routes.Length} campaign pilots reached a result screen.");
                if (victories != routes.Length)
                    report.warnings.Add($"{victories}/{routes.Length} campaign pilots won. A defeat is a completed result; see the individual routes.");
                if (completed.Length > 0)
                {
                    report.bestScore = session.BestScore;
                    Require(report.bestScore == completed.Max(trial => trial.score) &&
                        PlayerPrefs.GetInt(BestScoreKey, 0) == report.bestScore, "A completed run did not persist its local record.");
                    report.passed.Add("Results persist the maximum completed score across replays.");
                }
                if (string.IsNullOrEmpty(filter) && report.trials.Any(t => t.bossPunches > 0) &&
                    report.trials.Any(t => t.bossGroundSlams > 0) && report.trials.Any(t => t.bossRangedShots > 0))
                    report.passed.Add("The King resolves punch, ground slam and ranged shots through real attack animation events.");
                else if (string.IsNullOrEmpty(filter))
                    report.warnings.Add("The full set of King attacks did not resolve during these pilots.");
                if (victories == 0)
                    report.warnings.Add("This selection of pilots did not demonstrate a complete victory path.");

                if (report.trials.SelectMany(trial => trial.chestRarities).Distinct().Count() == 3)
                    report.passed.Add("Common, rare and legendary chests were opened and awarded loot during campaign play.");
                if (report.trials.Any(trial => trial.solidImpacts > 0))
                    report.passed.Add("Production Orbi projectiles impact solid terrain and enemy colliders.");

                foreach (object frame in RetryCompletedRun(session, 3676)) yield return frame;
            }

            foreach (object frame in VerifyDefeat(session, smoke)) yield return frame;
            if (!smoke)
            {
                Require(session.BestScore == report.bestScore, "Retry changed the local best score.");
            }
            foreach (object frame in VerifyCatalogue(session)) yield return frame;
            foreach (object frame in VerifyPauseToMenu(session)) yield return frame;

            var essential = new List<string>
            {
                "music_combat_loop", "music_defeat"
            };
            Require(Cues.Contains("orbi_snowball_throw") || Cues.Contains("snowball_power_throw"),
                "Neither the ordinary nor charge-powered release cue played.");
            if (smoke || report.trials.Any(trial => trial.openedChests > 0))
                essential.AddRange(new[] { "chest_drop", "chest_common_open" });
            if (smoke || report.trials.Any(trial => trial.collectedCurrency > 0))
                essential.Add("currency_pickup");
            if (smoke || report.trials.Any(trial => trial.purchased > 0))
                essential.Add("ui_upgrade_purchase");
            if (!smoke)
            {
                essential.Add("ui_level_start");
                if (report.trials.Any(trial => trial.wavesEntered.Count >= 2)) essential.Add("wave_countdown");
            }
            if (report.trials.Any(trial => trial.enteredBossScene)) essential.Add("music_boss_loop");
            if (report.trials.Any(trial => trial.outcome == "Victory")) essential.Add("music_victory");
            string[] missing = essential.Where(cue => !Cues.Contains(cue)).ToArray();
            Require(missing.Length == 0, "Expected gameplay audio cues not emitted: " + string.Join(", ", missing));
            report.passed.Add($"All {essential.Count} selected music and sound cues were emitted by real game events.");
        }

        static IEnumerable<object> RetryCompletedRun(RunSession session, int seed)
        {
            UnityEngine.Random.InitState(seed);
            if (session.Phase != RunPhase.Result)
            {
                report.warnings.Add("The pilot did not reach a result. The fixture requests a fresh run from Pause.");
                session.SetPaused(true);
                Require(session.Paused, "The incomplete campaign could not be paused for the next independent trial.");
                runRequestedAt = EditorApplication.timeSinceStartup;
                currentRunEntry = "fixture started a fresh run from Pause";
                session.StartGame(true);
            }
            else
            {
                string button = session.Won ? "victory.replay" : "defeat.retry";
                foreach (object frame in Until(() => ActiveButton(button) != null,
                    "The result has no active retry button.")) yield return frame;
                StartTimedRun(button);
                if (button == "victory.replay" && !report.passed.Contains("The production victory screen presents a working Play Again button."))
                    report.passed.Add("The production victory screen presents a working Play Again button.");
            }
            foreach (object frame in ObserveCutscene(session, RunCutscene.Intro, skip: true))
                yield return frame;
            VerifyReset(session);
        }

        static IEnumerable<object> VerifyDefeat(RunSession session, bool smoke)
        {
            // Only the smoke test injects damage immediately.
            var health = session.Player.GetComponent<Health>();
            if (!smoke)
            {
                float until = Time.time + 70f;
                OrbiWalker walker = session.Player;
                walker.KeyboardMouseInput = false;
                while (!health.IsDead && Time.time < until)
                {
                    if (session.EnemiesRemaining == 0)
                        walker.SetMovement(Vector2.zero);
                    else
                    {
                        var target = Object.FindObjectsByType<EnemyBrain>()
                            .FirstOrDefault(enemy => enemy.Health != null && !enemy.Health.IsDead && enemy.isActiveAndEnabled);
                        walker.SetMovement(target == null ? Vector2.zero :
                            ((Vector2)target.transform.position - (Vector2)walker.transform.position).normalized);
                    }
                    yield return null;
                }
                report.naturalLossVerified = health.IsDead;
                if (report.naturalLossVerified)
                    report.passed.Add("Live courtyard enemy attacks can kill Orbi and open the defeat screen.");
                else
                    report.warnings.Add("The deliberate no-fire pilot did not die within 70 simulated seconds.");
            }
            if (!health.IsDead)
            {
                foreach (object frame in Until(() => health.TryDamage(999999f),
                    "The explicitly injected defeat fixture could not signal lethal damage.")) yield return frame;
                report.syntheticLossVerified = true;
                report.passed.Add("Injected lethal damage invokes the production defeat path.");
            }
            foreach (object frame in ObserveCutscene(session, RunCutscene.Defeat, skip: smoke))
                yield return frame;
            if (Capture("10-defeat.png")) yield return null;
            foreach (object frame in Until(() => session.Phase == RunPhase.Result && !session.Won &&
                ActiveButton("defeat.retry") != null, "Player death did not show the real defeat screen.")) yield return frame;
            foreach (object frame in RetryCompletedRun(session, 3677)) yield return frame;
        }

        static IEnumerable<object> VerifySettings()
        {
            Press("menu.settings");
            foreach (object frame in Until(() => ActiveButton("settings.language") != null,
                "Settings did not show the real language selection.")) yield return frame;
            if (Capture("09-settings.png")) yield return null;
            var visited = new HashSet<string>(StringComparer.Ordinal) { RunText.Language };
            string[] storyKeys = {
                "menu.play", "cutscene.skip", "cutscene.intro.title", "cutscene.intro.first", "cutscene.intro.second",
                "cutscene.intro.third", "cutscene.intro.fourth", "cutscene.intro.fifth",
                "cutscene.king.title", "cutscene.king.first", "cutscene.epilogue.title", "cutscene.epilogue.first",
                "cutscene.epilogue.second", "cutscene.epilogue.third", "cutscene.defeat.title", "cutscene.defeat.first",
                "result.story_time"
            };
            var labels = storyKeys.ToDictionary(key => key, key => new HashSet<string>(StringComparer.Ordinal) { RunText.Get(key) });
            for (int step = 0; step < 3; step++)
            {
                Press("settings.language");
                yield return null;
                visited.Add(RunText.Language);
                foreach (string key in storyKeys) labels[key].Add(RunText.Get(key));
            }
            Require(visited.SetEquals(new[] { "ru", "kk", "en" }) && RunText.Language == previousLanguage,
                "The settings language cycle did not visit all three locales.");
            foreach (string key in storyKeys)
                Require(labels[key].Count == 3 && !labels[key].Contains(key) && !labels[key].Contains(""),
                    $"The locale table lacks distinct text for {key}.");

            VerifySlider("settings.master_volume", AudioBus.Master);
            VerifySlider("settings.music", AudioBus.Music);
            VerifySlider("settings.effects", AudioBus.Player, AudioBus.Enemies, AudioBus.Boss, AudioBus.UI, AudioBus.Ambient);
            Press("menu.back");
            yield return null;
            Press("menu.credits");
            foreach (object frame in Until(() => GameObject.Find("Credits") != null && ActiveButton("menu.back") != null,
                "The main menu Credits button did not show the real credits panel.")) yield return frame;
            Press("menu.back");
            yield return null;
            report.passed.Add("Settings cycles Russian, Kazakh and English with localized story and result text. All three sliders change and persist mixer levels. Credits opens and closes.");
        }

        static void VerifyReset(RunSession session)
        {
            Health health = session.Player.GetComponent<Health>();
            Require(health != null && Mathf.Abs(health.CurrentHealth - health.MaxHealth) < 0.01f &&
                session.Kills == 0 && session.Economy.Currency == 0 && session.Economy.OpenedChests == 0 &&
                session.Upgrades.PurchasedCount == 0 && session.Elapsed < 2f && session.Boss == null,
                "A new run inherited health, kill count, currency, chests, upgrades, time, or a boss.");
            report.restartVerified = true;
            if (!report.passed.Contains("Retry resets run-local state, health, economy and character."))
                report.passed.Add("Retry resets run-local state, health, economy and character.");
        }

        static IEnumerable<object> DriveRun(RunSession session, string[] order, string name, int seed, bool smoke, bool verifyUi)
        {
            var result = new Trial { loadout = name, outcome = "Incomplete", seed = seed, runEntry = currentRunEntry };
            report.trials.Add(result);
            using var pilot = new Pilot(result);
            using var performance = new PerformanceWindow(verifyUi && !smoke);
            pilot.Bind(session.Player);
            pilot.Sample(before: true);
            double realStarted = EditorApplication.timeSinceStartup;
            float simStarted = Time.time;
            float bossStarted = -1;
            var intervals = new List<float>(8192);
            double previousFrame = realStarted;
            float nextPurchase = 0;
            float nextTrace = 7;
            float lastProgress = Time.time;
            int progress = -1;
            bool stalled = false;
            var seenActors = new HashSet<string>(StringComparer.Ordinal);
            bool sawTutorial = session.Phase == RunPhase.Tutorial;
            bool checkedAffordability = false;
            bool minimal = name == "minimal";
            bool allowChests = order.Length != 0 && !minimal;
            bool kingSeen = false;
            bool epilogueSeen = false;
            bool courtCaptured = false;
            bool bossCaptured = false;
            int rewardSerial = 0;
            var rarities = new HashSet<int>();
            var wavesSeen = new HashSet<int>();
            var countdowns = new Dictionary<int, List<int>>();
            bool pausedCountdown = false;

            if (verifyUi)
            {
                foreach (object frame in Until(() => ActiveButton("hud.pause") != null, "The courtyard HUD pause button did not become available."))
                    yield return frame;
                Press("hud.pause");
                foreach (object frame in Until(() => session.Paused, "The real HUD pause button did not pause the run."))
                    yield return frame;
                float pausedElapsed = session.Elapsed;
                for (int index = 0; index < 9; index++) yield return null;
                Require(Mathf.Abs(session.Elapsed - pausedElapsed) < 0.01f && Mathf.Approximately(Time.timeScale, 0),
                    "Pause let gameplay time advance.");
                Press("pause.resume");
                foreach (object frame in Until(() => !session.Paused, "Resume did not resume the run.")) yield return frame;
                Require(Time.timeScale > 0, "Resume left time scale stopped.");
                result.pauseVerified = true;
                report.passed.Add("HUD pause freezes the timer and Resume restores real gameplay time.");

                foreach (Direction8 direction in Enum.GetValues(typeof(Direction8)))
                {
                    pilot.Player.SetAim(Vector2.zero);
                    pilot.Player.SetMovement(EnemyBrain.DirectionVector(direction));
                    for (int index = 0; index < 5; index++)
                    {
                        yield return null;
                        pilot.RecordDirection();
                    }
                }
                pilot.Player.SetMovement(Vector2.zero);
                result.observedDirections = pilot.SeenDirections;
                Require(result.observedDirections == 8, $"Only {result.observedDirections}/8 native facing directions observed.");
                report.passed.Add("The production Orbi controller displays all eight directions under movement.");
            }

            while (session.Phase != RunPhase.Result && Time.time - simStarted < FullRunLimit)
            {
                double wall = EditorApplication.timeSinceStartup;
                intervals.Add((float)(wall - previousFrame) * 1000);
                previousFrame = wall;
                if (session.Player == null)
                {
                    yield return null;
                    continue;
                }
                if (session.Cutscene == RunCutscene.KingArrival && !kingSeen)
                {
                    kingSeen = true;
                    foreach (object frame in ObserveCutscene(session, RunCutscene.KingArrival,
                        skip: !verifyUi, screenshot: verifyUi ? "05-king-arrival.png" : null))
                        yield return frame;
                }
                if (session.Cutscene == RunCutscene.Epilogue && !epilogueSeen)
                {
                    epilogueSeen = true;
                    foreach (object frame in ObserveCutscene(session, RunCutscene.Epilogue, skip: verifyUi))
                        yield return frame;
                    continue;
                }
                if (session.GameplayBlocked)
                {
                    yield return null;
                    continue;
                }
                pilot.Bind(session.Player);
                if (session.WaveCountdown > 0)
                {
                    if (!countdowns.TryGetValue(session.Wave, out var beats))
                        countdowns.Add(session.Wave, beats = new List<int>());
                    if (beats.Count == 0 || beats[^1] != session.WaveCountdown)
                        beats.Add(session.WaveCountdown);
                    if (verifyUi && !pausedCountdown)
                    {
                        pausedCountdown = true;
                        int counter = session.WaveCountdown;
                        session.SetPaused(true);
                        double leavePauseAt = EditorApplication.timeSinceStartup + .22;
                        while (EditorApplication.timeSinceStartup < leavePauseAt) yield return null;
                        Require(session.WaveCountdown == counter && Time.timeScale == 0, "Wave countdown advanced while paused.");
                        session.SetPaused(false);
                        report.passed.Add("Countdown remains at the same number through pause and resumes on gameplay time.");
                    }
                }
                if (session.Phase == RunPhase.Waves && session.Wave > 0 && wavesSeen.Add(session.Wave))
                    result.wavesEntered.Add(session.Wave);
                int bossProgress = session.Boss != null ? Mathf.RoundToInt(session.Boss.Health.MaxHealth - session.Boss.Health.CurrentHealth) : 0;
                int currentProgress = session.Kills + session.Economy.OpenedChests + session.Upgrades.PurchasedCount +
                    session.Economy.CollectedCurrency + session.Wave + bossProgress;
                if (currentProgress != progress)
                {
                    progress = currentProgress;
                    lastProgress = Time.time;
                }
                if (Time.time - lastProgress > 45f)
                {
                    stalled = true;
                    break;
                }
                if (session.Elapsed >= nextTrace)
                {
                    nextTrace += session.Elapsed < 40f ? 6f : 25f;
                    EnemyBrain closest = pilot.NearestEnemy();
                    string target = closest != null ? $"{closest.GetType().Name} at {closest.Position}, {closest.Health.CurrentHealth:F0} HP, {closest.State}" : "none";
                    Debug.Log($"WinterCourt QA {name}: {session.Elapsed:F0}s, {session.Phase}, wave {session.Wave}, " +
                        $"{session.Kills} kills, {session.Economy.OpenedChests} chests, {session.Upgrades.PurchasedCount} purchases, " +
                        $"Orbi HP {pilot.Health.CurrentHealth:F0} at {pilot.Position}, velocity {pilot.Player.GetComponent<Rigidbody2D>().linearVelocity}, " +
                        $"pose {pilot.Driver.CurrentAction}, shots {result.shots}, target {target}, last {result.lastAction}.");
                }
                if (session.Phase == RunPhase.Waves && sawTutorial)
                    result.tutorialCompleted = true;

                if (session.Phase == RunPhase.Boss)
                {
                    result.enteredBossScene = SceneManager.GetActiveScene().name == "FrozenMine";
                    Require(result.enteredBossScene, "The gate did not load the existing FrozenMine scene.");
                    if (bossStarted < 0)
                    {
                        bossStarted = session.Elapsed;
                        result.bossEntryHealth = pilot.Health.CurrentHealth;
                    }
                    result.bossSeconds = session.Elapsed - bossStarted;
                }
                if (rewardSerial != session.Economy.RewardSerial)
                {
                    rewardSerial = session.Economy.RewardSerial;
                    if (session.Economy.LastRewardRarity >= 0 && rarities.Add(session.Economy.LastRewardRarity))
                        result.chestRarities.Add(session.Economy.LastRewardRarity);
                }
                if (smoke && session.Upgrades.PurchasedCount > 0 && session.Economy.OpenedChests > 0)
                    break;

                if (!checkedAffordability)
                {
                    int currency = session.Economy.Currency;
                    Require(!session.Upgrades.CanBuy("absolute_zero") &&
                        !session.Upgrades.TryBuy("absolute_zero") && session.Economy.Currency == currency,
                        "Locked descendant purchase was accepted or debited currency.");
                    checkedAffordability = true;
                }

                bool purchaseBudget = !minimal || session.Upgrades.PurchasedCount < MinimalPurchaseLimit;
                string upgrade = purchaseBudget && Time.time >= nextPurchase && pilot.Driver.CanInteract &&
                    session.Phase != RunPhase.Boss && (session.Phase != RunPhase.Tutorial ||
                        session.Tutorial == null || session.Tutorial.Step >= 7) ? ChooseUpgrade(session, order, minimal) : null;
                if (upgrade != null)
                {
                    int previousLevel = session.Upgrades.Level(upgrade);
                    int cost = session.Upgrades.Price(upgrade);
                    int beforeCurrency = session.Economy.Currency;
                    bool bought = false;
                    pilot.Player.SetMovement(Vector2.zero);
                    if (verifyUi && !result.clickedSkillPurchase && ActiveButton("hud.open_skills") != null)
                    {
                        Press("hud.open_skills");
                        foreach (object frame in Until(() => session.SkillOpen && ActiveButton("SkillBranch_snowball") != null,
                            "The skill tree did not open."))
                            yield return frame;
                        PressUpgradeNode(session, upgrade);
                        if (Capture("03-workshop.png")) yield return null;
                        foreach (object frame in Until(() => ActiveButton("upgrade.install") != null,
                            "The selected node did not reveal Install.", 2f)) yield return frame;
                        Press("upgrade.install");
                        yield return null;
                        bought = session.Upgrades.Level(upgrade) > previousLevel;
                        result.clickedSkillPurchase = bought;
                        session.SetSkillOpen(false);
                        Require(bought, "The visible Install button did not purchase the selected available upgrade.");
                        report.passed.Add("The real skill tree selection and Install button purchase a node.");
                    }
                    else
                    {
                        bought = session.Upgrades.TryBuy(upgrade);
                    }
                    Require(bought && session.Upgrades.Level(upgrade) == previousLevel + 1 &&
                        session.Economy.Currency == beforeCurrency - cost,
                        $"Purchase {upgrade} was not charged and applied exactly once.");
                    result.boughtNodes.Add(upgrade);
                    if (result.firstPurchaseSeconds < 0) result.firstPurchaseSeconds = session.Elapsed;
                    nextPurchase = Time.time + 0.75f;
                    yield return null;
                    continue;
                }

                EnemyBrain enemy = pilot.NearestEnemy();
                if (enemy != null) seenActors.Add(enemy.GetType().Name);
                bool lateWave = session.Phase == RunPhase.Waves && session.Wave == 4 && pilot.LiveEnemies >= 7;
                bool bossPhaseTwo = session.Phase == RunPhase.Boss && session.Boss != null &&
                    !session.Boss.Health.IsDead && session.Boss.Phase == 2 && session.Boss.LivingReinforcements > 0;
                if (session.Phase == RunPhase.Waves && session.Wave == 4)
                    result.maxLiveWaveFourEnemies = Mathf.Max(result.maxLiveWaveFourEnemies, pilot.LiveEnemies);
                if (verifyUi && lateWave && !courtCaptured)
                {
                    courtCaptured = true;
                    Capture("04-final-wave.png");
                }
                if (verifyUi && bossPhaseTwo && !bossCaptured)
                {
                    bossCaptured = true;
                    Capture("06-king-phase-two.png");
                }
                performance.Tick(lateWave, bossPhaseTwo, pilot.LiveEnemies);
                if (session.Phase == RunPhase.Boss && session.Boss != null && !session.Boss.Health.IsDead)
                {
                    result.lastAction = pilot.FightKing(session.Boss);
                }
                else if (session.Phase == RunPhase.Tutorial && session.Tutorial != null && session.Tutorial.Step is >= 1 and <= 4)
                {
                    result.lastAction = $"Tutorial step {session.Tutorial.Step}";
                    VerifyTutorialInput(pilot, session.Tutorial.Step);
                }
                else if (verifyUi && session.Phase == RunPhase.Waves && session.Wave == 4 &&
                    session.EnemiesRemaining == 7 && pilot.LiveEnemies < 7)
                {
                    result.lastAction = "Avoid fire until the seven members of wave four are present for FPS measurement";
                    Vector2 heading = enemy != null ? pilot.Position - enemy.Position : Vector2.right;
                    pilot.MoveSafe(new Vector2(-heading.y, heading.x), fighting: true);
                }
                else
                {
                    result.lastAction = AdvanceOrdinary(session, pilot, enemy, allowChests);
                }

                yield return null;
            }

            if (result.wavesEntered.Count == 4)
            {
                Require(countdowns.Count == 3 && countdowns.Values.All(beats => beats.SequenceEqual(new[] { 5, 4, 3, 2, 1 })),
                    "The three intermissions did not show precisely 5, 4, 3, 2, 1.");
                report.passed.Add("Exactly three 5-second countdowns counted 5, 4, 3, 2, 1 between the four waves.");
            }

            if (session.Phase == RunPhase.Result)
            {
                string resultButton = session.Won ? "victory.replay" : "defeat.retry";
                foreach (object frame in Until(() => ActiveButton(resultButton) != null,
                    "The completed run did not show its result controls.")) yield return frame;
                result.clickToResultSeconds = EditorApplication.timeSinceStartup - runRequestedAt;
            }

            double wallSeconds = EditorApplication.timeSinceStartup - realStarted;
            result.editorWallSeconds = (float)wallSeconds;
            result.gameplaySeconds = session.Elapsed;
            result.storySeconds = session.StoryElapsed;
            result.totalRunSeconds = result.gameplaySeconds + result.storySeconds;
            result.bossSeconds = bossStarted >= 0 ? session.Elapsed - bossStarted : 0;
            result.kills = session.Kills;
            result.openedChests = session.Economy.OpenedChests;
            result.collectedCurrency = session.Economy.CollectedCurrency;
            result.currency = session.Economy.Currency;
            result.purchased = session.Upgrades.PurchasedCount;
            result.acquired = session.Upgrades.AcquiredCount;
            result.score = session.Score;
            result.finalBossHealth = session.Boss != null ? session.Boss.Health.CurrentHealth : 0;
            result.simulatedFrames = intervals.Count;
            result.editorLoopFps = wallSeconds > 0 ? (float)(intervals.Count / wallSeconds) : 0;
            if (intervals.Count > 0)
            {
                intervals.Sort();
                result.editorLoopP95FrameMilliseconds = intervals[Mathf.FloorToInt((intervals.Count - 1) * 0.95f)];
            }
            pilot.Sample(before: false);
            if (minimal)
                Require(result.collectedCurrency > 0 && result.purchased > 0 && result.purchased <= MinimalPurchaseLimit &&
                    result.boughtNodes.All(Minimal.Contains) &&
                    result.boughtNodes.Where(id => id != "mobility").GroupBy(id => id).All(group => group.Count() == 1) &&
                    result.acquired == result.purchased && result.openedChests == 0,
                    "The minimal route exceeded five allowed purchases or used chest awards.");
            result.outcome = session.Phase == RunPhase.Result ? session.Won ? "Victory" : "Defeat" :
                smoke ? "Smoke completed" : stalled ? $"Stalled in {session.Phase}" : $"Timed out in {session.Phase}";
            Debug.Log($"WinterCourt QA {name} ended: {result.outcome} after {result.gameplaySeconds:F2}s, " +
                $"King arena {result.bossSeconds:F2}s, Orbi {result.finalPlayerHealth:F0} HP, King {result.finalBossHealth:F0} HP, " +
                $"summoned infantry {result.reinforcementsSpawned}.");
            if (result.outcome == "Victory")
            {
                Require(result.shots > 10 && result.kills > 3 && result.enemyImpacts > 0 &&
                    result.enteredBossScene && result.bossPhase == 2 && result.reinforcementsSpawned > 0 &&
                    result.wavesEntered.SequenceEqual(new[] { 1, 2, 3, 4 }) && kingSeen && epilogueSeen,
                    $"{name} victory missed combat, a wave, a cinematic, or the real boss gate.");
                if (allowChests)
                    Require(result.collectedCurrency > 0 && result.openedChests > 0 && result.purchased > 0,
                        $"{name} victory missed production loot or purchases.");
                else if (!minimal)
                    Require(result.purchased == 0 && result.acquired == 0,
                        "The unupgraded route obtained an upgrade.");
                Require(seenActors.IsSupersetOf(new[] { "InfantryBrain", "GuardBrain", "ShooterBrain", "SnowmanBrain" }),
                    "The four production enemy types were not observed during a full run.");
                if (order.Length != 0)
                    Require(result.finalSnowballDamage > result.baseSnowballDamage ||
                        result.finalSpeed > result.baseSpeed || result.finalMaxHealth > result.baseMaxHealth,
                        $"{name} only changed upgrade counters. No checked live combat statistic changed.");
                Require(result.visibleShots > 0 && result.movingShots > 0 && result.aimedShots > 0,
                    $"{name} did not show aimed, visible, and moving projectiles.");
                if (verifyUi && sawTutorial)
                    Require(result.tutorialCompleted, "The first-run tutorial did not advance into standard waves.");
                if (result.totalRunSeconds < 180 || result.totalRunSeconds > 600)
                    report.warnings.Add($"{name}: {result.totalRunSeconds:F1}s including watched scenes, outside the nominal 3–10 min.");
                if (result.bossSeconds < 60 || result.bossSeconds > 90)
                    report.warnings.Add($"{name}: boss {result.bossSeconds:F1}s outside the suggested 60–90s.");
                report.passed.Add($"{name} completes all four waves and both King phases through production combat.");
                if (verifyUi)
                {
                    yield return null;
                    Capture("07-victory.png");
                    yield return null;
                }
            }
            else if (smoke)
            {
                Require(result.shots >= 1 && result.kills >= 1 && result.collectedCurrency > 0 &&
                    result.openedChests > 0 && result.purchased > 0,
                    "Smoke run did not finish its authentic tutorial economy sequence.");
                report.passed.Add("Smoke sequence reaches the real first kill, currency, landed chest and a live upgrade.");
            }
            else
            {
                report.warnings.Add($"{result.loadout}: {result.outcome} at {result.gameplaySeconds:F1}s, " +
                    $"HP {result.finalPlayerHealth:F1}, wave {session.Wave}, alive {session.EnemiesRemaining}, " +
                    $"objective {session.ObjectiveKey}, last action {result.lastAction}.");
            }
        }

        static void VerifyTutorialInput(Pilot pilot, int step)
        {
            pilot.Player.SetSprint(step == 2);
            if (step <= 3)
            {
                pilot.MoveSafe(Vector2.up);
                if (step == 3) pilot.Player.TryDash();
                return;
            }
            pilot.Player.SetMovement(Vector2.zero);
            if (!pilot.Driver.PreparingSnowball && !pilot.Driver.HasSnowball) pilot.Driver.BeginPrepare();
        }

        static string AdvanceOrdinary(RunSession session, Pilot pilot, EnemyBrain enemy, bool allowChests)
        {
            if (allowChests && enemy == null && session.Economy.TryGetNearestLandedChestPosition(pilot.Position, out Vector2 chest))
            {
                if (pilot.MoveTo(chest, 1.04f))
                    pilot.TryInteract(enemy);
                return "Walk to landed chest, finish any held throw, then activate E interaction";
            }
            if (enemy != null)
            {
                EnemyBrain target = pilot.PreferRanged(enemy);
                pilot.Attack(target, boss: false);
                return "Clear enemies before looting: " + target.GetType().Name;
            }
            if (session.GateOpen)
            {
                if (pilot.MoveTo(session.NorthGatePosition, 0.18f))
                    pilot.TryInteract(gate: allowChests ? null : session);
                return allowChests ? "Walk to north gate and activate E interaction" :
                    "Walk to north gate and use its production interaction without opening adjacent chests";
            }
            if (session.Phase == RunPhase.Waves)
            {
                pilot.MoveTo(new Vector2(0, -0.7f), 0.24f);
                return "Walk back to the open courtyard while waiting for the next wave";
            }

            pilot.Player.SetMovement(Vector2.zero);
            return "Await next wave or chest landing";
        }

        static string ChooseUpgrade(RunSession session, string[] order, bool minimal)
        {
            foreach (string id in order)
                if (session.Upgrades.Level(id) == 0 && session.Upgrades.CanBuy(id)) return id;
            if (minimal)
                return order.All(id => session.Upgrades.Level(id) > 0) && session.Upgrades.CanBuy("mobility") ? "mobility" : null;
            foreach (string id in order)
                if (session.Upgrades.CanBuy(id)) return id;
            return null;
        }

        static void StartTimedRun(string button)
        {
            runRequestedAt = EditorApplication.timeSinceStartup;
            currentRunEntry = button;
            Press(button);
        }

        static Button ActiveButton(string name) => Object.FindObjectsByType<Button>()
            .FirstOrDefault(button => button != null && button.name == name && button.isActiveAndEnabled && button.IsInteractable());

        static void Press(string key)
        {
            Button button = ActiveButton(key);
            Require(button != null, $"Visible enabled button '{key}' was not found.");
            var click = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            Require(ExecuteEvents.Execute(button.gameObject, click, ExecuteEvents.pointerClickHandler),
                $"The button '{key}' could not receive a uGUI pointer click.");
        }

        static IEnumerable<object> Until(Func<bool> condition, string context, float seconds = 10f)
        {
            float started = Time.realtimeSinceStartup;
            while (!condition())
            {
                Require(Time.realtimeSinceStartup - started < seconds, context);
                yield return null;
            }
        }

        static void Require(bool present, string context)
        {
            if (!present) throw new InvalidOperationException(context);
        }
    }
}

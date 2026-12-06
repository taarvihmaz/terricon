using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtCombat;
using Object = UnityEngine.Object;

namespace WinterCourtAnimation
{
    [InitializeOnLoad]
    public static class Stage4PlayModeChecks
    {
        const string SessionKey = "WinterCourt.Stage4PlayMode.";
        const string EnemyTestPath = "Assets/WinterCourt/AnimationIntegration/EnemyTest.unity";
        const string MainScenePath = "Assets/WinterCourt/Scenes/Atlas/WinterCourt.unity";
        const string Prefabs = "Assets/WinterCourt/Combat/Enemies/Prefabs/";
        const string OrbiPrefabPath = "Assets/WinterCourt/Orbi/Orbi.prefab";
        const string SnowballPrefabPath = "Assets/WinterCourt/Combat/Prefabs/OrbiSnowball.prefab";
        const string SnowballSettingsPath = "Assets/WinterCourt/Combat/OrbiSnowballSettings.asset";
        const float Tolerance = 0.01f;
        const float FixtureFrameStep = 1f / 30f;

        static readonly string[] Kinds = { "Infantry", "Guard", "Shooter", "Snowman" };
        static readonly string[] Art = { "Nutcracker_Infantry", "Nutcracker_Guard", "Nutcracker_Shooter", "Robot_Snowman" };
        static readonly float[] StartingHealth = { 60f, 140f, 40f, 80f };
        static readonly float[] Damage = { 10f, 25f, 15f, 20f };
        static readonly float[] AttackInterval = { 1.5f, 3f, 2.5f, 2f };
        static readonly float[] SpeedRatio = { 0.75f, 0.45f, 0.65f, 0.90f };
        static readonly Direction8[] Directions = (Direction8[])Enum.GetValues(typeof(Direction8));
        static readonly int[] PerfCounts = { 5, 10, 20, 40 };

        [Serializable]
        sealed class Report
        {
            public string unity = Application.unityVersion;
            public string mode = "Unity Editor Game View, live Play Mode";
            public string os = SystemInfo.operatingSystem;
            public string cpu = SystemInfo.processorType;
            public string gpu = SystemInfo.graphicsDeviceName;
            public int cpuLogicalCount = SystemInfo.processorCount;
            public int memoryMb = SystemInfo.systemMemorySize;
            public int graphicsMemoryMb = SystemInfo.graphicsMemorySize;
            public string testScene;
            public string mainScene;
            public int mainSceneEnemyCount;
            public int elapsedFrames;
            public int directionalClips;
            public int verifiedEventMarkers;
            public int pursuitDirections;
            public int snowballVictims;
            public int enemyDeaths;
            public float infantryHit;
            public float guardFrontHit;
            public float guardRearHit;
            public float guardSlamHit;
            public float shooterHit;
            public float shooterFireInterval;
            public float snowmanHit;
            public float minimumGroupSpacing;
            public int maximumGroupAttackers;
            public List<string> passed = new List<string>();
            public List<string> warnings = new List<string>();
            public List<string> errors = new List<string>();
            public List<string> captures = new List<string>();
            public List<FrameSample> performance = new List<FrameSample>();
            public bool cameraPerformanceSamplesValid;
        }

        [Serializable]
        sealed class FrameSample
        {
            public int enemies;
            public int frames;
            public double seconds;
            public double fps;
            public double p95FrameMs;
            public double maximumFrameMs;
            public int width;
            public int height;
            public int vSync;
            public int targetFrameRate;
            public int activeEnemies;
            public string cameraName;
            public int cameraWidth;
            public int cameraHeight;
            public bool cameraSampleValid;
            public int renderedFrames;
            public int focusedRenderFrames;
            public double renderFps;
            public double p95RenderFrameMs;
        }

        sealed class Arena
        {
            public Scene scene;
            public OrbiWalker player;
            public Health health;
            public DirectionalActor actor;
            public OrbiAnimationDriver driver;
            public Rigidbody2D body;
            public GameObject[] prefabs;
            public readonly List<EnemyBrain> enemies = new List<EnemyBrain>();
            public readonly List<GameObject> obstacles = new List<GameObject>();

            public void PlacePlayer(Vector2 point)
            {
                player.SetMovement(Vector2.zero);
                body.position = point;
                body.linearVelocity = Vector2.zero;
                player.transform.position = point;
                Physics2D.SyncTransforms();
            }

            public EnemyBrain Spawn(int kind, Vector2 point)
            {
                var enemy = Object.Instantiate(prefabs[kind], point, Quaternion.identity);
                Require(enemy.scene == scene, $"{Kinds[kind]} spawned in the wrong scene.");
                var brain = enemy.GetComponent<EnemyBrain>();
                if (obstacles.Count != 0)
                    brain.Motor.RefreshNavigation();
                enemies.Add(brain);
                return brain;
            }

            public BoxCollider2D Wall(Vector2 center, Vector2 size)
            {
                var wall = new GameObject("QA solid obstacle");
                wall.transform.position = center;
                var collider = wall.AddComponent<BoxCollider2D>();
                collider.size = size;
                obstacles.Add(wall);
                Physics2D.SyncTransforms();
                foreach (var enemy in enemies) if (enemy) enemy.Motor.RefreshNavigation();
                return collider;
            }

            public IEnumerable<object> Clear()
            {
                foreach (var enemy in enemies) if (enemy) Object.Destroy(enemy.gameObject);
                enemies.Clear();
                foreach (var obstacle in obstacles) if (obstacle) Object.Destroy(obstacle);
                obstacles.Clear();
                foreach (var projectile in Object.FindObjectsByType<SnowballProjectile>())
                    if (projectile.gameObject.scene == scene) Object.Destroy(projectile.gameObject);
                if (health && !health.IsDead) health.TryHeal(health.MaxHealth);
                yield return null;
                Physics2D.SyncTransforms();
            }
        }

        static Report report;
        static IEnumerator<object> work;
        static int lastFrame;
        static double deadline;
        static float priorCaptureDelta;
        static float priorTimeScale;
        static bool priorRunInBackground;

        static Stage4PlayModeChecks() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        [MenuItem("WinterCourt/Combat/Run Stage 4 enemy verification")]
        public static void Run()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play Mode before starting Stage 4 verification.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var start = AssetDatabase.LoadAssetAtPath<SceneAsset>(EnemyTestPath);
            Require(start, $"Missing EnemyTest at {EnemyTestPath}.");
            SessionState.SetString(SessionKey + "previousStart", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetBool(SessionKey + "active", true);
            SessionState.SetBool(SessionKey + "passed", false);
            EditorSceneManager.playModeStartScene = start;
            EditorApplication.isPlaying = true;
        }

        // Do not pass -quit, since it would stop before Play Mode finishes.
        public static void RunBatch() => Run();

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(SessionKey + "active", false)) return;
            switch (state)
            {
                case PlayModeStateChange.EnteredPlayMode:
                    report = new Report();
                    work = Verify().GetEnumerator();
                    lastFrame = Time.frameCount;
                    deadline = EditorApplication.timeSinceStartup + 600;
                    priorCaptureDelta = Time.captureDeltaTime;
                    priorTimeScale = Time.timeScale;
                    priorRunInBackground = Application.runInBackground;
                    Time.timeScale = 1;
                    Time.captureDeltaTime = FixtureFrameStep;
                    Application.runInBackground = true;
                    Application.logMessageReceived += RecordLog;
                    EditorApplication.update += Tick;
                    break;
                case PlayModeStateChange.ExitingPlayMode:
                    if (work != null) Finish("Play Mode stopped before Stage 4 verification completed.");
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    RestoreEditor();
                    break;
            }
        }

        static void RestoreEditor()
        {
            string previous = SessionState.GetString(SessionKey + "previousStart", "");
            EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous)
                ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
            bool passed = SessionState.GetBool(SessionKey + "passed", false);
            SessionState.EraseString(SessionKey + "previousStart");
            SessionState.EraseBool(SessionKey + "active");
            SessionState.EraseBool(SessionKey + "passed");
            if (Application.isBatchMode) EditorApplication.Exit(passed ? 0 : 1);
        }

        static void Tick()
        {
            string failure = null;
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "Stage 4 verification exceeded ten real minutes.");
                if (lastFrame == Time.frameCount)
                {
                    if (Time.captureDeltaTime > 0f) EditorApplication.QueuePlayerLoopUpdate();
                    return;
                }
                lastFrame = Time.frameCount;
                report.elapsedFrames++;
                if (work.MoveNext()) return;
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
            }
            Finish(failure);
            EditorApplication.isPlaying = false;
        }

        static void Finish(string failure)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= RecordLog;
            Time.captureDeltaTime = priorCaptureDelta;
            Time.timeScale = priorTimeScale;
            Application.runInBackground = priorRunInBackground;
            work.Dispose();
            work = null;
            if (failure != null) report.errors.Add(failure);
            string folder = ReportFolder();
            string path = Path.Combine(folder, "Stage4PlayMode.json");
            Directory.CreateDirectory(folder);
            File.WriteAllText(path, JsonUtility.ToJson(report, true));
            bool passed = report.errors.Count == 0;
            SessionState.SetBool(SessionKey + "passed", passed);
            if (passed) Debug.Log($"Stage 4 passed {report.passed.Count} enemy checks. {path}");
            else Debug.LogError($"Stage 4 reported {report.errors.Count} error(s). {path}\n{string.Join("\n", report.errors)}");
        }

        static string ReportFolder()
        {
            string folder = Environment.GetEnvironmentVariable("WCA_REPORT_ROOT");
            return string.IsNullOrWhiteSpace(folder) ? Directory.GetParent(Application.dataPath).FullName : folder;
        }

        static void RecordLog(string message, string stack, LogType type)
        {
            if (type == LogType.Warning && !report.warnings.Contains(message)) report.warnings.Add(message);
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                report.errors.Add(string.IsNullOrEmpty(stack) ? message : message + "\n" + stack);
        }

        static IEnumerable<object> Verify()
        {
            yield return null;
            Scene test = SceneManager.GetActiveScene();
            report.testScene = test.path;
            Require(test.path == EnemyTestPath, "The Play Mode test started in the wrong scene.");
            Require(!EditorBuildSettings.scenes.Any(scene => scene.enabled && scene.path == EnemyTestPath),
                "EnemyTest is enabled in the player build.");
            GameObject[] assets = LoadPrefabs();
            VerifyAssets(assets);
            report.passed.Add("Four gameplay prefab variants, 288 directional controller clips and 72 aligned native attack/reload markers");
            var panel = Object.FindObjectsByType<EnemyTestPanel>().SingleOrDefault(item => item.gameObject.scene == test);
            Require(panel, "EnemyTest is missing its interactive roster panel.");
            panel.SetRoster(4, 4);
            yield return null;
            int spawnedKinds = Object.FindObjectsByType<EnemyBrain>().Where(item => item.gameObject.scene == test)
                .Select(item => item.GetType()).Distinct().Count();
            Require(spawnedKinds == 4, $"EnemyTest spawned {spawnedKinds} kinds from its mixed roster control.");
            panel.SetRoster(0, 2);
            yield return null;
            var roster = Object.FindObjectsByType<EnemyBrain>().Where(item => item.gameObject.scene == test).ToArray();
            Require(roster.Length == 2 && roster.All(item => item is InfantryBrain), "EnemyTest could not change its selected enemy or count.");
            report.passed.Add("EnemyTest live roster panel spawns four mixed kinds and changes to two infantry");

            // Fixtures use real scene physics in temporary Play Mode copies.
            foreach (var root in test.GetRootGameObjects()) root.SetActive(false);
            Arena arena = CreateArena(assets);
            foreach (object frame in Check("All 32 live pursuit directions", arena, VerifyPursuit)) yield return frame;
            foreach (object frame in Check("Infantry routes around a solid wall and respects the courtyard edge", arena, VerifyNavigation)) yield return frame;
            foreach (object frame in Check("Infantry melee hits once, locks direction and misses a dodge", arena, VerifyInfantry)) yield return frame;
            foreach (object frame in Check("Guard frontal block, rear hit, heavy strike and recovery", arena, VerifyGuard)) yield return frame;
            foreach (object frame in Check("Shooter fires after aiming, reloads and hits Orbi once per round", arena, VerifyShooter)) yield return frame;
            foreach (object frame in Check("Shooter line of sight and projectile collision are both blocked by walls", arena, VerifyShooterWall)) yield return frame;
            foreach (object frame in Check("Snowman disguises, wakes by approach or damage, and attacks after activation", arena, VerifySnowman)) yield return frame;
            foreach (object frame in Check("Orbi's real snowballs damage all four classes; their death poses persist", arena, VerifyEnemyDeaths)) yield return frame;
            foreach (object frame in Check("Player death follows an enemy projectile and disables controls", arena, VerifyPlayerDeath)) yield return frame;
            foreach (object frame in arena.Clear()) yield return frame;
            foreach (var root in arena.scene.GetRootGameObjects()) root.SetActive(false);

            var loading = EditorSceneManager.LoadSceneAsyncInPlayMode(MainScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            Require(loading != null, "Could not start the WinterCourt load for group and performance checks.");
            while (!loading.isDone) yield return null;
            Scene main = SceneManager.GetSceneByPath(MainScenePath);
            Require(main.isLoaded && SceneManager.SetActiveScene(main), "WinterCourt did not load for the final checks.");
            report.mainScene = main.path;
            var live = Object.FindObjectsByType<EnemyBrain>().Where(e => e.gameObject.scene == main).ToArray();
            report.mainSceneEnemyCount = live.Length;
            Require(live.Length == 4 && live.Select(e => e.GetType()).Distinct().Count() == 4,
                $"The shipped map should contain one of each enemy. It contains {live.Length} enemy brains.");
            var player = Object.FindObjectsByType<OrbiWalker>().Single(e => e.gameObject.scene == main);
            var mainArena = BindArena(main, player, assets);
            foreach (var enemy in live) enemy.gameObject.SetActive(false);
            foreach (object frame in Check("Actual WinterCourt map supports a mixed group without complete overlap", mainArena, VerifyGroup)) yield return frame;
            foreach (object frame in Check("Real-time FPS at 5, 10, 20 and 40 enemies in WinterCourt", mainArena, VerifyPerformance)) yield return frame;
        }

        static IEnumerable<object> Check(string name, Arena arena, Func<Arena, IEnumerable<object>> evaluate)
        {
            foreach (object frame in arena.Clear()) yield return frame;
            using var iterator = evaluate(arena).GetEnumerator();
            Exception failure = null;
            while (true)
            {
                bool more;
                try { more = iterator.MoveNext(); }
                catch (Exception exception) { more = false; failure = exception; }
                if (!more) break;
                yield return iterator.Current;
            }
            if (failure == null)
            {
                report.passed.Add(name);
                Debug.Log("Stage 4 passed: " + name);
            }
            else
            {
                report.errors.Add($"{name}: {failure}");
                Debug.Log("Stage 4 check failed: " + name + " · " + failure.Message);
            }
            foreach (object frame in arena.Clear()) yield return frame;
        }

        static GameObject[] LoadPrefabs()
        {
            return Kinds.Select(kind =>
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + kind + ".prefab");
                Require(asset, $"Production prefab missing for {kind}.");
                Require(asset.GetComponent<EnemyBrain>() && asset.GetComponent<EnemyMotor>() && asset.GetComponent<Health>() &&
                    asset.GetComponent<Rigidbody2D>() && asset.GetComponentInChildren<DirectionalActor>(), $"{kind} has incomplete runtime bindings.");
                return asset;
            }).ToArray();
        }

        static void VerifyAssets(GameObject[] prefabs)
        {
            (int kind, string action, string signal, int frame)[] markers =
            {
                (0, "Punch", "damage", 10), (0, "MovePunch", "damage", 10),
                (1, "HeavySlam", "damage", 14),
                (2, "Fire", "projectile_spawn", 9), (2, "MoveFire", "projectile_spawn", 9),
                (2, "Reload", "reload_done", 13), (2, "MoveReload", "reload_done", 13),
                (3, "Attack", "damage", 13), (3, "MoveAttack", "damage", 13)
            };
            for (int kind = 0; kind < prefabs.Length; kind++)
            {
                var actor = prefabs[kind].GetComponentInChildren<DirectionalActor>();
                var clips = actor.animator.runtimeAnimatorController.animationClips.ToDictionary(clip => clip.name);
                Require(actor.character == Art[kind], $"{Kinds[kind]} uses the wrong directional artwork.");
                foreach (string action in actor.actions)
                foreach (Direction8 direction in Directions)
                {
                    Require(clips.TryGetValue($"{action}_{direction}", out var clip), $"{Kinds[kind]} lacks {action}_{direction}.");
                    report.directionalClips++;
                    foreach (var wanted in markers.Where(item => item.kind == kind && item.action == action))
                    {
                        var hits = AnimationUtility.GetAnimationEvents(clip)
                            .Where(item => DirectionalActor.CanonicalSignal(item.stringParameter) == wanted.signal).ToArray();
                        Require(hits.Length == 1 && hits[0].intParameter == wanted.frame &&
                            Mathf.Abs(hits[0].time - (wanted.frame - 1) / clip.frameRate) < Tolerance,
                            $"{clip.name} has an absent, duplicate or incorrectly timed {wanted.signal} marker.");
                        report.verifiedEventMarkers++;
                    }
                }
            }
            Require(report.directionalClips == 288 && report.verifiedEventMarkers == 72,
                $"Unexpected enemy animation matrix: {report.directionalClips} clips, {report.verifiedEventMarkers} event markers.");
        }

        static Arena CreateArena(GameObject[] prefabs)
        {
            Scene scene = SceneManager.CreateScene("Stage 4 isolated physics fixtures");
            SceneManager.SetActiveScene(scene);
            // A clear-only camera keeps Game View refreshing during deterministic physics-only trials.
            var camera = new GameObject("Stage 4 fixture clear-only camera").AddComponent<Camera>();
            camera.cullingMask = 0;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.06f, 0.09f, 0.13f);
            var edge = new GameObject("Walkable courtyard boundary").AddComponent<EdgeCollider2D>();
            edge.points = new[] { new Vector2(-13, -8), new Vector2(13, -8), new Vector2(13, 8), new Vector2(-13, 8), new Vector2(-13, -8) };
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(OrbiPrefabPath);
            Require(playerPrefab, "The game Orbi prefab is missing.");
            var player = Object.Instantiate(playerPrefab, Vector3.zero, Quaternion.identity).GetComponent<OrbiWalker>();
            Physics2D.SyncTransforms();
            return BindArena(scene, player, prefabs);
        }

        static Arena BindArena(Scene scene, OrbiWalker player, GameObject[] prefabs)
        {
            Require(player && player.GetComponent<Health>() && player.GetComponent<Rigidbody2D>(), "Orbi bindings are missing.");
            player.KeyboardMouseInput = false;
            player.SetMovement(Vector2.zero);
            return new Arena
            {
                scene = scene, player = player, prefabs = prefabs, health = player.GetComponent<Health>(),
                body = player.GetComponent<Rigidbody2D>(), actor = player.GetComponentInChildren<DirectionalActor>(),
                driver = player.GetComponentInChildren<OrbiAnimationDriver>()
            };
        }

        static IEnumerable<object> VerifyPursuit(Arena arena)
        {
            for (int kind = 0; kind < Kinds.Length; kind++)
            foreach (Direction8 direction in Directions)
            {
                Vector2 heading = EnemyBrain.DirectionVector(direction);
                var enemy = arena.Spawn(kind, -heading * 3);
                float distance = kind switch
                {
                    2 => enemy.Settings.attackRange + 0.8f,
                    3 => enemy.Settings.detectionRadius - 0.30f,
                    _ => 4.4f
                };
                Require(distance <= enemy.Settings.detectionRadius, $"{Kinds[kind]} cannot detect a target outside attack range with these settings.");
                arena.PlacePlayer(enemy.Position + heading * distance);
                yield return null;
                Require(Approximately(enemy.Health.MaxHealth, StartingHealth[kind]) && Approximately(enemy.Settings.damage, Damage[kind]) &&
                    Approximately(enemy.Settings.attackInterval, AttackInterval[kind]) &&
                    Approximately(enemy.Settings.moveSpeed, arena.player.speed * SpeedRatio[kind]), $"{Kinds[kind]} uses a different balance profile.");

                string move = kind == 3 ? "Move" : "Walk";
                float initialDistance = enemy.TargetDistance;
                foreach (object frame in Until(() => enemy.Target == arena.player.transform && enemy.HasTarget &&
                    enemy.Actor.CurrentAction == move && enemy.Actor.Facing == direction && Vector2.Dot(enemy.Motor.Velocity, heading) > 0.1f,
                    $"{Kinds[kind]} failed to pursue {direction}", 5f)) yield return frame;
                yield return null;
                Require(enemy.Actor.artwork.sprite && enemy.Actor.artwork.sprite.name.StartsWith(move + "_" + direction + "_", StringComparison.Ordinal) &&
                    !enemy.Actor.artwork.flipX && !enemy.Actor.artwork.flipY, $"{Kinds[kind]} did not display its actual {direction} locomotion sprite.");
                Require(enemy.TargetDistance <= initialDistance + 0.1f, $"{Kinds[kind]} moved away while pursuing {direction}.");
                report.pursuitDirections++;
                foreach (object frame in arena.Clear()) yield return frame;
            }
        }

        static IEnumerable<object> VerifyNavigation(Arena arena)
        {
            var wall = arena.Wall(Vector2.zero, new Vector2(0.65f, 2.6f));
            var infantry = arena.Spawn(0, new Vector2(-2.8f, 0f));
            arena.PlacePlayer(new Vector2(-2.8f, 2.55f));
            foreach (object frame in Until(() => infantry.HasTarget && infantry.State == EnemyState.Chase,
                "Infantry never observed the initially visible player.", 4f)) yield return frame;
            arena.PlacePlayer(new Vector2(3f, 0));
            Require(!infantry.Motor.HasLineOfSight(arena.player.transform.position), "Navigation obstacle did not obstruct the direct route.");
            Require(!infantry.Motor.IsWalkable(new Vector2(13.4f, 0)), "Navigation accepts a point outside the closed courtyard boundary.");
            float started = Time.time;
            float farthestY = 0;
            int greatestPathLength = 0;
            while (infantry.Position.x < 0.8f && Time.time - started < 9f)
            {
                Require(!wall.OverlapPoint(infantry.Position), "Infantry passed through the solid obstacle.");
                farthestY = Mathf.Max(farthestY, Mathf.Abs(infantry.Position.y));
                greatestPathLength = Mathf.Max(greatestPathLength, infantry.Motor.Path.Count);
                yield return null;
            }
            Require(infantry.Position.x >= 0.8f && farthestY > 1.2f && greatestPathLength > 0,
                $"Route did not go around the obstacle. Reached {infantry.Position}, |y| {farthestY:F2}, route nodes {greatestPathLength}.");
        }

        static IEnumerable<object> VerifyInfantry(Arena arena)
        {
            var infantry = arena.Spawn(0, Vector2.zero);
            arena.PlacePlayer(Vector2.up * 0.85f);
            int damageSignals = 0;
            int received = 0;
            infantry.Actor.AnimationSignal += signal => { if (signal == "damage") damageSignals++; };
            arena.health.Damaged += CountHit;
            try
            {
                foreach (object frame in Until(() => infantry.State == EnemyState.Activate, "Close infantry did not activate.", 3f)) yield return frame;
                foreach (object frame in For(0.15f)) yield return frame;
                Require(received == 0, "Infantry caused damage on proximity during Activate.");
                foreach (object frame in Until(() => infantry.State == EnemyState.Attack, "Infantry never entered its attack.", 4f)) yield return frame;
                Require(infantry.Actor.CurrentAction is "Punch" or "MovePunch" && received == 0,
                    "Infantry damaged Orbi before the punch's animation event.");
                foreach (object frame in Until(() => damageSignals == 1 && received == 1, "The first punch event did not hit exactly once.", 2f)) yield return frame;
                report.infantryHit = arena.health.MaxHealth - arena.health.CurrentHealth;
                Require(Approximately(report.infantryHit, 10f), "Infantry's successful punch did not do 10 HP damage.");
                infantry.Actor.OnAnimationSignal("damage");
                foreach (object frame in For(0.1f)) yield return frame;
                Require(damageSignals == 1 && received == 1, "Replaying the marker produced another melee hit.");
                foreach (object frame in Until(() => infantry.State != EnemyState.Attack, "Infantry never finished the first punch.", 2f)) yield return frame;
                foreach (object frame in Until(() => infantry.State == EnemyState.Attack, "Infantry never started a second punch.", 4f)) yield return frame;
                Direction8 facing = infantry.Actor.Facing;
                Vector2 beforeDodge = infantry.LockedForward;
                arena.PlacePlayer(infantry.Position - beforeDodge * (infantry.Settings.attackRange + 1.1f));
                foreach (object frame in Until(() => damageSignals == 2, "The second punch marker never arrived.", 2f)) yield return frame;
                Require(received == 1 && infantry.Actor.Facing == facing, "A dodged punch hit or reversed direction after its windup committed.");
            }
            finally { if (arena.health) arena.health.Damaged -= CountHit; }
            void CountHit(Health _) => received++;
        }

        static IEnumerable<object> VerifyGuard(Arena arena)
        {
            var guard = (GuardBrain)arena.Spawn(1, Vector2.zero);
            arena.PlacePlayer(Vector2.up * 3);
            foreach (object frame in Until(() => guard.IsBlocking && guard.State is EnemyState.GuardHold or EnemyState.GuardWalk,
                "Guard did not enter a sustained blocking stance.", 5f)) yield return frame;
            float health = guard.Health.CurrentHealth;
            Require(guard.Health.TryDamage(20f, guard.Position + guard.Forward * 2), "The guard's frontal hit was unexpectedly discarded.");
            report.guardFrontHit = health - guard.Health.CurrentHealth;
            Require(Approximately(report.guardFrontHit, 6f) && guard.IsBlocking, "Frontal block did not reduce 20 damage by 70% or broke immediately.");
            foreach (object frame in For(guard.Health.InvulnerabilityDuration + 0.06f)) yield return frame;
            Require(guard.IsBlocking, "Guard stance finished before the rear comparison hit.");
            health = guard.Health.CurrentHealth;
            Require(guard.Health.TryDamage(20f, guard.Position - guard.Forward * 2), "Rear hit was discarded.");
            report.guardRearHit = health - guard.Health.CurrentHealth;
            Require(Approximately(report.guardRearHit, 20f), "A rear hit was incorrectly reduced by front block.");
            foreach (object frame in arena.Clear()) yield return frame;

            guard = (GuardBrain)arena.Spawn(1, Vector2.zero);
            arena.PlacePlayer(Vector2.up * 1.02f);
            int markers = 0;
            guard.Actor.AnimationSignal += signal => { if (signal == "damage") markers++; };
            foreach (object frame in Until(() => guard.State == EnemyState.Attack && guard.Actor.CurrentAction == "HeavySlam",
                "Guard never committed its HeavySlam.", 6f)) yield return frame;
            Require(Approximately(arena.health.CurrentHealth, arena.health.MaxHealth), "Heavy slam did damage before the slam marker.");
            Require(guard.GetComponentsInChildren<LineRenderer>().Any(item => item.enabled && item.positionCount >= 24),
                "Guard committed HeavySlam without a live ground warning.");
            foreach (object frame in Until(() => markers == 1, "The guard's frame 14 marker never arrived.", 2f)) yield return frame;
            report.guardSlamHit = arena.health.MaxHealth - arena.health.CurrentHealth;
            Require(Approximately(report.guardSlamHit, 25f), "Guard's HeavySlam did not do 25 HP damage in range.");
            foreach (object frame in Until(() => guard.State == EnemyState.Recovery, "Guard skipped the vulnerable recovery window.", 2f)) yield return frame;
            Require(!guard.IsBlocking, "Guard is still protected during heavy attack recovery.");
        }

        static IEnumerable<object> VerifyShooter(Arena arena)
        {
            var shooter = (ShooterBrain)arena.Spawn(2, new Vector2(-3.6f, 0f));
            arena.PlacePlayer(Vector2.zero);
            var shots = new List<(SnowballProjectile projectile, float time, float muzzleError)>();
            int reloads = 0;
            shooter.ProjectileFired += shot =>
            {
                Vector2 muzzle = shooter.MuzzlePosition(shooter.Actor.Facing, shooter.Actor.CurrentAction == "MoveFire");
                shots.Add((shot, Time.time, Vector2.Distance(shot.transform.position, muzzle)));
            };
            shooter.Reloaded += _ => reloads++;
            foreach (object frame in Until(() => shooter.State == EnemyState.Aim && shooter.Actor.CurrentAction == "Aim",
                "The shooter did not enter a stationary aim stance.", 6f)) yield return frame;
            Require(shots.Count == 0, "Shooter launched a projectile before aiming.");
            foreach (object frame in Until(() => shots.Count > 0, "The shooter did not create a projectile on Fire.", 4f)) yield return frame;
            SnowballProjectile first = shots[0].projectile;
            var orbiPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SnowballPrefabPath);
            Require(first && first.Owner == shooter.transform && !shooter.IsLoaded &&
                first.Renderer.sprite != orbiPrefab.GetComponent<SnowballProjectile>().Renderer.sprite,
                "The shooter used Orbi's visual snowball, retained its loaded shot or did not own the projectile.");
            Require(shots[0].muzzleError < 0.12f,
                "The first shooter projectile did not originate near the gun muzzle.");
            shooter.Actor.OnAnimationSignal("projectile_spawn");
            foreach (object frame in Until(() => arena.health.CurrentHealth < arena.health.MaxHealth,
                "The shooter projectile did not hit Orbi.", 2f)) yield return frame;
            report.shooterHit = arena.health.MaxHealth - arena.health.CurrentHealth;
            Require(Approximately(report.shooterHit, 15f) && shots.Count == 1, "The first shot did not apply single 15 HP damage.");
            foreach (object frame in Until(() => reloads == 1 && shooter.IsLoaded,
                "Shooter failed to reload after its first shot.", 4f)) yield return frame;
            Require(shooter.State == EnemyState.Reload || shooter.State == EnemyState.Recovery,
                "A shot was reloaded outside the Reload cycle.");
            foreach (object frame in Until(() => shots.Count == 2, "The shooter did not fire again after its reload.", 5f)) yield return frame;
            report.shooterFireInterval = shots[1].time - shots[0].time;
            Require(report.shooterFireInterval >= shooter.Settings.attackInterval - Tolerance && reloads == 1,
                "Shooter fired twice without the required cooldown and reload cycle.");
        }

        static IEnumerable<object> VerifyShooterWall(Arena arena)
        {
            arena.Wall(Vector2.zero, new Vector2(0.3f, 7f));
            var shooter = (ShooterBrain)arena.Spawn(2, new Vector2(-2.2f, 0));
            arena.PlacePlayer(new Vector2(2.2f, 0));
            int throughWalls = 0;
            shooter.ProjectileFired += _ => throughWalls++;
            foreach (object frame in For(2.7f)) yield return frame;
            Require(!shooter.TargetVisible && throughWalls == 0 && Approximately(arena.health.CurrentHealth, arena.health.MaxHealth),
                "A solid wall did not prevent targeting and shooting.");
            foreach (object frame in arena.Clear()) yield return frame;

            shooter = (ShooterBrain)arena.Spawn(2, new Vector2(-3.8f, 0));
            arena.PlacePlayer(Vector2.zero);
            SnowballProjectile projectile = null;
            shooter.ProjectileFired += shot => projectile = shot;
            foreach (object frame in Until(() => projectile != null, "Shooter did not fire in the initially clear lane.", 6f)) yield return frame;
            Vector2 location = projectile.transform.position;
            var wall = arena.Wall(location + projectile.Direction * 0.75f, new Vector2(0.16f, 2.4f));
            Collider2D impacted = null;
            projectile.Impacted += (_, collider) => impacted = collider;
            foreach (object frame in Until(() => projectile == null,
                "A wall inserted into the live projectile path did not stop it.", 2f)) yield return frame;
            Require(impacted == wall && Approximately(arena.health.CurrentHealth, arena.health.MaxHealth),
                "The live shooter projectile did not impact the solid wall or it reached Orbi anyway.");
        }

        static IEnumerable<object> VerifySnowman(Arena arena)
        {
            arena.PlacePlayer(new Vector2(9f, 0));
            var snowman = (SnowmanBrain)arena.Spawn(3, Vector2.zero);
            foreach (object frame in Until(() => snowman.State == EnemyState.Hidden,
                "Snowman did not start in its Hidden state.", 2f)) yield return frame;
            Require(!snowman.Actor.artwork.enabled && snowman.GetComponentsInChildren<SpriteRenderer>(true)
                .Any(renderer => renderer != snowman.Actor.artwork && renderer.enabled && renderer.sprite),
                "The snowman is not showing its separate approved camouflage sprite.");
            arena.PlacePlayer(Vector2.up * 0.82f);
            foreach (object frame in Until(() => snowman.State == EnemyState.Activate, "The snowman did not awaken on approach.", 3f)) yield return frame;
            Require(snowman.Actor.artwork.enabled && snowman.Actor.CurrentAction == "Activate", "Awakening did not restore the animated artwork.");
            while (snowman.State == EnemyState.Activate)
            {
                Require(Approximately(arena.health.CurrentHealth, arena.health.MaxHealth), "Snowman attacked during awakening.");
                yield return null;
            }
            foreach (object frame in Until(() => arena.health.CurrentHealth < arena.health.MaxHealth, "Awakened snowman never hit within melee range.", 5f)) yield return frame;
            report.snowmanHit = arena.health.MaxHealth - arena.health.CurrentHealth;
            Require(Approximately(report.snowmanHit, 20f), "The snowman's first real attack did not do 20 HP damage.");
            foreach (object frame in arena.Clear()) yield return frame;

            arena.PlacePlayer(new Vector2(9f, 0));
            snowman = (SnowmanBrain)arena.Spawn(3, Vector2.zero);
            foreach (object frame in Until(() => snowman.State == EnemyState.Hidden, "Second snowman did not start hidden.", 2f)) yield return frame;
            Require(snowman.Health.TryDamage(3f, arena.player.transform.position) && snowman.State == EnemyState.Activate,
                "Damaging a disguised snowman outside its detection radius did not activate it.");
        }

        static IEnumerable<object> VerifyEnemyDeaths(Arena arena)
        {
            var projectile = AssetDatabase.LoadAssetAtPath<GameObject>(SnowballPrefabPath).GetComponent<SnowballProjectile>();
            var settings = AssetDatabase.LoadAssetAtPath<SnowballSettings>(SnowballSettingsPath);
            Require(projectile && settings, "Orbi's playable snowball assets disappeared.");
            for (int kind = 0; kind < Kinds.Length; kind++)
            {
                arena.PlacePlayer(Vector2.right * 6f);
                var enemy = arena.Spawn(kind, Vector2.zero);
                EnemyBrain damaged = null;
                int deaths = 0;
                CombatEvents.EnemyDamaged += OnDamaged;
                CombatEvents.EnemyKilled += OnKilled;
                try
                {
                    yield return null;
                    Require(enemy.transform.Find("Health bar fill") == null, $"{Kinds[kind]} displayed an HP bar before receiving damage.");
                    var hitbox = enemy.transform.Find("Combat hitbox")?.GetComponent<Collider2D>();
                    Require(hitbox, $"{Kinds[kind]} is missing its art-aligned projectile target.");
                    Vector2 point = hitbox.bounds.center;
                    var snowball = Object.Instantiate(projectile, point + Vector2.right * 1.25f, Quaternion.identity);
                    snowball.Launch(arena.player.transform, Vector2.left, settings, arena.actor);
                    foreach (object frame in Until(() => !snowball, $"Orbi's snowball did not leave the fixture.", 2f)) yield return frame;
                    Require(damaged == enemy && Approximately(enemy.Health.MaxHealth - enemy.Health.CurrentHealth, settings.damage),
                        $"Orbi's ordinary snowball did not apply its standard damage to {Kinds[kind]}.");
                    Require(enemy.transform.Find("Health bar fill")?.GetComponent<SpriteRenderer>() is { enabled: true },
                        $"{Kinds[kind]} did not draw its HP bar after the first hit.");
                    report.snowballVictims++;
                    foreach (object frame in For(enemy.Health.InvulnerabilityDuration + 0.08f)) yield return frame;
                    Require(enemy.Health.TryDamage(enemy.Health.MaxHealth + 1f, enemy.Position - enemy.Forward * 2f) &&
                        enemy.Health.IsDead && deaths == 1 && enemy.State == EnemyState.Death && enemy.Actor.CurrentAction == "Death",
                        $"{Kinds[kind]} did not die exactly once or emit the shared death event.");
                    Require(!enemy.Motor.enabled && enemy.GetComponentsInChildren<Collider2D>().All(collider => !collider.enabled) &&
                        !enemy.Health.TryDamage(10f), $"{Kinds[kind]}'s corpse still moves or receives damage.");
                    foreach (object frame in Until(() => enemy.Actor.NormalizedTime >= 0.995f,
                        $"{Kinds[kind]}'s death animation did not reach the final pose.", 4f)) yield return frame;
                    Sprite finalPose = enemy.Actor.artwork.sprite;
                    foreach (object frame in For(0.2f)) yield return frame;
                    Require(enemy && finalPose && enemy.Actor.artwork.sprite == finalPose && enemy.State == EnemyState.Death,
                        $"{Kinds[kind]} returned to locomotion or left the final pose after death.");
                    report.enemyDeaths++;
                }
                finally
                {
                    CombatEvents.EnemyDamaged -= OnDamaged;
                    CombatEvents.EnemyKilled -= OnKilled;
                }
                foreach (object frame in arena.Clear()) yield return frame;
                void OnDamaged(EnemyBrain who) { if (who == enemy) damaged = who; }
                void OnKilled(EnemyBrain who) { if (who == enemy) deaths++; }
            }
        }

        static IEnumerable<object> VerifyPlayerDeath(Arena arena)
        {
            arena.PlacePlayer(Vector2.zero);
            float lethalAfterOneShot = 10f;
            Require(arena.health.TryDamage(arena.health.MaxHealth - lethalAfterOneShot), "Could not prepare Orbi for the real enemy death check.");
            var shooter = (ShooterBrain)arena.Spawn(2, new Vector2(-3.7f, 0f));
            int playerDeaths = 0;
            int playerDamage = 0;
            int shots = 0;
            shooter.ProjectileFired += _ => shots++;
            CombatEvents.PlayerDied += OnDeath;
            CombatEvents.PlayerDamaged += OnDamage;
            try
            {
                foreach (object frame in Until(() => arena.health.IsDead,
                    "A real enemy projectile did not deal the last 10 HP to Orbi.", 6f)) yield return frame;
                Require(shots == 1 && playerDeaths == 1 && playerDamage == 1 && arena.driver.CurrentAction == "Death" &&
                    !arena.player.enabled && !arena.health.TryDamage(15f), "Player death did not disable control or report exactly one event.");
            }
            finally
            {
                CombatEvents.PlayerDied -= OnDeath;
                CombatEvents.PlayerDamaged -= OnDamage;
            }
            void OnDeath(Health who) { if (who == arena.health) playerDeaths++; }
            void OnDamage(Health who) { if (who == arena.health) playerDamage++; }
        }

        static IEnumerable<object> VerifyGroup(Arena arena)
        {
            arena.PlacePlayer(new Vector2(0, -2.2f));
            SpawnGroup(arena, 8);
            arena.health.Damaged += Stabilize;
            try
            {
                foreach (object frame in WatchGroup(arena)) yield return frame;
            }
            finally { arena.health.Damaged -= Stabilize; }
            void Stabilize(Health who) => who.TryHeal(who.MaxHealth);
        }

        static IEnumerable<object> WatchGroup(Arena arena)
        {
            var contributors = new HashSet<EnemyBrain>();
            Vector2 startingPlayerPosition = arena.body.position;
            float minimum = float.PositiveInfinity;
            float stopAt = Time.time + 7f;
            float firstMovement = Time.time + 0.35f;
            while (Time.time < stopAt && !arena.health.IsDead)
            {
                int simultaneous = 0;
                foreach (var enemy in arena.enemies)
                {
                    if (enemy.State == EnemyState.Attack)
                    {
                        simultaneous++;
                        contributors.Add(enemy);
                    }
                }
                if (Time.time > firstMovement)
                for (int a = 0; a < arena.enemies.Count; a++)
                for (int b = a + 1; b < arena.enemies.Count; b++)
                    minimum = Mathf.Min(minimum, Vector2.Distance(arena.enemies[a].Position, arena.enemies[b].Position));
                report.maximumGroupAttackers = Mathf.Max(report.maximumGroupAttackers, simultaneous);
                if (contributors.Count >= 2 && report.captures.Count == 0)
                {
                    var camera = Object.FindObjectsByType<Camera>().FirstOrDefault(item => item.gameObject.scene == arena.scene && item.enabled);
                    if (camera) report.captures.Add(Capture(camera, "Stage4-WinterCourt-Group.png"));
                }
                yield return null;
            }
            report.minimumGroupSpacing = minimum;
            Require(Vector2.Distance(startingPlayerPosition, arena.body.position) < 0.12f,
                "The inactive movement input player was physically pushed during the mixed fight.");
            Require(contributors.Count >= 2 && report.maximumGroupAttackers is >= 1 and <= 3 && minimum > 0.1f,
                $"Group check got {contributors.Count} attackers, {report.maximumGroupAttackers} simultaneous and {minimum:F2} spacing.");
        }

        static IEnumerable<object> VerifyPerformance(Arena arena)
        {
            Require(!arena.health.IsDead, "The performance fixture needs a live Orbi.");
            var camera = Object.FindObjectsByType<Camera>().SingleOrDefault(item => item.gameObject.scene == arena.scene &&
                item.isActiveAndEnabled && item.cameraType == CameraType.Game && item.targetTexture == null);
            Require(camera, "The performance fixture needs the real enabled WinterCourt game camera.");
            Time.captureDeltaTime = 0f;
            arena.health.Damaged += Stabilize;
            try
            {
                foreach (int count in PerfCounts)
                {
                    foreach (object frame in arena.Clear()) yield return frame;
                    arena.PlacePlayer(new Vector2(0f, -2.2f));
                    SpawnGroup(arena, count);
                    // Heal Orbi between hits to keep the benchmark running for the full sample.
                    double ready = EditorApplication.timeSinceStartup + 2.0;
                    while (EditorApplication.timeSinceStartup < ready) yield return null;

                    double start = EditorApplication.timeSinceStartup;
                    double prior = start;
                    var durations = new List<double>(640);
                    var renderDurations = new List<double>(640);
                    double previousRender = -1;
                    int lastRenderedFrame = -1;
                    int renderedFrames = 0;
                    int focusedRenderFrames = 0;
                    double now;
                    Camera.onPostRender += TrackCameraRender;
                    try
                    {
                        do
                        {
                            yield return null;
                            now = EditorApplication.timeSinceStartup;
                            durations.Add((now - prior) * 1000.0);
                            prior = now;
                        } while (now - start < 4.0);
                    }
                    finally
                    {
                        Camera.onPostRender -= TrackCameraRender;
                    }
                    bool cameraSampleValid = renderDurations.Count > 0 && camera.pixelWidth > 0 && camera.pixelHeight > 0;
                    report.performance.Add(new FrameSample
                    {
                        enemies = count, frames = durations.Count, seconds = now - start,
                        fps = durations.Count / (now - start), p95FrameMs = Percentile95(durations),
                        maximumFrameMs = durations[durations.Count - 1], width = Screen.width, height = Screen.height,
                        vSync = QualitySettings.vSyncCount, targetFrameRate = Application.targetFrameRate,
                        activeEnemies = arena.enemies.Count(enemy => enemy.gameObject.activeInHierarchy && !enemy.Health.IsDead),
                        cameraName = camera.name, cameraWidth = camera.pixelWidth, cameraHeight = camera.pixelHeight,
                        cameraSampleValid = cameraSampleValid, renderedFrames = renderedFrames,
                        focusedRenderFrames = focusedRenderFrames,
                        renderFps = cameraSampleValid ? renderedFrames / (now - start) : 0,
                        p95RenderFrameMs = cameraSampleValid ? Percentile95(renderDurations) : 0
                    });

                    void TrackCameraRender(Camera rendered)
                    {
                        if (rendered != camera || camera.targetTexture != null || Time.frameCount == lastRenderedFrame) return;
                        lastRenderedFrame = Time.frameCount;
                        double renderedAt = EditorApplication.timeSinceStartup;
                        if (previousRender >= 0) renderDurations.Add((renderedAt - previousRender) * 1000.0);
                        previousRender = renderedAt;
                        renderedFrames++;
                        if (Application.isFocused) focusedRenderFrames++;
                    }
                }
                report.cameraPerformanceSamplesValid = report.performance.Count == PerfCounts.Length &&
                    report.performance.All(sample => sample.cameraSampleValid);
            }
            finally
            {
                arena.health.Damaged -= Stabilize;
                Time.captureDeltaTime = FixtureFrameStep;
            }
            void Stabilize(Health who) => who.TryHeal(who.MaxHealth);
        }

        static double Percentile95(List<double> measurements)
        {
            measurements.Sort();
            int percentile = Mathf.Clamp(Mathf.CeilToInt(measurements.Count * 0.95f) - 1, 0, measurements.Count - 1);
            return measurements[percentile];
        }

        static void SpawnGroup(Arena arena, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2f * Mathf.PI / count;
                // An ellipse leaves the existing light fixtures, north and south walls undisturbed.
                Vector2 point = new Vector2(Mathf.Cos(angle) * 5f, -2.2f + Mathf.Sin(angle) * 2.6f);
                arena.Spawn(i % Kinds.Length, point);
            }
        }

        static string Capture(Camera camera, string filename)
        {
            string folder = ReportFolder();
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, filename);
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            const int width = 1280;
            const int height = 720;
            var render = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var data = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = render;
                camera.Render();
                RenderTexture.active = render;
                data.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                data.Apply();
                File.WriteAllBytes(path, data.EncodeToPNG());
                return path;
            }
            finally
            {
                camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(render);
                Object.Destroy(data);
            }
        }

        static IEnumerable<object> Until(Func<bool> condition, string message, float seconds)
        {
            float deadlineAt = Time.time + seconds;
            while (!condition() && Time.time < deadlineAt) yield return null;
            Require(condition(), message);
        }

        static IEnumerable<object> For(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        static bool Approximately(float a, float b) => Mathf.Abs(a - b) < Tolerance;
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}

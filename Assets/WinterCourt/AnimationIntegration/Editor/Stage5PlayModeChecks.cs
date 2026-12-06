using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtCombat;
using WinterCourtAudio;
using Object = UnityEngine.Object;

namespace WinterCourtAnimation
{
    [InitializeOnLoad]
    public static class Stage5PlayModeChecks
    {
        const string Session = "WinterCourt.Stage5Verification.";
        const string EncounterPath = "Assets/WinterCourt/Scenes/Atlas/FrozenMine.unity";
        const string KingPath = "Assets/WinterCourt/Combat/Boss/Prefabs/NutcrackerKing.prefab";
        const string OrbiPath = "Assets/WinterCourt/Orbi/Orbi.prefab";
        const float FrameStep = 1f / 30f;
        static readonly Direction8[] Directions = (Direction8[])Enum.GetValues(typeof(Direction8));
        static readonly string[] Actions =
            { "Activate", "Idle", "Walk", "Punch", "GroundSlam", "RangedShot", "Hit", "Death", "PhaseShift", "Stagger" };

        [Serializable]
        sealed class Report
        {
            public string unity = Application.unityVersion;
            public string mode = "Unity Editor Play Mode, fixed 1/30 simulation step";
            public string scene = EncounterPath;
            public string prefab = KingPath;
            public int directionalClips;
            public int directionalStatesDisplayed;
            public int contactMarkers;
            public int liveTargetDirections;
            public float punchDamage;
            public float slamDamage;
            public float rangedDamage;
            public float phaseTransitionHealth;
            public float bossWallMinimumClearance;
            public float bossWallDetour;
            public int bossWallMaxWaypoints;
            public int maxLivingReinforcements;
            public int totalReinforcements;
            public int boundAudioCues;
            public int maxSimultaneousVoices;
            public int maxRepeatedVoices;
            public int settledMusicTransitions;
            public List<string> verifiedGameplayAudioCues = new List<string>();
            public List<Fight> fights = new List<Fight>();
            public List<string> passed = new List<string>();
            public List<string> warnings = new List<string>();
            public List<string> errors = new List<string>();
        }

        [Serializable]
        sealed class Fight
        {
            public string loadout;
            public string outcome;
            public float gameplaySeconds;
            public float editorWallClockSeconds;
            public float playerHealth;
            public float bossHealth;
            public float configuredDamagePerSnowball;
            public int spawnedSnowballs;
            public int bossDamageEvents;
            public int playerDamageEvents;
            public int reinforcementCount;
        }

        sealed class Arena
        {
            public Scene scene;
            public OrbiWalker player;
            public Health health;
            public Rigidbody2D body;
            public OrbiAnimationDriver driver;
            public OrbiSnowballThrower thrower;
            public GameObject kingPrefab;
            public KingBrain king;
            public KingAttacks attacks;

            public void PlacePlayer(Vector2 point)
            {
                player.SetMovement(Vector2.zero);
                body.position = point;
                body.linearVelocity = Vector2.zero;
                player.transform.position = point;
                Physics2D.SyncTransforms();
            }

            public void SpawnKing(Vector2 playerPoint)
            {
                PlacePlayer(playerPoint);
                king = Object.Instantiate(kingPrefab, Vector3.zero, Quaternion.identity).GetComponent<KingBrain>();
                attacks = king.GetComponent<KingAttacks>();
                Require(king.gameObject.scene == scene && attacks, "The boss fixture lacks its gameplay bindings.");
                Physics2D.SyncTransforms();
            }

            public Collider2D Wall(Vector2 center, Vector2 size)
            {
                var wall = new GameObject("Stage 5 verification wall");
                wall.transform.position = center;
                var collider = wall.AddComponent<BoxCollider2D>();
                collider.size = size;
                Physics2D.SyncTransforms();
                king.Motor.RefreshNavigation();
                return collider;
            }
        }

        static Report report;
        static GameAudio recordedAudio;
        static HashSet<string> heardCues = new HashSet<string>(StringComparer.Ordinal);
        static IEnumerator<object> work;
        static int lastFrame;
        static double deadline;
        static float previousCaptureStep;
        static float previousTimeScale;
        static bool previousRunInBackground;

        static Stage5PlayModeChecks() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        [MenuItem("WinterCourt/Combat/Run Stage 5 boss verification")]
        public static void Run() => Start(entryOnly: false);

        [MenuItem("WinterCourt/Combat/Verify FrozenMine entry")]
        public static void RunEntry() => Start(entryOnly: true);

        static void Start(bool entryOnly)
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play Mode before running Stage 5.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (entryOnly) EditorSceneManager.OpenScene(EncounterPath, OpenSceneMode.Single);
            var start = AssetDatabase.LoadAssetAtPath<SceneAsset>(EncounterPath);
            Require(start, $"Boss encounter scene is missing: {EncounterPath}.");
            SessionState.SetString(Session + "previousStart", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetBool(Session + "active", true);
            SessionState.SetBool(Session + "entryOnly", entryOnly);
            SessionState.SetBool(Session + "passed", false);
            EditorSceneManager.playModeStartScene = start;
            EditorApplication.isPlaying = true;
        }

        public static void RunBatch() => Run();

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Session + "active", false)) return;
            switch (state)
            {
                case PlayModeStateChange.EnteredPlayMode:
                    report = new Report();
                    work = Verify().GetEnumerator();
                    lastFrame = Time.frameCount;
                    deadline = EditorApplication.timeSinceStartup + 600;
                    previousCaptureStep = Time.captureDeltaTime;
                    previousTimeScale = Time.timeScale;
                    previousRunInBackground = Application.runInBackground;
                    Time.captureDeltaTime = FrameStep;
                    Time.timeScale = 1;
                    Application.runInBackground = true;
                    Application.logMessageReceived += RecordLog;
                    EditorApplication.update += Tick;
                    break;
                case PlayModeStateChange.ExitingPlayMode:
                    if (work != null) Finish("Play Mode was stopped before Stage 5 verification finished.");
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    string previous = SessionState.GetString(Session + "previousStart", "");
                    EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous)
                        ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
                    bool passed = SessionState.GetBool(Session + "passed", false);
                    SessionState.EraseString(Session + "previousStart");
                    SessionState.EraseBool(Session + "passed");
                    SessionState.EraseBool(Session + "active");
                    SessionState.EraseBool(Session + "entryOnly");
                    if (Application.isBatchMode) EditorApplication.Exit(passed ? 0 : 1);
                    break;
            }
        }

        static void Tick()
        {
            string failure = null;
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "Stage 5 verification exceeded ten real minutes.");
                if (lastFrame == Time.frameCount)
                {
                    EditorApplication.QueuePlayerLoopUpdate();
                    return;
                }
                lastFrame = Time.frameCount;
                if (work.MoveNext()) return;
            }
            catch (Exception exception) { failure = exception.ToString(); }

            Finish(failure);
            EditorApplication.isPlaying = false;
        }

        static void Finish(string failure)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= RecordLog;
            Time.captureDeltaTime = previousCaptureStep;
            Time.timeScale = previousTimeScale;
            Application.runInBackground = previousRunInBackground;
            if (recordedAudio) recordedAudio.CuePlayed -= RecordCue;
            report.verifiedGameplayAudioCues = heardCues.OrderBy(cue => cue).ToList();
            recordedAudio = null;
            work.Dispose();
            work = null;
            if (failure != null) report.errors.Add(failure);
            string output = Environment.GetEnvironmentVariable("WCA_REPORT_ROOT");
            if (string.IsNullOrWhiteSpace(output)) output = Directory.GetParent(Application.dataPath).FullName;
            Directory.CreateDirectory(output);
            string path = Path.Combine(output, SessionState.GetBool(Session + "entryOnly", false)
                ? "Stage5EntryPlayMode.json" : "Stage5PlayMode.json");
            File.WriteAllText(path, JsonUtility.ToJson(report, true));
            bool passed = report.errors.Count == 0;
            SessionState.SetBool(Session + "passed", passed);
            if (passed) Debug.Log($"Stage 5 passed {report.passed.Count} checks. {path}");
            else Debug.LogError($"Stage 5 reported {report.errors.Count} errors. {path}\n{string.Join("\n", report.errors)}");
        }

        static void RecordLog(string message, string stack, LogType type)
        {
            if (type == LogType.Warning && !report.warnings.Contains(message)) report.warnings.Add(message);
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                report.errors.Add(string.IsNullOrEmpty(stack) ? message : message + "\n" + stack);
        }

        static void RecordCue(string cue, AudioBus _) => heardCues.Add(cue);

        static IEnumerable<object> Verify()
        {
            yield return null;
            heardCues.Clear();
            recordedAudio = GameAudio.Instance;
            if (recordedAudio)
            {
                recordedAudio.CuePlayed += RecordCue;
                report.boundAudioCues = recordedAudio.CueCount;
            }
            Scene production = SceneManager.GetActiveScene();
            Require(production.path == EncounterPath, "Play Mode did not open the production boss map.");
            var kingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KingPath);
            Require(kingPrefab && kingPrefab.GetComponent<KingBrain>() && kingPrefab.GetComponent<KingAttacks>(),
                "The production King prefab has incomplete combat bindings.");
            foreach (object frame in Check("Production encounter and directional controller", production, kingPrefab, VerifyProduction))
                yield return frame;

            if (SessionState.GetBool(Session + "entryOnly", false))
            {
                if (recordedAudio) recordedAudio.CuePlayed -= RecordCue;
                yield break;
            }

            foreach (var root in production.GetRootGameObjects()) root.SetActive(false);
            new GameObject("Stage 5 verification audio listener").AddComponent<AudioListener>();
            foreach (object frame in Fixture("All 80 live poses without sprite mirroring", kingPrefab, VerifyPoses)) yield return frame;
            foreach (object frame in Fixture("Eight AI locked aiming directions", kingPrefab, VerifyLiveDirections)) yield return frame;
            foreach (object frame in Fixture("Punch connects for 20 HP at its contact marker", kingPrefab,
                a => VerifyAttack(a, KingAttack.Punch, "Punch", 1.85f, 20, false))) yield return frame;
            foreach (object frame in Fixture("Punch misses after Orbi leaves the locked sector", kingPrefab,
                a => VerifyAttack(a, KingAttack.Punch, "Punch", 1.85f, 20, true))) yield return frame;
            foreach (object frame in Fixture("Warned ground slam sends an expanding wave for 30 HP", kingPrefab,
                a => VerifyAttack(a, KingAttack.GroundSlam, "GroundSlam", 3.1f, 30, false))) yield return frame;
            foreach (object frame in Fixture("Orbi escapes the ground slam radius", kingPrefab,
                a => VerifyAttack(a, KingAttack.GroundSlam, "GroundSlam", 3.1f, 30, true))) yield return frame;
            foreach (object frame in Fixture("Locked ice projectile deals 15 HP and is visible", kingPrefab,
                a => VerifyAttack(a, KingAttack.RangedShot, "RangedShot", 6.2f, 15, false))) yield return frame;
            foreach (object frame in Fixture("The ice projectile misses a sidestep", kingPrefab,
                a => VerifyAttack(a, KingAttack.RangedShot, "RangedShot", 6.2f, 15, true))) yield return frame;
            foreach (object frame in Fixture("A solid obstacle stops the ice projectile", kingPrefab, VerifyProjectileWall)) yield return frame;
            foreach (object frame in Fixture("The King walks around a solid wall without penetrating it", kingPrefab, VerifyNavigation)) yield return frame;
            foreach (object frame in Fixture("Phase transition interrupts safely, caps reinforcements and ends with Victory", kingPrefab, VerifyPhase))
                yield return frame;
            foreach (object frame in Fixture("Orbi death from a real boss projectile locks movement", kingPrefab, VerifyPlayerDeath))
                yield return frame;
            foreach (object frame in Fixture("Timed simulated fight using production snowballs", kingPrefab, a => VerifyFight(a, 1f)))
                yield return frame;
            foreach (object frame in Fixture("Timed simulated fight with test-only 1.25× snowball damage", kingPrefab, a => VerifyFight(a, 1.25f)))
                yield return frame;
            foreach (object frame in Fixture("Real Orbi footsteps, preparation, throw and hit audio", kingPrefab, VerifyOrbiAudio))
                yield return frame;
            foreach (string enemyType in new[] { "Infantry", "Guard", "Shooter", "Snowman" })
                foreach (object frame in Fixture($"Native {enemyType} audio", kingPrefab, a => VerifyEnemyAudio(a, enemyType)))
                    yield return frame;
            if (recordedAudio) recordedAudio.CuePlayed -= RecordCue;
            foreach (object frame in Fixture("Real audio Mixer groups, independent levels, music fades and voice caps", kingPrefab, VerifyAudioRouting))
                yield return frame;
        }

        static IEnumerable<object> VerifyProduction(Scene scene, GameObject kingPrefab)
        {
            var live = Object.FindObjectsByType<KingBrain>().Where(king => king.gameObject.scene == scene).ToArray();
            Require(live.Length == 1, $"FrozenMine contains {live.Length} active boss brains.");
            var player = Object.FindObjectsByType<OrbiWalker>().SingleOrDefault(orbi => orbi.gameObject.scene == scene);
            Require(player && player.GetComponent<Health>() && player.GetComponent<OrbiSnowballThrower>(),
                "FrozenMine lacks the playable Orbi combat bindings.");
            var actor = kingPrefab.GetComponent<DirectionalActor>();
            var clips = actor.animator.runtimeAnimatorController.animationClips.ToDictionary(clip => clip.name);
            Require(actor.character == "Nutcracker_King" && clips.Count == 80, "The King needs exactly 80 controller clips.");
            var markers = new Dictionary<string, (string signal, int frame, float fps)>
            {
                ["Punch"] = ("damage", 13, 30f),
                ["GroundSlam"] = ("ground_slam", 14, 24f),
                ["RangedShot"] = ("projectile_spawn", 13, 24f)
            };
            foreach (string action in Actions)
            foreach (Direction8 direction in Directions)
            {
                Require(clips.TryGetValue($"{action}_{direction}", out var clip), $"Missing directional clip {action}_{direction}.");
                report.directionalClips++;
                Require(clip.isLooping == (action == "Idle" || action == "Walk"), $"Unexpected loop setting on {clip.name}.");
                if (!markers.TryGetValue(action, out var contact)) continue;
                var contacts = AnimationUtility.GetAnimationEvents(clip)
                    .Where(marker => DirectionalActor.CanonicalSignal(marker.stringParameter) == contact.signal).ToArray();
                Require(contacts.Length == 1 && contacts[0].intParameter == contact.frame &&
                    Mathf.Abs(contacts[0].time - (contact.frame - 1) / contact.fps) < 0.004f &&
                    Nearly(clip.frameRate, contact.fps), $"Missing or mistimed {contact.signal} on {clip.name}.");
                report.contactMarkers++;
            }
            player.KeyboardMouseInput = false;
            Vector2 entry = player.transform.position;
            player.SetMovement(Vector2.up);
            try
            {
                float deadline = Time.time + 6f;
                while (player.transform.position.y <= entry.y + 0.8f || !live[0].IsEngaged || !live[0].TargetVisible)
                {
                    Require(Time.time < deadline, $"FrozenMine spawn {entry}, reached {player.transform.position}, " +
                        $"King state {live[0].State}, reserve distance {live[0].TargetDistance:F2}, sight {live[0].TargetVisible}.");
                    yield return null;
                }
                Require(live[0].GetComponent<KingBossHud>().isActiveAndEnabled,
                    "The encounter HUD did not activate on the production map.");
            }
            finally
            {
                player.SetMovement(Vector2.zero);
            }
        }

        static IEnumerable<object> Fixture(string name, GameObject prefab, Func<Arena, IEnumerable<object>> check)
        {
            Arena arena = null;
            foreach (object step in Check(name, default, prefab, (_, asset) =>
            {
                arena = CreateArena(asset);
                return check(arena);
            })) yield return step;
            if (arena != null)
            {
                var unloading = SceneManager.UnloadSceneAsync(arena.scene);
                while (!unloading.isDone) yield return null;
            }
        }

        static IEnumerable<object> Check(string name, Scene scene, GameObject prefab, Func<Scene, GameObject, IEnumerable<object>> check)
        {
            Exception failure = null;
            IEnumerator<object> iterator = null;
            try { iterator = check(scene, prefab).GetEnumerator(); }
            catch (Exception exception) { failure = exception; }
            using (iterator)
            {
                while (iterator != null)
                {
                    bool more;
                    try { more = iterator.MoveNext(); }
                    catch (Exception exception) { more = false; failure = exception; }
                    if (!more) break;
                    yield return iterator.Current;
                }
            }
            if (failure == null)
            {
                report.passed.Add(name);
                Debug.Log("Stage 5 passed: " + name);
            }
            else
            {
                report.errors.Add($"{name}: {failure}");
                Debug.Log("Stage 5 check failed: " + name + " · " + failure.Message);
            }
        }

        static Arena CreateArena(GameObject king)
        {
            Scene scene = SceneManager.CreateScene("Stage 5 verification arena");
            var camera = new GameObject("Stage 5 fixture camera").AddComponent<Camera>();
            camera.cullingMask = 0;
            camera.clearFlags = CameraClearFlags.SolidColor;
            var edge = new GameObject("Stage 5 arena boundary").AddComponent<EdgeCollider2D>();
            edge.points = new[] { new Vector2(-12, -10), new Vector2(12, -10), new Vector2(12, 10),
                new Vector2(-12, 10), new Vector2(-12, -10) };
            var player = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(OrbiPath)).GetComponent<OrbiWalker>();
            player.KeyboardMouseInput = false;
            SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
            SceneManager.MoveGameObjectToScene(edge.gameObject, scene);
            SceneManager.MoveGameObjectToScene(player.gameObject, scene);
            // Audio binds to Orbi during activeSceneChanged, as on a loaded production map.
            Require(SceneManager.SetActiveScene(scene), "The verification arena did not become active.");
            return new Arena
            {
                scene = scene, player = player, kingPrefab = king, body = player.GetComponent<Rigidbody2D>(),
                health = player.GetComponent<Health>(), thrower = player.GetComponent<OrbiSnowballThrower>(),
                driver = player.GetComponentInChildren<OrbiAnimationDriver>()
            };
        }

        static IEnumerable<object> VerifyPoses(Arena arena)
        {
            arena.SpawnKing(Vector2.right * 17f);
            var actor = arena.king.Actor;
            arena.king.enabled = false;
            float ppu = 0;
            Rect rect = default;
            Vector2 pivot = default;
            Vector3 originalScale = actor.artwork.transform.lossyScale;
            foreach (string action in Actions)
            foreach (Direction8 direction in Directions)
            {
                Require(actor.SetDirection(direction) && actor.RestartAction(action), $"Cannot play {action}_{direction}.");
                yield return null;
                var sprite = actor.artwork.sprite;
                Require(sprite && sprite.name.StartsWith($"{action}_{direction}_", StringComparison.Ordinal) &&
                    !actor.artwork.flipX && !actor.artwork.flipY, $"The native animator did not render {action}_{direction}.");
                if (ppu == 0)
                {
                    ppu = sprite.pixelsPerUnit;
                    rect = sprite.rect;
                    pivot = sprite.pivot;
                }
                Require(Nearly(sprite.pixelsPerUnit, ppu) && sprite.rect.size == rect.size && sprite.pivot == pivot &&
                    actor.artwork.transform.lossyScale == originalScale, $"Scale or pivot differs for {action}_{direction}.");
                report.directionalStatesDisplayed++;
            }
        }

        static IEnumerable<object> VerifyLiveDirections(Arena arena)
        {
            foreach (Direction8 direction in Directions)
            {
                Vector2 heading = EnemyBrain.DirectionVector(direction);
                arena.SpawnKing(heading * 6.2f);
                foreach (object frame in Until(() => arena.king.State == EnemyState.Attack,
                    $"Ranged attack did not start towards {direction}.")) yield return frame;
                Require(arena.king.Actor.Facing == direction && Vector2.Dot(arena.king.LockedForward, heading) > 0.985f &&
                    arena.king.Actor.CurrentAction == "RangedShot",
                    $"The King did not lock a real {direction} shot towards the player.");
                report.liveTargetDirections++;
                Object.Destroy(arena.king.gameObject);
                yield return null;
            }
        }

        static IEnumerable<object> VerifyAttack(Arena arena, KingAttack attack, string clip, float distance, float damage, bool dodge)
        {
            arena.SpawnKing(Vector2.right * distance);
            Require(Nearly(arena.king.Health.MaxHealth, 1000) && Nearly(arena.king.Settings.moveSpeed, arena.player.speed * 0.4f),
                "The boss prefab does not have 1,000 HP and 40% of Orbi's speed.");
            int resolutions = 0, markers = 0, inflicted = 0, shots = 0;
            Vector2 shotHeading = default, shotOrigin = default;
            Vector2 aimedPlayerCenter = arena.player.GetComponent<Collider2D>().bounds.center;
            Sprite shotSprite = null;
            arena.attacks.AttackResolved += type => { if (type == attack) resolutions++; };
            arena.attacks.ProjectileFired += shot =>
            {
                shots++;
                shotHeading = shot.Direction;
                shotOrigin = shot.transform.position;
                shotSprite = shot.Renderer ? shot.Renderer.sprite : null;
            };
            arena.health.Damaged += _ => inflicted++;
            string signal = attack == KingAttack.RangedShot ? "projectile_spawn" : attack == KingAttack.GroundSlam ? "ground_slam" : "damage";
            arena.king.Actor.AnimationSignal += received => { if (received == signal) markers++; };

            foreach (object frame in Until(() => arena.king.State == EnemyState.PrepareAttack && arena.king.CurrentAttack == attack,
                $"First attack at {distance:F2} m did not start its {clip} windup.")) yield return frame;
            float windupStart = Time.time;
            Vector2 origin = arena.king.Position;
            Require(resolutions == 0 && inflicted == 0 && shots == 0, $"{clip} applied during its warning.");
            if (attack == KingAttack.GroundSlam) Require(arena.attacks.HasTelegraph, "GroundSlam has no ground warning.");
            if (dodge) arena.player.SetMovement(attack == KingAttack.RangedShot ? Vector2.up : Vector2.right);
            foreach (object frame in Until(() => resolutions > 0, $"{clip} never resolved from the native animation marker."))
            {
                Require(Nearly(arena.health.CurrentHealth, arena.health.MaxHealth), $"{clip} hurt before the marker.");
                yield return frame;
            }
            Require(arena.king.Actor.CurrentAction == clip && markers == 1 && resolutions == 1 &&
                Time.time - windupStart > 0.35f && Vector2.Distance(origin, arena.king.Position) < 0.09f,
                $"{clip} bypassed the tell or moved/restarted before contact (markers {markers}, resolutions {resolutions}).");
            if (attack == KingAttack.RangedShot)
                Require(shots == 1 && shotSprite && Vector2.Dot(shotHeading, (aimedPlayerCenter - shotOrigin).normalized) > 0.995f,
                    $"Invalid boss shot: count {shots}, sprite {shotSprite}, direction {shotHeading}, origin {shotOrigin}, target {aimedPlayerCenter}.");
            if (!dodge)
            {
                foreach (object frame in Until(() => inflicted != 0, $"{clip} missed stationary Orbi.", 2.5f)) yield return frame;
            }
            foreach (object frame in Until(() => arena.king.State == EnemyState.Recovery,
                $"{clip} did not enter a recovery window.", 3f)) yield return frame;
            if (attack == KingAttack.GroundSlam || attack == KingAttack.RangedShot)
                foreach (object frame in Wait(0.45f)) yield return frame;
            float received = arena.health.MaxHealth - arena.health.CurrentHealth;
            Require(Nearly(received, dodge ? 0f : damage) && inflicted == (dodge ? 0 : 1) && resolutions == 1 && markers == 1,
                $"{clip} expected {(dodge ? 0 : damage)} damage once, recorded {received} over {inflicted} hits.");
            if (dodge) yield break;
            if (attack == KingAttack.Punch) report.punchDamage = received;
            if (attack == KingAttack.GroundSlam) report.slamDamage = received;
            if (attack == KingAttack.RangedShot) report.rangedDamage = received;
        }

        static IEnumerable<object> VerifyProjectileWall(Arena arena)
        {
            arena.SpawnKing(new Vector2(6.2f, 0));
            Collider2D impact = null;
            arena.attacks.ProjectileFired += shot => shot.Impacted += (_, collider) => impact = collider;
            foreach (object frame in Until(() => arena.king.State == EnemyState.Attack, "No shot to test against the obstacle."))
                yield return frame;
            var wall = arena.Wall(new Vector2(3.6f, 1.5f), new Vector2(0.35f, 5f));
            foreach (object frame in Until(() => impact, "Boss projectile never struck the new solid obstacle.", 3f)) yield return frame;
            Require(impact == wall && Nearly(arena.health.CurrentHealth, arena.health.MaxHealth),
                "The projectile ignored the solid obstacle.");
            Require(!arena.king.Motor.HasLineOfSight(arena.body.position) && !arena.king.Motor.IsWalkable(wall.bounds.center),
                "Boss navigation considers the solid wall traversable.");
            foreach (object frame in Wait(1f))
            {
                Require(!wall.OverlapPoint(arena.king.Position), "The boss moved through the wall after its attack.");
                yield return frame;
            }
        }

        static IEnumerable<object> VerifyNavigation(Arena arena)
        {
            arena.SpawnKing(new Vector2(0, 6.2f));
            bool fired = false;
            arena.attacks.ProjectileFired += _ => fired = true;
            foreach (object frame in Until(() => fired, "The King did not engage a clear target before losing sight."))
                yield return frame;
            var wall = arena.Wall(new Vector2(2f, 0), new Vector2(0.60f, 1.7f));
            arena.PlacePlayer(new Vector2(6.2f, 0));
            Require(!arena.king.Motor.HasLineOfSight(arena.body.position) && !arena.king.Motor.IsWalkable(wall.bounds.center),
                "The new obstacle did not block boss sight and traversability.");

            float minClearance = float.PositiveInfinity;
            float maxDetour = 0;
            int longestRoute = 0;
            float started = Time.time;
            bool ClearedWall() => arena.king.Position.x >= wall.bounds.max.x &&
                arena.king.Motor.HasLineOfSight(arena.body.position);
            while (!ClearedWall() && Time.time - started < 12f)
            {
                Vector2 position = arena.king.Position;
                var clearance = Vector2.Distance(position, wall.ClosestPoint(position)) - arena.king.Motor.WorldRadius;
                minClearance = Mathf.Min(minClearance, clearance);
                maxDetour = Mathf.Max(maxDetour, Mathf.Abs(position.y - wall.bounds.center.y));
                longestRoute = Mathf.Max(longestRoute, arena.king.Motor.Path.Count);
                Require(clearance > -0.035f, $"The King footprint penetrated the wall by {-clearance:F3} units.");
                yield return null;
            }

            report.bossWallMinimumClearance = minClearance;
            report.bossWallDetour = maxDetour;
            report.bossWallMaxWaypoints = longestRoute;
            Require(ClearedWall() && maxDetour > wall.bounds.extents.y && longestRoute >= 2,
                $"The King did not complete a path past the obstacle. Position {arena.king.Position}, detour {maxDetour:F2}, waypoints {longestRoute}.");
        }

        static IEnumerable<object> VerifyPhase(Arena arena)
        {
            arena.SpawnKing(new Vector2(1.85f, 0));
            int phaseChanges = 0, defeats = 0, interruptedResolutions = 0;
            CombatEvents.BossPhaseChanged += OnPhase;
            CombatEvents.BossDefeated += OnDefeat;
            arena.attacks.AttackResolved += _ => { if (arena.king.Phase == 1 || arena.king.Actor.CurrentAction == "PhaseShift") interruptedResolutions++; };
            try
            {
                foreach (object frame in Until(() => arena.king.IsEngaged && arena.king.State == EnemyState.PrepareAttack,
                    "King did not engage before the phase test.")) yield return frame;
                Require(arena.king.Health.TryDamage(499f, arena.body.position) && arena.king.Phase == 1 &&
                    arena.king.State == EnemyState.PrepareAttack, "Normal hit interrupted windup or triggered phase above 50%.");
                foreach (object frame in Wait(arena.king.Health.InvulnerabilityDuration + FrameStep)) yield return frame;
                Require(arena.king.Health.TryDamage(1f, arena.body.position), "Boss rejected threshold-crossing damage.");
                foreach (object frame in Until(() => arena.king.Actor.CurrentAction == "PhaseShift" && arena.king.Phase == 2,
                    "Phase 2 did not play PhaseShift at precisely half HP.", 2f)) yield return frame;
                Require(Nearly(arena.king.Health.CurrentHealth, 500f) && phaseChanges == 1 &&
                    interruptedResolutions == 0 && !arena.attacks.HasTelegraph,
                    "PhaseShift restored HP, replayed or left the interrupted attack active.");
                report.phaseTransitionHealth = arena.king.Health.CurrentHealth;
                arena.PlacePlayer(Vector2.right * 6.1f);
                float end = Time.time + 26f;
                var settings = arena.king.BossSettings;
                Require(Nearly(settings.phaseAttackFrequencyMultiplier, 1.3f) && settings.phaseRecoveryMultiplier < 1f,
                    "Phase 2 tuning does not speed up attack gaps and shorten recovery.");
                while (Time.time < end)
                {
                    arena.health.TryHeal(arena.health.MaxHealth);
                    Require(arena.king.LivingReinforcements <= settings.maxLivingReinforcements &&
                        arena.king.TotalReinforcements <= settings.maxTotalReinforcements && phaseChanges == 1,
                        "Reinforcement or repeat-phase cap was exceeded.");
                    report.maxLivingReinforcements = Mathf.Max(report.maxLivingReinforcements, arena.king.LivingReinforcements);
                    yield return null;
                }
                Require(arena.king.TotalReinforcements >= 2 && arena.king.TotalReinforcements % 2 == 0,
                    "Phase 2 did not summon infantry in pairs.");
                report.totalReinforcements = arena.king.TotalReinforcements;
                Require(arena.king.Health.TryDamage(1000, arena.body.position), "Lethal damage was rejected.");
                foreach (object frame in Until(() => arena.king.IsDefeated && defeats == 1 && arena.driver.CurrentAction == "Victory",
                    "Death did not emit BossDefeated and start Orbi Victory.", 4f)) yield return frame;
                Require(arena.king.Actor.CurrentAction == "Death" && arena.king.Motor.Velocity.sqrMagnitude < 0.001f,
                    "The boss failed to stop or preserve the death animation.");
                foreach (object frame in Wait(2f)) yield return frame;
                Require(defeats == 1 && phaseChanges == 1 && arena.king.TotalReinforcements == report.totalReinforcements &&
                    arena.driver.CurrentAction == "Victory", "Victory did not persist or new reinforcements appeared after death.");
            }
            finally
            {
                CombatEvents.BossPhaseChanged -= OnPhase;
                CombatEvents.BossDefeated -= OnDefeat;
            }

            void OnPhase(KingBrain boss) { if (boss == arena.king) phaseChanges++; }
            void OnDefeat(KingBrain boss) { if (boss == arena.king) defeats++; }
        }

        static IEnumerable<object> VerifyPlayerDeath(Arena arena)
        {
            arena.SpawnKing(new Vector2(6.2f, 0));
            Require(arena.health.TryDamage(arena.health.MaxHealth - 10f), "Could not set up the lethal-shot fixture.");
            int deaths = 0;
            arena.health.Died += _ => deaths++;
            foreach (object frame in Until(() => arena.health.IsDead, "A lethal boss projectile did not kill Orbi.")) yield return frame;
            Require(deaths == 1 && arena.driver.CurrentAction == "Death" && !arena.player.enabled && !arena.driver.MovementAllowed,
                "Orbi's death did not play once and lock movement.");
            Vector2 position = arena.body.position;
            foreach (object frame in Wait(1.4f)) yield return frame;
            Require(arena.driver.CurrentAction == "Death" && (arena.body.position - position).sqrMagnitude < 0.01f,
                "Orbi moved or lost its death pose.");
        }

        static IEnumerable<object> VerifyFight(Arena arena, float damageMultiplier)
        {
            arena.SpawnKing(new Vector2(6.2f, 0));
            SnowballSettings overrideSettings = null;
            if (!Nearly(damageMultiplier, 1f))
            {
                overrideSettings = Object.Instantiate(arena.thrower.settings);
                overrideSettings.damage *= damageMultiplier;
                arena.thrower.settings = overrideSettings;
                arena.thrower.ApplySettings();
            }

            var result = new Fight
            {
                loadout = overrideSettings ? "Fixture only: +25% damage, no other setting changes" : "Production Orbi snowball settings",
                configuredDamagePerSnowball = arena.thrower.settings.damage
            };
            report.fights.Add(result);
            var hitbox = arena.king.GetComponentInChildren<BoxCollider2D>();
            Require(hitbox, "The King does not have a hittable torso for the timed fixture.");
            arena.thrower.ProjectileSpawned += _ => result.spawnedSnowballs++;
            arena.king.Health.Damaged += _ => result.bossDamageEvents++;
            arena.health.Damaged += _ => result.playerDamageEvents++;
            try
            {
                float start = Time.time;
                double real = EditorApplication.timeSinceStartup;
                while (!arena.king.IsDefeated && !arena.health.IsDead && Time.time - start < 135f)
                {
                    Vector2 fromKing = arena.body.position - arena.king.Position;
                    float distance = fromKing.magnitude;
                    Vector2 radial = fromKing.normalized;
                    Vector2 tangent = new Vector2(-radial.y, radial.x);
                    Vector2 move = tangent + radial * Mathf.Clamp((6f - distance) * 0.8f, -1f, 1f);
                    arena.player.SetMovement(move);
                    Vector2 center = hitbox.bounds.center;
                    arena.player.SetAim(center - arena.body.position);
                    if (arena.driver.CanInteract) arena.driver.BeginPrepare();
                    if (arena.driver.HasSnowball)
                    {
                        arena.driver.SetAim(center - arena.body.position, worldTarget: center);
                        arena.driver.RequestThrow();
                    }
                    yield return null;
                }
                result.gameplaySeconds = Time.time - start;
                result.editorWallClockSeconds = (float)(EditorApplication.timeSinceStartup - real);
                result.bossHealth = arena.king.Health.CurrentHealth;
                result.playerHealth = arena.health.CurrentHealth;
                result.reinforcementCount = arena.king.TotalReinforcements;
                result.outcome = arena.king.IsDefeated ? "Victory" : arena.health.IsDead ? "Orbi defeated" : "Timed out";
                arena.player.SetMovement(Vector2.zero);
                Require(result.bossDamageEvents > 0 && result.spawnedSnowballs > 0,
                    "The simulated test did not hit with real snowball projectiles.");
                if (result.outcome != "Victory" || result.gameplaySeconds < 60f || result.gameplaySeconds > 90f)
                    report.warnings.Add($"{result.loadout}: {result.outcome} after {result.gameplaySeconds:F1}s, outside the 60–90s victory target.");
            }
            finally
            {
                if (overrideSettings) Object.Destroy(overrideSettings);
            }
        }

        static IEnumerable<object> VerifyOrbiAudio(Arena arena)
        {
            Require(recordedAudio, "The production Audio Manager did not start.");
            var cues = new List<(string name, int frame)>();
            recordedAudio.CuePlayed += OnCue;
            try
            {
                foreach (object frame in Wait(0.65f)) yield return frame;
                arena.player.SetMovement(Vector2.up);
                foreach (object frame in Wait(1.4f)) yield return frame;
                arena.player.SetMovement(Vector2.zero);
                int footsteps = cues.Count(cue => cue.name == "orbi_footstep_snow");
                Require(footsteps >= 2 && footsteps <= 6, $"Expected gait-paced steps while walking, heard {footsteps}.");
                foreach (object frame in Wait(0.28f)) yield return frame;
                Require(cues.Count(cue => cue.name == "orbi_footstep_snow") == footsteps, "Steps continued while stationary.");

                arena.SpawnKing(Vector2.right * 6.2f);
                Vector2 center = arena.king.GetComponentInChildren<BoxCollider2D>().bounds.center;
                arena.player.SetAim(center - arena.body.position);
                Require(arena.driver.BeginPrepare(), "Orbi audio fixture could not start preparation.");
                foreach (object frame in Until(() => arena.driver.HasSnowball, "Orbi never held the snowball.")) yield return frame;
                int projectileFrame = -1;
                arena.thrower.ProjectileSpawned += _ => projectileFrame = Time.frameCount;
                arena.driver.SetAim(center - arena.body.position, worldTarget: center);
                Require(arena.driver.RequestThrow(), "Orbi audio fixture could not launch a snowball.");
                foreach (object frame in Until(() => arena.king.Health.CurrentHealth < arena.king.Health.MaxHealth,
                    "The audio trial did not hit the King with the real snowball.")) yield return frame;
                Require(cues.Count(item => item.name == "orbi_snowball_prepare") == 1 &&
                    cues.Count(item => item.name == "orbi_snowball_ready") == 1 &&
                    cues.Count(item => item.name == "orbi_snowball_throw") == 1 &&
                    cues.Any(item => item.name == "orbi_snowball_throw" && item.frame == projectileFrame) &&
                    cues.Count(item => item.name == "snowball_hit_metal") == 1,
                    "Preparation, readiness, throw and metal-impact cues were not synchronized.");
            }
            finally { recordedAudio.CuePlayed -= OnCue; }

            void OnCue(string cue, AudioBus _) => cues.Add((cue, Time.frameCount));
        }

        static IEnumerable<object> VerifyEnemyAudio(Arena arena, string kind)
        {
            Require(recordedAudio, "The production Audio Manager did not start.");
            var cues = new HashSet<string>(StringComparer.Ordinal);
            recordedAudio.CuePlayed += OnCue;
            try
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/WinterCourt/Combat/Enemies/Prefabs/{kind}.prefab");
                Require(asset, $"No production {kind} prefab.");
                var enemy = Object.Instantiate(asset, Vector3.zero, Quaternion.identity).GetComponent<EnemyBrain>();
                float distance = kind switch { "Shooter" => 3.6f, "Snowman" => 2.9f, _ => 3f };
                arena.PlacePlayer(Vector2.up * distance);
                string activation = kind == "Snowman" ? "snowman_activation" : "enemy_activation";
                foreach (object frame in Until(() => cues.Contains(activation), $"No {kind} activation cue.")) yield return frame;
                if (enemy is GuardBrain guard)
                {
                    foreach (object frame in Until(() => guard.IsBlocking, "The guard did not enter blocking for the audio test."))
                        yield return frame;
                    Require(guard.Health.TryDamage(10, guard.Position + guard.Forward), "The blocking guard did not take the test strike.");
                    Require(cues.Contains("enemy_block"), "Blocking did not play the guard block audio.");
                    arena.PlacePlayer(guard.Position + guard.Forward * 1.05f);
                }

                string attack = kind switch
                {
                    "Shooter" => "enemy_snow_cannon_fire",
                    "Infantry" => "enemy_punch",
                    _ => "enemy_heavy_attack"
                };
                foreach (object frame in Until(() => cues.Contains(attack), $"No {kind} attack audio cue {attack}.", 8f)) yield return frame;
                if (enemy is ShooterBrain)
                    foreach (object frame in Until(() => cues.Contains("enemy_reload"), "The enemy shooter did not sound at reload."))
                        yield return frame;
                if (enemy is SnowmanBrain)
                    Require(cues.Contains("enemy_wheel_movement_loop"), "Moving snowman never started its wheel loop.");

                if (!cues.Contains("enemy_armor_hit"))
                    Require(enemy.Health.TryDamage(3, enemy.Position - enemy.Forward), $"The {kind} health did not accept the test strike.");
                Require(cues.Contains("enemy_armor_hit"), $"No {kind} damaged armor cue.");
                foreach (object frame in Wait(enemy.Health.InvulnerabilityDuration + FrameStep)) yield return frame;
                Require(enemy.Health.TryDamage(500, enemy.Position - enemy.Forward) && enemy.Health.IsDead &&
                    cues.Contains("enemy_destroyed"), $"No {kind} destruction cue on its lethal hit.");
            }
            finally { recordedAudio.CuePlayed -= OnCue; }

            void OnCue(string cue, AudioBus _) => cues.Add(cue);
        }

        static IEnumerable<object> VerifyAudioRouting(Arena arena)
        {
            var audio = recordedAudio;
            Require(audio && audio.Mixer && audio.CueCount >= 40 &&
                Object.FindObjectsByType<GameAudio>().Length == 1, "The real AudioMixer, cue bank or singleton is missing.");

            foreach (AudioBus bus in Enum.GetValues(typeof(AudioBus)))
                Require(audio.Mixer.FindMatchingGroups(bus.ToString()).Any(group => group.name == bus.ToString()),
                    $"Missing mixer group {bus}.");

            string playerPref = "WinterCourt.Audio." + AudioBus.Player;
            float previousPlayer = audio.GetVolume(AudioBus.Player);
            float previousMusic = audio.GetVolume(AudioBus.Music);
            bool hadPreference = PlayerPrefs.HasKey(playerPref);
            float previousPreference = PlayerPrefs.GetFloat(playerPref);
            try
            {
                audio.SetVolume(AudioBus.Player, 0.35f);
                audio.SetVolume(AudioBus.Music, 0.65f, persist: false);
                Require(Nearly(PlayerPrefs.GetFloat(playerPref), 0.35f) && Nearly(audio.GetVolume(AudioBus.Player), 0.35f) &&
                    Nearly(audio.GetVolume(AudioBus.Music), 0.65f) &&
                    audio.Mixer.GetFloat("PlayerVolume", out float playerDb) &&
                    audio.Mixer.GetFloat("MusicVolume", out float musicDb) &&
                    Mathf.Abs(playerDb - 20 * Mathf.Log10(0.35f)) < 0.1f &&
                    Mathf.Abs(musicDb - 20 * Mathf.Log10(0.65f)) < 0.1f,
                    "Independent music/player volume did not persist or reach the mixer.");
            }
            finally
            {
                if (hadPreference) PlayerPrefs.SetFloat(playerPref, previousPreference);
                else PlayerPrefs.DeleteKey(playerPref);
                PlayerPrefs.Save();
                audio.SetVolume(AudioBus.Player, previousPlayer, persist: false);
                audio.SetVolume(AudioBus.Music, previousMusic, persist: false);
            }

            float fixedStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 0;
            try
            {
                foreach (string cue in new[] { "music_main_menu_loop", "music_combat_loop", "music_boss_loop", "music_victory", "music_defeat" })
                {
                    Require(audio.SetMusic(cue, 0.18f), $"The actual clip for {cue} did not start.");
                    double started = EditorApplication.timeSinceStartup;
                    while (EditorApplication.timeSinceStartup - started < 0.30 ||
                        audio.PlayingMusicSources != 1 || audio.CurrentMusicCue != cue)
                    {
                        Require(audio.PlayingMusicSources <= 2, "Music is using uncontrolled overlapping sources.");
                        Require(EditorApplication.timeSinceStartup - started < 4,
                            $"Music did not settle after requesting {cue}. Actual cue {audio.CurrentMusicCue}, sources {audio.PlayingMusicSources}.");
                        yield return null;
                    }
                    report.settledMusicTransitions++;
                }
            }
            finally { Time.captureDeltaTime = fixedStep; }

            string repeated = "enemy_punch";
            int admitted = 0;
            for (int request = 0; request < 100; request++)
                if (audio.Play(repeated, arena.player.transform.position)) admitted++;
            report.maxRepeatedVoices = audio.CountActiveVoices(repeated);
            Require(admitted >= 1 && admitted <= 5 && report.maxRepeatedVoices == admitted,
                $"One cue admitted {admitted} identical simultaneous requests.");
            var bank = Resources.Load<AudioBank>(GameAudio.BankResource);
            Require(bank, "The production bank resource is missing.");
            foreach (var cue in bank.cues.Where(cue => !cue.loop && cue.bus != AudioBus.Music && cue.bus != AudioBus.Ambient))
            {
                for (int request = 0; request < 8; request++) audio.Play(cue.id, arena.player.transform.position);
                report.maxSimultaneousVoices = Mathf.Max(report.maxSimultaneousVoices, audio.ActiveVoiceCount);
            }
            Require(report.maxSimultaneousVoices >= 12 && report.maxSimultaneousVoices <= GameAudio.VoiceLimit,
                $"Audio stress produced {report.maxSimultaneousVoices} pooled voices.");
            Require(!audio.Play(repeated, arena.player.transform.position + Vector3.right * 80),
                "Positional sound never attenuated out of audible range.");
        }

        static IEnumerable<object> Until(Func<bool> predicate, string failure, float seconds = 6f)
        {
            float end = Time.time + seconds;
            while (!predicate())
            {
                Require(Time.time < end, failure);
                yield return null;
            }
        }

        static IEnumerable<object> Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        static bool Nearly(float a, float b) => Mathf.Abs(a - b) < 0.02f;

        static void Require(bool test, string failure)
        {
            if (!test) throw new InvalidOperationException(failure);
        }
    }
}

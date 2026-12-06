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
    public static class Stage3PlayModeChecks
    {
        const string SessionKey = "WinterCourt.Stage3PlayMode.";
        const string ScenePath = "Assets/WinterCourt/Scenes/Atlas/WinterCourt.unity";
        const string ProjectilePath = "Assets/WinterCourt/Combat/Prefabs/OrbiSnowball.prefab";
        const string TargetPath = "Assets/WinterCourt/Combat/Prefabs/StationaryNutcracker.prefab";
        const string SettingsPath = "Assets/WinterCourt/Combat/OrbiSnowballSettings.asset";
        const string ClipFolder = "Assets/WinterCourt/AnimationIntegration/Generated/Clips/Orbi";
        const float Epsilon = 0.001f;

        static readonly Direction8[] Directions = (Direction8[])Enum.GetValues(typeof(Direction8));
        static readonly string[] Actions =
        {
            "Idle", "Walk", "Snowball_Prepare", "Snowball_Walk_Prepare", "Snowball_Hold", "Snowball_Walk",
            "Snowball_Throw", "Snowball_Walk_Throw"
        };

        [Serializable]
        sealed class Report
        {
            public string unityVersion = Application.unityVersion;
            public string scene;
            public int elapsedFrames;
            public int sourceClips;
            public int sourceSpriteKeys;
            public int releaseFrameKeys;
            public int liveMovementDirections;
            public int liveAimDirections;
            public int liveSnowballs;
            public int stationaryThrowDirections;
            public int movingThrowDirections;
            public float sceneOrbiScale;
            public float sceneFootprintRadius;
            public float pixelsPerUnit;
            public float diagonalSpeed;
            public float cardinalSpeed;
            public float southwestIdleDrift;
            public float stationaryPreparationSeconds;
            public float movingPreparationSeconds;
            public float projectileWorldWidth;
            public float targetHitPointsRemoved;
            public Vector2 movingThrowAim;
            public Vector2 movingThrowTravel;
            public List<string> passed = new List<string>();
            public List<string> warnings = new List<string>();
            public List<string> errors = new List<string>();
        }

        sealed class Arena
        {
            public OrbiWalker player;
            public DirectionalActor actor;
            public OrbiAnimationDriver driver;
            public OrbiSnowballThrower thrower;
            public Health playerHealth;
            public Health targetHealth;
            public DirectionalActor targetActor;
            public Rigidbody2D body;
            public Collider2D targetCollider;
            public Camera camera;
            public readonly List<SnowballProjectile> snowballs = new List<SnowballProjectile>();
        }

        static Report report;
        static IEnumerator<object> work;
        static float priorCaptureDelta;
        static int lastFrame;
        static double deadline;

        static Stage3PlayModeChecks() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        [MenuItem("WinterCourt/Combat/Run Stage 3 Play Mode verification")]
        public static void Run()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play Mode before starting Stage 3 verification.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var start = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            Require(start, "The WinterCourt scene is missing.");
            SessionState.SetString(SessionKey + "previousScene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetBool(SessionKey + "active", true);
            SessionState.SetBool(SessionKey + "passed", false);
            EditorSceneManager.playModeStartScene = start;
            EditorApplication.isPlaying = true;
        }

        // Omit -quit so Play Mode can finish before the editor exits.
        public static void RunBatch() => Run();

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(SessionKey + "active", false)) return;
            switch (state)
            {
                case PlayModeStateChange.EnteredPlayMode:
                    report = new Report();
                    work = Verify().GetEnumerator();
                    priorCaptureDelta = Time.captureDeltaTime;
                    Time.captureDeltaTime = 1f / 60f;
                    lastFrame = Time.frameCount;
                    deadline = EditorApplication.timeSinceStartup + 150;
                    Application.logMessageReceived += RecordLog;
                    EditorApplication.update += Tick;
                    break;
                case PlayModeStateChange.ExitingPlayMode:
                    if (work != null) Finish("Play Mode stopped before Stage 3 verification finished.");
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    string previous = SessionState.GetString(SessionKey + "previousScene", "");
                    EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous)
                        ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
                    bool passed = SessionState.GetBool(SessionKey + "passed", false);
                    SessionState.EraseString(SessionKey + "previousScene");
                    SessionState.EraseBool(SessionKey + "active");
                    SessionState.EraseBool(SessionKey + "passed");
                    if (Application.isBatchMode) EditorApplication.Exit(passed ? 0 : 1);
                    break;
            }
        }

        static void Tick()
        {
            string failure = null;
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "Stage 3 Play Mode verification exceeded 150 seconds.");
                if (lastFrame == Time.frameCount) return;
                lastFrame = Time.frameCount;
                report.elapsedFrames++;
                if (work.MoveNext()) return;
            }
            catch (Exception error)
            {
                failure = error.ToString();
            }
            Finish(failure);
            EditorApplication.isPlaying = false;
        }

        static void Finish(string failure)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= RecordLog;
            Time.captureDeltaTime = priorCaptureDelta;
            work.Dispose();
            work = null;
            if (failure != null) report.errors.Add(failure);

            string folder = Environment.GetEnvironmentVariable("WCA_REPORT_ROOT");
            if (string.IsNullOrWhiteSpace(folder)) folder = Directory.GetParent(Application.dataPath).FullName;
            string path = Path.Combine(folder, "Stage3PlayMode.json");
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(path, JsonUtility.ToJson(report, true));
                bool passed = report.errors.Count == 0;
                SessionState.SetBool(SessionKey + "passed", passed);
                if (passed) Debug.Log($"WinterCourt Stage 3 passed {report.passed.Count} checks. {path}");
                else Debug.LogError($"WinterCourt Stage 3 failed. {path}\n{string.Join("\n", report.errors)}");
            }
            catch (IOException error)
            {
                Debug.LogException(error);
            }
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
            Arena arena = ReadScene();
            VerifySourceClips(arena.actor);
            SetUpArena(arena);
            foreach (object frame in VerifyMovement(arena)) yield return frame;
            foreach (object frame in VerifyAiming(arena)) yield return frame;
            foreach (object frame in VerifyThrow(arena, false)) yield return frame;
            foreach (object frame in VerifyThrow(arena, true)) yield return frame;
            foreach (object frame in VerifyQueuedRelease(arena)) yield return frame;
            foreach (object frame in VerifyThrowMatrix(arena)) yield return frame;
            foreach (object frame in VerifyHealth(arena)) yield return frame;
        }

        static Arena ReadScene()
        {
            report.scene = SceneManager.GetActiveScene().path;
            Require(report.scene == ScenePath, "Verification did not start in WinterCourt.");
            var arena = new Arena { player = Object.FindObjectsByType<OrbiWalker>().Single() };
            var player = arena.player;
            arena.actor = player.GetComponentInChildren<DirectionalActor>();
            arena.driver = player.GetComponentInChildren<OrbiAnimationDriver>();
            arena.thrower = player.GetComponent<OrbiSnowballThrower>();
            arena.playerHealth = player.GetComponent<Health>();
            arena.body = player.GetComponent<Rigidbody2D>();
            arena.camera = Camera.main;
            Require(player.KeyboardMouseInput && player.MouseAnimationInput && arena.actor && arena.driver && arena.thrower &&
                arena.playerHealth && arena.body && player.GetComponent<CharacterDamageReaction>(),
                "WinterCourt's Orbi is missing player input, animation, physics or combat bindings.");
            Require(arena.thrower.driver == arena.driver &&
                AssetDatabase.GetAssetPath(arena.thrower.projectilePrefab) == ProjectilePath &&
                AssetDatabase.GetAssetPath(arena.thrower.settings) == SettingsPath,
                "WinterCourt's Orbi is not equipped with the configured snowball prefab and settings.");
            Require(arena.camera && arena.camera.orthographic && player.GetComponentInChildren<OrbiLighting>() &&
                GameObject.Find("Walkable courtyard boundary")?.GetComponent<Collider2D>() != null,
                "The original WinterCourt camera, lighting or courtyard boundary is missing.");
            var northExit = GameObject.Find("nextlevel");
            var interaction = player.GetComponent<OrbiInteraction>();
            Require(northExit && northExit.GetComponent<OrbiMapExit>() && northExit.GetComponent<Collider2D>() &&
                interaction && !interaction.TryInteract(), "Orbi or the northern exit is missing its proximity-based interaction.");
            var circle = player.GetComponent<CircleCollider2D>();
            Require(circle && circle.enabled && arena.body.simulated, "Orbi's existing collision body is unavailable.");
            report.sceneOrbiScale = player.transform.lossyScale.x;
            report.sceneFootprintRadius = circle.radius * report.sceneOrbiScale;
            Require(Mathf.Abs(report.sceneOrbiScale - player.transform.lossyScale.y) < Epsilon &&
                Mathf.Approximately(report.sceneOrbiScale, 1.2758f) && Mathf.Approximately(circle.radius, 0.255f),
                "Orbi's existing gameplay scale or collider footprint changed.");

            var targetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TargetPath);
            Require(targetPrefab && targetPrefab.GetComponent<CharacterDamageReaction>() && targetPrefab.GetComponent<Health>(),
                $"The combat target prefab {TargetPath} is missing its damage and health bindings.");
            var scene = SceneManager.GetActiveScene();
            GameObject[] roots = scene.GetRootGameObjects();
            var target = roots.SingleOrDefault(root => root.name == "Stationary Nutcracker");
            Require(target && target.activeInHierarchy,
                $"There is no active Stationary Nutcracker in WinterCourt. Scene roots: {string.Join(", ", roots.Select(root => root.name))}.");
            Require(target.GetComponent<CharacterDamageReaction>(), "WinterCourt's live Stationary Nutcracker has no damage reaction binding.");
            arena.targetHealth = target.GetComponent<Health>();
            arena.targetCollider = target.GetComponent<Collider2D>();
            arena.targetActor = target.GetComponentInChildren<DirectionalActor>();
            Require(arena.targetHealth && arena.targetCollider && arena.targetCollider.enabled && arena.targetActor,
                "The stationary nutcracker lacks health, a live collider or directional animations.");
            Require(Mathf.Approximately(arena.playerHealth.CurrentHealth, arena.playerHealth.MaxHealth) &&
                Mathf.Approximately(arena.targetHealth.CurrentHealth, arena.targetHealth.MaxHealth),
                "A character did not enter WinterCourt with full health.");
            report.passed.Add("WinterCourt player and nutcracker bindings, original camera, lighting, collision footprint and local exit interaction");
            return arena;
        }

        static void VerifySourceClips(DirectionalActor actor)
        {
            var controllerClips = new HashSet<AnimationClip>(actor.animator.runtimeAnimatorController.animationClips);
            foreach (string action in Actions)
            foreach (Direction8 direction in Directions)
            {
                string state = action + "_" + direction;
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{ClipFolder}/{state}.anim");
                Require(clip && controllerClips.Contains(clip), $"Orbi's live controller lacks {state}.");
                var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).Single(item => item.propertyName == "m_Sprite");
                var frames = AnimationUtility.GetObjectReferenceCurve(clip, binding);
                Require(frames.Length > 1, $"{state} has no animated sprite sequence.");
                foreach (var frame in frames)
                {
                    var sprite = frame.value as Sprite;
                    Require(sprite && sprite.name.StartsWith(state + "_", StringComparison.Ordinal) &&
                        sprite.rect.size == new Vector2(96, 96) && sprite.pivot == new Vector2(48, 4) &&
                        Mathf.Approximately(sprite.pixelsPerUnit, 43f) && sprite.texture.filterMode == FilterMode.Point,
                        $"{state} has a mismatched facing, pixel scale, foot pivot or texture filter.");
                    report.sourceSpriteKeys++;
                    report.pixelsPerUnit = sprite.pixelsPerUnit;
                }
                if (action.EndsWith("_Throw", StringComparison.Ordinal))
                {
                    var releaseEvents = AnimationUtility.GetAnimationEvents(clip).Where(item =>
                        DirectionalActor.CanonicalSignal(item.stringParameter) == "projectile_spawn").ToArray();
                    Require(releaseEvents.Length == 1 && frames.Any(frame => Mathf.Abs(frame.time - releaseEvents[0].time) < Epsilon),
                        $"{state} has a duplicate or misaligned release event.");
                    report.releaseFrameKeys++;
                }
                report.sourceClips++;
            }
            report.passed.Add("64 directional clips use consistent pixel scale and foot pivots, with 16 release events on sprite keys");
        }

        static void SetUpArena(Arena arena)
        {
            arena.player.KeyboardMouseInput = false;
            arena.player.SetMovement(Vector2.zero);
            Vector3 offset = new Vector3(256, 0, 0);
            arena.body.position += (Vector2)offset;
            arena.camera.transform.position += offset;
            arena.targetHealth.transform.position += offset + Vector3.up * 12f;
            arena.thrower.ProjectileSpawned += arena.snowballs.Add;
            Physics2D.SyncTransforms();
        }

        static IEnumerable<object> VerifyMovement(Arena arena)
        {
            var distinct = new HashSet<Sprite>();
            foreach (Direction8 direction in Directions)
            {
                Vector2 heading = Heading(direction);
                arena.player.SetMovement(heading);
                foreach (object frame in Until(() => arena.actor.CurrentDirection == direction.ToString() &&
                    Mathf.Abs(Vector2.Dot(arena.body.linearVelocity, heading) - arena.player.speed) < Epsilon,
                    $"Walking did not follow {direction}.")) yield return frame;
                yield return null;
                Require(arena.actor.CurrentAction == "Walk" && arena.actor.animator.GetCurrentAnimatorStateInfo(0)
                    .IsName("Base Layer.Walk_" + direction) && distinct.Add(arena.actor.artwork.sprite) &&
                    !arena.actor.artwork.flipX && !arena.actor.artwork.flipY, $"Orbi is using the wrong walking sprite for {direction}.");
                if (direction == Direction8.N) report.cardinalSpeed = arena.body.linearVelocity.magnitude;
                if (direction == Direction8.NE) report.diagonalSpeed = arena.body.linearVelocity.magnitude;
                report.liveMovementDirections++;
            }

            Require(Mathf.Abs(report.cardinalSpeed - report.diagonalSpeed) < Epsilon && report.cardinalSpeed > 0,
                "Moving diagonally changed Orbi's speed.");
            arena.player.SetMovement(new Vector2(-1, -1));
            foreach (object frame in Until(() => arena.actor.CurrentDirection == "SW", "Orbi did not face southwest.")) yield return frame;
            arena.player.SetMovement(Vector2.zero);
            foreach (object frame in Until(() => arena.body.linearVelocity.sqrMagnitude < Epsilon && arena.actor.CurrentAction == "Idle",
                "Orbi did not settle after moving southwest.")) yield return frame;
            yield return null;
            Vector3 foot = arena.actor.artwork.transform.position;
            Vector2 rest = arena.body.position;
            float until = Time.time + 0.35f;
            while (Time.time < until)
            {
                Require(arena.actor.CurrentDirection == "SW" && arena.actor.artwork.sprite.name.StartsWith("Idle_SW_", StringComparison.Ordinal),
                    "Orbi lost southwest facing or displayed another idle direction after stopping.");
                report.southwestIdleDrift = Mathf.Max(report.southwestIdleDrift, Vector2.Distance(arena.body.position, rest),
                    Vector3.Distance(arena.actor.artwork.transform.position, foot));
                yield return null;
            }
            Require(report.southwestIdleDrift < Epsilon, "Orbi's root or artwork anchor drifted while standing southwest.");
            report.passed.Add("Eight live unmirrored walk directions, equal cardinal and diagonal speed, stable southwest idle anchor and facing");
        }

        static IEnumerable<object> VerifyAiming(Arena arena)
        {
            Require(arena.driver.BeginPrepare(), "Orbi couldn't prepare a snowball for the aiming trial.");
            foreach (object frame in Until(() => arena.driver.HasSnowball, "Orbi didn't reach holding for the aiming trial.")) yield return frame;
            foreach (Vector2 movement in new[] { Vector2.zero, Vector2.up })
            {
                arena.player.SetMovement(movement);
                string action = movement == Vector2.zero ? "Snowball_Hold" : "Snowball_Walk";
                int sequence = arena.actor.Sequence;
                foreach (Direction8 direction in Directions)
                {
                    arena.player.SetAim(Heading(direction));
                    yield return null;
                    string state = action + "_" + direction;
                    Require(arena.driver.HasSnowball && arena.actor.Sequence == sequence && arena.actor.Facing == direction &&
                        arena.actor.animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + state) &&
                        arena.actor.artwork.sprite.name.StartsWith(state + "_", StringComparison.Ordinal) &&
                        !arena.actor.artwork.flipX && !arena.actor.artwork.flipY,
                        $"Aiming {direction} did not preserve the held snowball and display {state}.");
                    report.liveAimDirections++;
                }
                Require(Vector2.Distance(arena.body.linearVelocity, movement * arena.player.speed) < Epsilon,
                    "Changing aim headings changed the player's movement velocity.");
            }

            arena.player.SetMovement(Vector2.zero);
            arena.player.SetAim(Heading(Direction8.SW));
            arena.driver.CancelAction();
            foreach (object frame in Until(() => arena.body.linearVelocity.sqrMagnitude < Epsilon,
                "Orbi did not stop moving at the end of the aiming trial.")) yield return frame;
            Require(arena.actor.CurrentAction == "Idle" && !arena.driver.HasSnowball, "Cancelling the held snowball did not restore Idle.");
            report.passed.Add("All eight aim headings displayed independently while standing and moving with a held snowball");
        }

        static IEnumerable<object> VerifyThrow(Arena arena, bool moving)
        {
            Vector2 aim = moving ? new Vector2(1f, 0.25f).normalized : Heading(Direction8.SW);
            Vector2 movement = moving ? Vector2.up : Vector2.zero;
            Direction8 facing = moving ? Direction8.E : Direction8.SW;
            string locomotion = moving ? "Walk" : "Idle";
            string prepare = moving ? "Snowball_Walk_Prepare" : "Snowball_Prepare";
            string hold = moving ? "Snowball_Walk" : "Snowball_Hold";
            string toss = moving ? "Snowball_Walk_Throw" : "Snowball_Throw";

            arena.player.SetMovement(movement);
            arena.player.SetAim(aim);
            Require(arena.driver.CurrentAction == locomotion, $"The {toss} trial did not begin in {locomotion}.");
            float preparationStarted = Time.time;
            int shotCount = arena.snowballs.Count;
            Require(arena.driver.BeginPrepare() && arena.driver.CurrentAction == prepare &&
                arena.actor.Facing == facing && !arena.driver.HasSnowball, $"The {toss} trial failed to start preparation.");

            if (moving)
            {
                int sequence = arena.actor.Sequence;
                foreach (object frame in For(0.1f)) yield return frame;
                float phase = arena.actor.NormalizedTime;
                arena.player.SetMovement(Vector2.zero);
                Require(arena.driver.CurrentAction == "Snowball_Prepare" && arena.actor.Sequence == sequence &&
                    Mathf.Abs(arena.actor.NormalizedTime - phase) < 0.02f, "Stopping reset preparation progress.");
                arena.player.SetMovement(movement);
                Require(arena.driver.CurrentAction == prepare && arena.actor.Sequence == sequence,
                    "Resuming movement reset preparation progress.");
            }

            foreach (object frame in Until(() => arena.driver.CurrentAction == hold, $"{prepare} did not reach {hold}.")) yield return frame;
            float preparation = Time.time - preparationStarted;
            Require(arena.driver.HasSnowball && arena.snowballs.Count == shotCount &&
                Mathf.Abs(preparation - arena.thrower.settings.preparationDuration) <= 0.1f,
                $"{prepare} did not hold a snowball after the configured duration of {arena.thrower.settings.preparationDuration:F2} s.");

            if (moving)
            {
                report.movingPreparationSeconds = preparation;
                arena.player.SetMovement(Vector2.zero);
                Require(arena.driver.HasSnowball && arena.driver.CurrentAction == "Snowball_Hold",
                    "Stopping dropped the held snowball.");
                arena.player.SetMovement(movement);
                Require(arena.driver.HasSnowball && arena.driver.CurrentAction == hold,
                    "Orbi could not resume movement with a held snowball.");
            }
            else report.stationaryPreparationSeconds = preparation;

            Require(arena.driver.RequestThrow() && arena.driver.CurrentAction == toss && arena.actor.Facing == facing,
                $"{hold} did not transition into {toss} with its aim committed.");
            Require(!arena.driver.RequestThrow(), "The same throw accepted a second fire request.");
            arena.player.SetAim(-aim);
            Vector2 throwingStart = arena.body.position;
            foreach (object frame in Until(() => arena.snowballs.Count > shotCount, $"{toss} never spawned a projectile.")) yield return frame;
            var projectile = arena.snowballs[shotCount];
            Vector2 launch = projectile.transform.position;
            Require(arena.snowballs.Count == shotCount + 1 && !arena.driver.HasSnowball && arena.actor.Facing == facing &&
                projectile.Owner == arena.player.transform && Vector2.Distance(projectile.Direction, aim) < Epsilon,
                $"{toss} released more than once, lost its owner or changed the committed aim.");
            Require(Vector2.Distance(launch, arena.thrower.GetReleasePosition(facing, moving)) < 0.15f,
                $"The {toss} projectile did not spawn at the directional hand anchor.");
            arena.actor.OnAnimationSignal("release_snowball");
            VerifyProjectileVisible(arena, projectile);

            Collider2D impacted = null;
            int impacts = 0;
            projectile.Impacted += (_, collider) => { impacted = collider; impacts++; };
            GameObject obstacle = new GameObject(moving ? "QA owner collider" : "QA blocking wall");
            if (moving) obstacle.transform.SetParent(arena.player.transform);
            obstacle.transform.position = launch + aim * (moving ? 0.1f : 1.3f);
            var box = obstacle.AddComponent<BoxCollider2D>();
            box.size = moving ? new Vector2(1.2f, 1.2f) : new Vector2(0.12f, 1.3f);
            if (!moving) obstacle.transform.right = aim;
            MoveTarget(arena, launch + aim * 2.4f);
            Physics2D.SyncTransforms();
            if (moving) Require(box.OverlapPoint(launch), "The owner-collision fixture did not overlap the launched projectile.");

            foreach (object frame in Until(() => !projectile || projectile.DistanceTraveled > 0.01f,
                "The visible snowball did not begin travelling.")) yield return frame;
            Require(projectile, "The snowball disappeared immediately on release.");
            Vector2 travel = ((Vector2)projectile.transform.position - launch).normalized;
            Require(Vector2.Dot(travel, aim) > 0.999f, "The snowball flight did not follow its continuous aim.");
            if (moving)
            {
                report.movingThrowAim = aim;
                report.movingThrowTravel = travel;
                Require(arena.body.position.y - throwingStart.y > 0.1f && arena.body.linearVelocity.y > 0,
                    "Orbi could not keep walking north during its off-axis throw.");
            }

            foreach (object frame in Until(() => !projectile, "The snowball did not end on collision.")) yield return frame;
            Require(impacts == 1 && impacted == (moving ? arena.targetCollider : box),
                moving ? "The snowball hit its owner or missed the stationary nutcracker." : "The wall failed to block the snowball.");
            Require(Mathf.Approximately(arena.playerHealth.CurrentHealth, arena.playerHealth.MaxHealth), "A launched snowball harmed Orbi.");
            float removed = arena.targetHealth.MaxHealth - arena.targetHealth.CurrentHealth;
            Require(Mathf.Abs(removed - (moving ? arena.thrower.settings.damage : 0)) < Epsilon,
                "The snowball damaged a shielded target or applied an incorrect amount of damage.");
            Object.Destroy(obstacle);
            if (moving)
            {
                report.targetHitPointsRemoved = removed;
                Require(arena.targetActor.CurrentAction == "Hit", "The nutcracker did not react to the projectile with Hit.");
            }
            foreach (object frame in Until(() => arena.driver.CurrentAction == locomotion,
                $"{toss} did not return to {locomotion}.")) yield return frame;
            Require(arena.snowballs.Count == shotCount + 1, $"{toss} emitted a duplicate snowball.");
            report.liveSnowballs++;
            report.passed.Add(moving
                ? "Walk to moving preparation and hold, independent off-axis throw, walking preserved, owner collider ignored and one target impact"
                : "Idle to preparation, hold, throw and Idle, visible hand release and one wall impact shielding the nutcracker");
        }

        static void VerifyProjectileVisible(Arena arena, SnowballProjectile projectile)
        {
            var renderer = projectile.Renderer;
            Require(renderer && renderer.enabled && renderer.sprite && renderer.color.a > 0 &&
                renderer.bounds.size.x > 0 && renderer.sortingLayerID == arena.actor.artwork.sortingLayerID &&
                renderer.sprite.texture.filterMode == FilterMode.Point, "The snowball has no visible pixel-art renderer on Orbi's sorting layer.");
            var view = arena.camera.WorldToViewportPoint(renderer.bounds.center);
            Require(view.z > 0 && view.x > 0 && view.x < 1 && view.y > 0 && view.y < 1 &&
                (arena.camera.cullingMask & (1 << renderer.gameObject.layer)) != 0,
                "The live snowball is outside the game camera or its rendering mask.");
            report.projectileWorldWidth = renderer.bounds.size.x;
        }

        static void MoveTarget(Arena arena, Vector2 destination)
        {
            var collider = arena.targetCollider;
            Vector2 center = collider.transform.TransformPoint(collider.offset);
            arena.targetHealth.transform.position += (Vector3)(destination - center);
        }

        static IEnumerable<object> VerifyQueuedRelease(Arena arena)
        {
            arena.player.SetMovement(Vector2.zero);
            arena.player.SetAim(Vector2.left);
            int shotCount = arena.snowballs.Count;
            float queuedAt = Time.time;
            Require(arena.driver.BeginPrepare() && arena.driver.RequestThrow() && !arena.driver.RequestThrow() &&
                arena.driver.CurrentAction == "Snowball_Prepare" && !arena.driver.HasSnowball,
                "Early release failed to queue once without skipping preparation.");
            foreach (object frame in Until(() => arena.snowballs.Count > shotCount, "Queued release did not spawn a snowball.")) yield return frame;
            var projectile = arena.snowballs[shotCount];
            Require(Time.time - queuedAt + Epsilon >= arena.driver.PreparationDuration,
                "A queued throw released before the snowball was prepared.");
            int impacts = 0;
            projectile.Impacted += (_, __) => impacts++;
            foreach (object frame in Until(() => !projectile && arena.driver.CurrentAction == "Idle",
                "The queued throw or its projectile did not finish.", arena.thrower.settings.maximumLifetime + 2f)) yield return frame;
            Require(arena.snowballs.Count == shotCount + 1 && impacts == 0 && !arena.driver.HasSnowball,
                "The queued throw spawned twice or failed to despawn at its configured range or lifetime.");
            report.liveSnowballs++;
            report.passed.Add("One early-release request waits for preparation, releases once and despawns in open space");
        }

        static IEnumerable<object> VerifyHealth(Arena arena)
        {
            foreach (object frame in Until(() => arena.targetActor.CurrentAction == "Idle", "The nutcracker did not recover from Hit.")) yield return frame;
            Require(arena.targetHealth.TryDamage(arena.targetHealth.MaxHealth) && arena.targetHealth.IsDead &&
                arena.targetActor.CurrentAction == "Death" && !arena.targetCollider.enabled,
                "The nutcracker did not enter Death and disable its combat hitbox.");

            Health player = arena.playerHealth;
            int damageEvents = 0;
            int healthEvents = 0;
            int deathEvents = 0;
            player.Damaged += _ => damageEvents++;
            player.HealthChanged += _ => healthEvents++;
            player.Died += _ => deathEvents++;

            int shotCount = arena.snowballs.Count;
            Require(arena.driver.BeginPrepare() && arena.driver.RequestThrow(), "Orbi could not prepare a throw for the interruption trial.");
            var circle = arena.player.GetComponent<CircleCollider2D>();
            Vector2 center = circle.transform.TransformPoint(circle.offset);
            var incoming = Object.Instantiate(arena.thrower.projectilePrefab, center - Vector2.right, Quaternion.identity);
            incoming.Launch(arena.targetHealth.transform, Vector2.right, arena.thrower.settings);
            Collider2D hit = null;
            incoming.Impacted += (_, collider) => hit = collider;
            foreach (object frame in Until(() => !incoming, "The incoming snowball did not finish.")) yield return frame;
            Require(hit == circle && arena.actor.CurrentAction == "Hit" && damageEvents == 1 && healthEvents == 1 &&
                Mathf.Abs(player.MaxHealth - player.CurrentHealth - arena.thrower.settings.damage) < Epsilon,
                "The incoming snowball did not hit Orbi's existing body, remove configured health and start Hit.");

            float afterHit = player.CurrentHealth;
            Require(player.InvulnerabilityDuration > 0 && !player.TryDamage(1f) &&
                Mathf.Approximately(afterHit, player.CurrentHealth) && damageEvents == 1 && healthEvents == 1,
                "A repeated hit bypassed the temporary invulnerability window.");
            foreach (object frame in Until(() => arena.actor.CurrentAction == "Idle", "Orbi did not recover from Hit.")) yield return frame;
            Require(arena.snowballs.Count == shotCount && !arena.driver.HasSnowball, "Taking a hit failed to cancel a queued throw.");
            foreach (object frame in For(player.InvulnerabilityDuration)) yield return frame;
            Require(player.TryDamage(1f) && damageEvents == 2 && healthEvents == 2,
                "Orbi remained invulnerable after the configured duration.");
            Require(player.TryHeal(player.MaxHealth) && Mathf.Approximately(player.CurrentHealth, player.MaxHealth) &&
                damageEvents == 2 && healthEvents == 3 && !player.TryHeal(1f), "Healing did not restore and cap Orbi's health.");

            foreach (object frame in For(player.InvulnerabilityDuration + 0.05f)) yield return frame;
            arena.player.SetMovement(Vector2.up);
            Require(player.TryDamage(player.MaxHealth * 2f) && player.IsDead && player.CurrentHealth == 0 &&
                arena.actor.CurrentAction == "Death" && !arena.driver.MovementAllowed && !arena.player.enabled &&
                !arena.driver.BeginPrepare() && !player.TryHeal(1f) && !player.TryDamage(1f) &&
                deathEvents == 1 && damageEvents == 3 && healthEvents == 4, "Death did not play once and lock Orbi's actions and health.");
            foreach (object frame in For(0.2f)) yield return frame;
            Require(arena.body.linearVelocity.sqrMagnitude < Epsilon && arena.actor.CurrentAction == "Death" &&
                arena.targetActor.CurrentAction == "Death" && arena.snowballs.Count == shotCount,
                "A dead character continued moving, firing or left its death pose.");
            report.passed.Add("Projectile damage on both characters, Hit recovery, queued throw cancellation, temporary invulnerability, capped healing and lasting death");
        }

        static IEnumerable<object> VerifyThrowMatrix(Arena arena)
        {
            Vector2 origin = arena.body.position;
            MoveTarget(arena, origin + new Vector2(25, 25));
            foreach (bool moving in new[] { false, true })
            foreach (Direction8 facing in Directions)
            {
                arena.player.SetMovement(Vector2.zero);
                arena.body.linearVelocity = Vector2.zero;
                arena.body.position = origin;
                Physics2D.SyncTransforms();
                yield return null;

                Vector2 heading = Heading(facing);
                Vector2 movement = moving ? Vector2.up : Vector2.zero;
                string prepare = moving ? "Snowball_Walk_Prepare" : "Snowball_Prepare";
                string hold = moving ? "Snowball_Walk" : "Snowball_Hold";
                string toss = moving ? "Snowball_Walk_Throw" : "Snowball_Throw";
                string locomotion = moving ? "Walk" : "Idle";
                string label = toss + "_" + facing;
                arena.player.SetMovement(movement);
                arena.player.SetAim(heading);
                int previousShots = arena.snowballs.Count;
                Require(arena.driver.BeginPrepare() && arena.actor.CurrentAction == prepare && arena.actor.Facing == facing,
                    $"{label} failed to prepare in its directional state.");
                foreach (object frame in Until(() => arena.actor.CurrentAction == hold, $"{label} did not reach {hold}.")) yield return frame;
                Require(arena.driver.RequestThrow() && arena.actor.CurrentAction == toss && arena.actor.Facing == facing,
                    $"{label} failed to start its real throw.");

                int sequence = arena.actor.Sequence;
                bool switchAfterRelease = moving && facing == Direction8.SW;
                if (switchAfterRelease)
                {
                    foreach (object frame in For(0.06f)) yield return frame;
                    arena.player.SetMovement(Vector2.zero);
                    Require(arena.actor.CurrentAction == "Snowball_Throw" && arena.actor.Sequence == sequence &&
                        arena.snowballs.Count == previousShots, "Stopping during the southwest throw reset or preempted release.");
                }

                foreach (object frame in Until(() => arena.snowballs.Count > previousShots, $"{label} did not spawn a snowball.")) yield return frame;
                var projectile = arena.snowballs[previousShots];
                Require(arena.snowballs.Count == previousShots + 1 && arena.actor.Sequence == sequence && arena.actor.Facing == facing &&
                    projectile.Owner == arena.player.transform && Vector2.Distance(projectile.Direction, heading) < Epsilon,
                    $"{label} did not keep its owner, committed aim or exactly one release.");
                VerifyProjectileVisible(arena, projectile);

                if (switchAfterRelease)
                {
                    arena.player.SetMovement(movement);
                    Require(arena.actor.CurrentAction == toss && arena.actor.Sequence == sequence && !arena.driver.HasSnowball,
                        "Starting to move after the southwest release reset the throw or restored the already released snowball.");
                }

                foreach (object frame in Until(() => !projectile || projectile.DistanceTraveled > 0.01f,
                    $"{label} did not begin travelling.")) yield return frame;
                Require(projectile, $"{label} hit an unexpected obstacle or disappeared prematurely.");
                Object.Destroy(projectile.gameObject);
                foreach (object frame in Until(() => arena.actor.CurrentAction == locomotion, $"{label} did not end in {locomotion}.")) yield return frame;
                Require(arena.snowballs.Count == previousShots + 1, $"{label} released a duplicate projectile.");
                report.liveSnowballs++;
                if (moving) report.movingThrowDirections++;
                else report.stationaryThrowDirections++;
            }

            arena.player.SetMovement(Vector2.zero);
            foreach (object frame in Until(() => arena.body.linearVelocity.sqrMagnitude < Epsilon,
                "Orbi could not settle at the end of the throw matrix.")) yield return frame;
            report.passed.Add("Eight standing and eight moving real launches, including a southwest throw that switched clips before and after its single release");
        }

        static Vector2 Heading(Direction8 direction)
        {
            float angle = (int)direction * 45f * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
        }

        static IEnumerable<object> Until(Func<bool> done, string failure, float seconds = 5f)
        {
            float end = Time.time + seconds;
            while (!done())
            {
                Require(Time.time < end, failure);
                yield return null;
            }
        }

        static IEnumerable<object> For(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}

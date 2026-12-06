using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace WinterCourtAnimation
{
    [InitializeOnLoad]
    public static class AnimationPlayModeChecks
    {
        const string Scope = "WinterCourt.AnimationPlayModeChecks.";
        const string MainScene = "Assets/WinterCourt/Scenes/Atlas/WinterCourt.unity";
        const string Projectile = "projectile_spawn";

        [Serializable]
        sealed class Report
        {
            public string unityVersion = Application.unityVersion;
            public int elapsedPlayFrames;
            public int previewClips;
            public int previewFrames;
            public int animatorDirections;
            public int phaseChanges;
            public int idleThrowSequences;
            public int movingThrowSequences;
            public int observedProjectileCallbacks;
            public int enemyAttackSignals;
            public int shutdownSignals;
            public bool reloadSignal;
            public bool queuedThrow;
            public bool diagonalSpeed;
            public bool mainSceneStarted;
            public bool mainSceneLighting;
            public bool mainSceneCollision;
            public int enemyPrefabsPlacedInMainScene;
            public List<string> checks = new List<string>();
            public List<string> warnings = new List<string>();
            public List<string> errors = new List<string>();
        }

        static Report report;
        static IEnumerator checks;
        static int lastFrame;
        static double deadline;
        static float captureDeltaTime;

        static AnimationPlayModeChecks()
        {
            EditorApplication.playModeStateChanged += StateChanged;
        }

        [MenuItem("WinterCourt/Animations/Run Play Mode verification")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before running the suite.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var start = AssetDatabase.LoadAssetAtPath<SceneAsset>(AnimationTestBuilder.ScenePath);
            if (!start)
                throw new FileNotFoundException("Build AnimationTest before running the suite.", AnimationTestBuilder.ScenePath);

            DirectionalRuntimeChecks.VerifyDirections();
            SessionState.SetString(Scope + "originalStartScene",
                AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetBool(Scope + "active", true);
            SessionState.SetBool(Scope + "passed", false);
            EditorSceneManager.playModeStartScene = start;
            EditorApplication.isPlaying = true;
        }

        // Omit -quit so the suite can finish Play Mode before exiting.
        public static void RunBatch() => Run();

        static void StateChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Scope + "active", false))
                return;

            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                report = new Report();
                checks = Verify();
                lastFrame = Time.frameCount;
                deadline = EditorApplication.timeSinceStartup + 180;
                captureDeltaTime = Time.captureDeltaTime;
                Time.captureDeltaTime = 1f / 60f;
                Application.logMessageReceived += RecordLog;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.ExitingPlayMode && checks != null)
            {
                Finish("Play Mode ended before verification was complete.", false);
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                var path = SessionState.GetString(Scope + "originalStartScene", "");
                EditorSceneManager.playModeStartScene =
                    path.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
                var passed = SessionState.GetBool(Scope + "passed", false);
                SessionState.EraseBool(Scope + "active");
                SessionState.EraseBool(Scope + "passed");
                SessionState.EraseString(Scope + "originalStartScene");
                if (Application.isBatchMode)
                    EditorApplication.Exit(passed ? 0 : 1);
            }
        }

        static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > deadline)
                    throw new TimeoutException("Play Mode verification timed out.");
                if (lastFrame == Time.frameCount)
                    return;
                lastFrame = Time.frameCount;
                report.elapsedPlayFrames++;
                if (!checks.MoveNext())
                    Finish(null, true);
            }
            catch (Exception error)
            {
                Finish(error.ToString(), true);
            }
        }

        static void Finish(string error, bool stopPlayMode)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= RecordLog;
            Time.captureDeltaTime = captureDeltaTime;
            (checks as IDisposable)?.Dispose();
            checks = null;
            if (error != null)
                report.errors.Add(error);

            try
            {
                var folder = Environment.GetEnvironmentVariable("WCA_REPORT_ROOT");
                if (string.IsNullOrWhiteSpace(folder))
                    folder = Directory.GetParent(Application.dataPath).FullName;
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, "IntegrationPlayMode.json");
                File.WriteAllText(path, JsonUtility.ToJson(report, true));
                SessionState.SetBool(Scope + "passed", report.errors.Count == 0);
                if (report.errors.Count == 0)
                    Debug.Log($"Play Mode verified {report.previewClips} clips and {report.previewFrames} sampled sprite keys. {path}");
                else
                    Debug.LogError($"Play Mode verification failed. {path}\n{string.Join("\n", report.errors)}");
            }
            catch (Exception writeError)
            {
                Debug.LogException(writeError);
            }
            finally
            {
                if (stopPlayMode) EditorApplication.isPlaying = false;
            }
        }

        static void RecordLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                report.errors.Add(message + (string.IsNullOrEmpty(stack) ? "" : "\n" + stack));
            else if (type == LogType.Warning && !report.warnings.Contains(message))
                report.warnings.Add(message);
        }

        static IEnumerator Verify()
        {
            yield return null;
            var scene = SceneManager.GetActiveScene();
            Require(scene.path == AnimationTestBuilder.ScenePath, "AnimationTest did not start in Play Mode.");
            var panel = One<AnimationTestPanel>(scene);
            var actors = All<DirectionalActor>(scene).ToDictionary(actor => actor.character, StringComparer.Ordinal);
            var orbi = actors["Orbi"];
            var driver = orbi.GetComponent<OrbiAnimationDriver>();
            Require(driver != null && actors.Count == 6, "AnimationTest does not provide six actors and an Orbi driver.");

            VerifyPreview(panel, actors);
            panel.enabled = false;
            yield return null;
            VerifyLiveAnimators(actors);
            VerifyMovement(panel, orbi);
            foreach (Direction8 direction in Enum.GetValues(typeof(Direction8)))
            {
                foreach (bool moving in new[] { false, true })
                {
                    var sequence = VerifyOrbiThrow(orbi, driver, direction, moving);
                    while (sequence.MoveNext()) yield return null;
                }
            }

            var queued = VerifyQueuedOrbiThrow(orbi, driver);
            while (queued.MoveNext()) yield return null;

            var attacks = VerifyEnemySignals(actors);
            while (attacks.MoveNext()) yield return null;

            report.checks.Add("AnimationTest sampled all 480 clips and exercised the live Animator on each of the six actors.");
            EditorSceneManager.LoadSceneInPlayMode(MainScene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            VerifyMainScene(SceneManager.GetActiveScene());
        }

        static void VerifyPreview(AnimationTestPanel panel, Dictionary<string, DirectionalActor> actors)
        {
            var actorsByName = AnimationTestPanel.Characters;
            for (int actorIndex = 0; actorIndex < actorsByName.Length; actorIndex++)
            {
                string character = actorsByName[actorIndex];
                var actor = actors[character];
                foreach (string action in actor.actions)
                foreach (string direction in AnimationTestPanel.Directions)
                {
                    string id = character + "." + action + "." + direction;
                    Require(panel.SelectClip(actorIndex, action, direction), $"Preview could not select {id}.");
                    var clip = panel.CurrentClip;
                    Require(clip.name == action + "_" + direction || clip.name == character + "_" + action + "_" + direction,
                        $"The preview selected {clip.name} for {id}.");
                    var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip)
                        .Single(curve => curve.propertyName == "m_Sprite" && curve.type == typeof(SpriteRenderer));
                    var keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
                    Require(keys.Length == panel.FrameCount, $"Preview frame count is wrong for {id}.");
                    foreach (var marker in clip.events)
                    {
                        int position = Mathf.RoundToInt(marker.time * clip.frameRate);
                        Require(position >= 0 && position < panel.FrameCount, $"Preview event is outside {id}.");
                        panel.SeekFrame(position);
                        Require(!string.IsNullOrEmpty(panel.LastPreviewSignal), $"Event frame is hidden in {id}.");
                    }

                    panel.SetLooping(true);
                    panel.SeekFrame(0);
                    panel.StepFrame(-1);
                    Require(panel.CurrentFrame == panel.FrameCount, $"Preview single-frame looping is wrong for {id}.");
                    for (int i = 0; i < panel.FrameCount; i++)
                    {
                        panel.SeekFrame(i);
                        Require(panel.CurrentFrame == i + 1 && actor.artwork.sprite == keys[i].value &&
                            !actor.artwork.flipX && !actor.artwork.flipY, $"Preview rendered the wrong frame in {id} at {i + 1}.");
                        report.previewFrames++;
                    }
                    report.previewClips++;
                }
            }
            Require(report.previewClips == 480 && report.previewFrames == 7776, "The Play Mode preview totals do not match the task.");
        }

        static void VerifyLiveAnimators(Dictionary<string, DirectionalActor> actors)
        {
            foreach (var actor in actors.Values)
            {
                string walk = actor.character == "Robot_Snowman" ? "Move" : "Walk";
                var animator = actor.animator;
                foreach (string action in new[] { "Idle", walk })
                {
                    Require(actor.RestartAction(action), $"Cannot play {actor.character}.{action}.");
                    var poses = new HashSet<Sprite>();
                    foreach (Direction8 facing in Enum.GetValues(typeof(Direction8)))
                    {
                        Require(actor.SetDirection(facing), $"Missing {actor.character}.{action}.{facing}.");
                        actor.Seek(0f);
                        var state = animator.GetCurrentAnimatorStateInfo(0);
                        Require(state.IsName("Base Layer." + action + "_" + facing) &&
                            animator.GetCurrentAnimatorClipInfo(0).Length == 1 &&
                            actor.artwork.sprite && poses.Add(actor.artwork.sprite) &&
                            !actor.artwork.flipX && !actor.artwork.flipY,
                            $"{actor.character}.{action}.{facing} did not show one distinct unmirrored directional state.");
                        actor.SetFacing(Vector2.zero);
                        Require(actor.CurrentDirection == facing.ToString(), $"{actor.character} lost its last direction at rest.");
                        report.animatorDirections++;
                    }
                }

                actor.Seek(0.37f);
                int sequence = actor.Sequence;
                Require(actor.SetDirection(Direction8.E), $"{actor.character} cannot turn during movement.");
                animator.Update(0);
                var rotated = animator.GetCurrentAnimatorStateInfo(0);
                Require(rotated.IsName("Base Layer." + walk + "_E") &&
                    Mathf.Abs(rotated.normalizedTime - 0.37f) < 0.02f && sequence == actor.Sequence,
                    $"{actor.character} did not retain its movement phase while turning.");
                report.phaseChanges++;
            }
        }

        static void VerifyMovement(AnimationTestPanel panel, DirectionalActor orbi)
        {
            var root = orbi.transform;
            Vector3 origin = root.position;
            const float step = .25f;
            Vector3 straight = panel.ApplyMovement(Vector2.right, step) - origin;
            root.position = origin;
            Vector3 diagonal = panel.ApplyMovement(Vector2.one, step) - origin;
            root.position = origin;
            panel.ApplyMovement(Vector2.zero, step);
            report.diagonalSpeed = Mathf.Abs(straight.magnitude - diagonal.magnitude) < 0.0001f && straight.magnitude > 0;
            Require(report.diagonalSpeed, "AnimationTest increases Orbi's movement speed diagonally.");
        }

        static IEnumerator VerifyOrbiThrow(DirectionalActor orbi, OrbiAnimationDriver driver, Direction8 facing, bool moving)
        {
            Vector2 aim = Heading(facing);
            Vector2 movement = moving ? aim : Vector2.zero;
            string locomotion = moving ? "Walk" : "Idle";
            string prepare = moving ? "Snowball_Walk_Prepare" : "Snowball_Prepare";
            string hold = moving ? "Snowball_Walk" : "Snowball_Hold";
            string toss = moving ? "Snowball_Walk_Throw" : "Snowball_Throw";
            string label = orbi.character + "." + toss + "." + facing;
            int releases = 0;
            int completions = 0;
            void Listen(string signal)
            {
                if (orbi.CurrentAction != toss) return;
                if (signal == Projectile) releases++;
                if (signal == "action_end") completions++;
            }

            orbi.AnimationSignal += Listen;
            try
            {
                driver.ClearAim();
                driver.SetMotion(movement, moving);
                driver.SetAim(aim, true);
                driver.ResetToLocomotion();
                orbi.SetPlaybackSpeed(3f);
                Require(orbi.CurrentAction == locomotion && orbi.CurrentDirection == facing.ToString(),
                    $"{label} did not begin at the expected locomotion state.");
                Require(driver.BeginPrepare() && orbi.CurrentAction == prepare, $"{label} did not enter preparation.");
                var waiting = WaitUntil(() => orbi.CurrentAction == hold, label + " did not reach holding.");
                while (waiting.MoveNext()) yield return null;

                Require(driver.HasSnowball, $"{label} reached holding without a snowball.");
                if (moving)
                {
                    driver.SetMotion(Vector2.zero, false);
                    Require(driver.HasSnowball && orbi.CurrentAction == "Snowball_Hold",
                        $"{label} cannot stop while holding a snowball.");
                    driver.SetMotion(movement, true);
                    Require(driver.HasSnowball && orbi.CurrentAction == hold,
                        $"{label} cannot resume movement with a snowball.");
                }
                Require(driver.RequestThrow() && orbi.CurrentAction == toss, $"{label} did not enter throwing.");
                var released = WaitUntil(() => releases > 0, label + " did not dispatch its imported release frame.");
                while (released.MoveNext()) yield return null;

                int sequence = orbi.Sequence;
                driver.SetAim(-aim, true);
                orbi.OnAnimationSignal("release_snowball");
                Require(orbi.CurrentDirection == facing.ToString() && orbi.Sequence == sequence &&
                    releases == 1 && !driver.HasSnowball, $"{label} released twice or changed its committed facing.");
                var finished = WaitUntil(() => orbi.CurrentAction == locomotion, label + " did not resume locomotion.");
                while (finished.MoveNext()) yield return null;

                Require(releases == 1 && completions == 1, $"{label} dispatched duplicate or missing one-shot callbacks.");
                report.observedProjectileCallbacks += releases;
                if (moving) report.movingThrowSequences++;
                else report.idleThrowSequences++;
            }
            finally
            {
                orbi.AnimationSignal -= Listen;
            }
        }

        static IEnumerator VerifyQueuedOrbiThrow(DirectionalActor orbi, OrbiAnimationDriver driver)
        {
            int releases = 0;
            void Listen(string signal) { if (signal == Projectile) releases++; }
            orbi.AnimationSignal += Listen;
            try
            {
                driver.ClearAim();
                driver.SetMotion(Vector2.zero, false);
                driver.ResetToLocomotion();
                Require(driver.BeginPrepare() && driver.RequestThrow(), "Mouse release during preparation did not queue a throw.");
                var waiting = WaitUntil(() => releases > 0 && orbi.CurrentAction == "Idle", "Queued throw did not release and return to Idle.");
                while (waiting.MoveNext()) yield return null;
                Require(releases == 1, "Queued throw dispatched the projectile more than once.");
                report.queuedThrow = true;
            }
            finally
            {
                orbi.AnimationSignal -= Listen;
            }
        }

        static IEnumerator VerifyEnemySignals(Dictionary<string, DirectionalActor> actors)
        {
            var attacks = new[]
            {
                ("Nutcracker_Infantry", "Punch", "damage"), ("Nutcracker_Guard", "HeavySlam", "damage"),
                ("Nutcracker_Shooter", "Fire", Projectile), ("Robot_Snowman", "Attack", "damage"),
                ("Nutcracker_King", "GroundSlam", "ground_slam")
            };
            var active = attacks.Select(item => new Probe(actors[item.Item1], item.Item2, item.Item3)).ToArray();
            try
            {
                foreach (Probe probe in active) probe.Start();
                var waiting = WaitUntil(() => active.All(probe => probe.Finished), "Some enemy attack states never finished.");
                while (waiting.MoveNext()) yield return null;
                foreach (Probe probe in active)
                {
                    Require(probe.Signals == 1, $"{probe.Actor.character}.{probe.Action} missed or duplicated {probe.Signal}.");
                    report.enemyAttackSignals++;
                }
            }
            finally
            {
                foreach (Probe probe in active) probe.Dispose();
            }

            var deaths = actors.Values.Select(actor => new Probe(actor, "Death", "shutdown")).ToArray();
            var reload = new Probe(actors["Nutcracker_Shooter"], "Reload", "reload_done");
            try
            {
                foreach (Probe probe in deaths) probe.Start();
                var waiting = WaitUntil(() => deaths.All(probe => probe.Finished), "Some shutdown states never finished.");
                while (waiting.MoveNext()) yield return null;
                foreach (Probe probe in deaths)
                {
                    Require(probe.Signals == 1, $"{probe.Actor.character}.Death missed or duplicated shutdown.");
                    report.shutdownSignals++;
                    probe.Dispose();
                }

                reload.Start();
                waiting = WaitUntil(() => reload.Finished, "Shooter Reload did not finish.");
                while (waiting.MoveNext()) yield return null;
                report.reloadSignal = reload.Signals == 1;
                Require(report.reloadSignal, "Shooter Reload missed or duplicated reload_done.");
            }
            finally
            {
                foreach (Probe probe in deaths) probe.Dispose();
                reload.Dispose();
            }
        }

        sealed class Probe : IDisposable
        {
            public readonly DirectionalActor Actor;
            public readonly string Action;
            public readonly string Signal;
            public int Signals;
            public bool Finished;

            public Probe(DirectionalActor actor, string action, string signal)
            {
                Actor = actor;
                Action = action;
                Signal = signal;
            }

            public void Start()
            {
                Actor.AnimationSignal += OnSignal;
                Actor.ActionFinished += OnFinish;
                Actor.SetPlaybackSpeed(3);
                Require(Actor.SetDirection(Direction8.E) && Actor.RestartAction(Action),
                    $"{Actor.character} cannot start {Action}_E.");
            }

            void OnSignal(string signal) { if (signal == Signal) Signals++; }
            void OnFinish(string action) { if (action == Action) Finished = true; }
            public void Dispose()
            {
                Actor.AnimationSignal -= OnSignal;
                Actor.ActionFinished -= OnFinish;
            }
        }

        static void VerifyMainScene(Scene scene)
        {
            Require(scene.path == MainScene, "WinterCourt failed to load in Play Mode.");
            var walker = One<OrbiWalker>(scene);
            var camera = One<CourtCamera>(scene).GetComponent<Camera>();
            var actor = walker.GetComponentInChildren<DirectionalActor>();
            var body = walker.GetComponent<Rigidbody2D>();
            var boots = walker.GetComponent<CircleCollider2D>();
            var boundaries = All<Collider2D>(scene).Where(collider => collider.gameObject.name == "Walkable courtyard boundary").ToArray();
            Require(actor && actor.character == "Orbi" && actor.animator.isInitialized &&
                actor.CurrentAction == "Idle" && actor.CurrentDirection == "S" && actor.artwork.sprite &&
                camera && camera.isActiveAndEnabled && camera.orthographic, "WinterCourt camera or Orbi did not initialize.");
            report.mainSceneStarted = true;
            var material = actor.artwork.sharedMaterial;
            bool headless = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
            report.mainSceneLighting = walker.GetComponentInChildren<OrbiLighting>() && material && material.shader &&
                (headless || material.shader.isSupported) && All<ArchiveLamp>(scene).Any();
            Require(report.mainSceneLighting, "WinterCourt's original sprite materials or lighting objects could not initialize.");
            RaycastHit2D[] hits = new RaycastHit2D[12];
            var filter = new ContactFilter2D { useTriggers = false };
            int hitCount = boots && boots.enabled ? boots.Cast(Vector2.down, filter, hits, 4f) : 0;
            report.mainSceneCollision = body && body.simulated &&
                hits.Take(hitCount).Any(hit => boundaries.Contains(hit.collider));
            Require(report.mainSceneCollision, "Orbi's collider did not detect the original courtyard boundary.");
            if (headless)
                report.warnings.Add("Null graphics device: camera and lighting bindings were checked, actual rendered pixels require a graphical Editor.");

            foreach (string name in AnimationTestPanel.Characters.Skip(1))
            {
                var path = $"Assets/WinterCourt/AnimationIntegration/Generated/Prefabs/{name}.prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Require(prefab, $"{name} has no placeable prefab.");
                var enemy = Object.Instantiate(prefab, walker.transform.position + Vector3.up * 2, Quaternion.identity);
                var other = enemy.GetComponentInChildren<DirectionalActor>();
                Require(enemy.scene == scene && other && other.artwork.sprite && other.artwork.sharedMaterial &&
                    camera.WorldToViewportPoint(other.transform.position).z > 0, $"{name} could not be placed in WinterCourt.");
                Require((other.artwork.transform.lossyScale - actor.artwork.transform.lossyScale).sqrMagnitude < .000001f,
                    $"{name} does not use the game's common actor scale.");
                report.enemyPrefabsPlacedInMainScene++;
                Object.Destroy(enemy);
            }
            report.checks.Add("WinterCourt started in Play Mode with its existing camera, colliders and lighting. All five enemy prefabs were instantiated temporarily.");
        }

        static T One<T>(Scene scene) where T : Component => All<T>(scene).Single();
        static IEnumerable<T> All<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true));

        static Vector2 Heading(Direction8 direction)
        {
            float radians = (int)direction * 45f * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
        }

        static IEnumerator WaitUntil(Func<bool> condition, string error)
        {
            for (int frame = 0; frame < 180; frame++)
            {
                if (condition()) yield break;
                yield return null;
            }
            throw new TimeoutException(error);
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}

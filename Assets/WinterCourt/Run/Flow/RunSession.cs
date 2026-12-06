using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtCombat;

namespace WinterCourtRun
{
    public enum RunPhase { Menu, Tutorial, Waves, Boss, Result }

    [DisallowMultipleComponent, DefaultExecutionOrder(-60)]
    public sealed class RunSession : MonoBehaviour
    {
        public const string MenuScene = "MainMenu";
        public const string CourtyardScene = "WinterCourt";
        public const string BossScene = "FrozenMine";
        public const string BestScoreKey = "WinterCourt.Run.BestScore";
        public const string TutorialCompletedKey = "WinterCourt.Run.TutorialCompleted";
        const float GateReach = 0.8f;
        const string NorthExitName = "nextlevel";

        RunWaveSettings settings;
        RunWaveDirector waves;
        RunUi ui;
        RunCutsceneShot cutsceneShot;
        Collider2D northGate;
        bool loading;
        bool skipTutorial;
        bool trainingChestStarted;
        bool waveActive;
        bool waveCleared;
        bool playerInputBlocked;
        bool playerInputBeforeBlock;
        bool timeBlocked;
        bool ending;
        bool bossKillCounted;
        int scoreBonus;
        float cutsceneElapsed;
        float cutsceneDuration;
        float nextWaveAt;
        int countdownSound;
        public int WaveCountdown => IsRunning && Phase == RunPhase.Waves && waveCleared && Wave < TotalWaves
            ? Mathf.Max(0, Mathf.CeilToInt(nextWaveAt - Time.time)) : 0;
        float timeScaleBeforeBlock = 1;

        public static RunSession Instance { get; private set; }
        public RunPhase Phase { get; private set; } = RunPhase.Menu;
        public RunEconomy Economy { get; private set; }
        public RunUpgrades Upgrades { get; private set; }
        public RunTutorial Tutorial { get; private set; }
        public OrbiWalker Player { get; private set; }
        public KingBrain Boss { get; private set; }
        public RunCutscene Cutscene { get; private set; }
        public float CutsceneProgress => Cutscene == RunCutscene.None ? 0 : Mathf.Clamp01(cutsceneElapsed / cutsceneDuration);
        public bool IsRunning => !loading && !ending && Cutscene == RunCutscene.None &&
            (Phase is RunPhase.Tutorial or RunPhase.Waves or RunPhase.Boss);
        public bool GameplayBlocked => loading || ending || Cutscene != RunCutscene.None || Paused || SkillOpen || Phase == RunPhase.Result;
        public bool Paused { get; private set; }
        public bool SkillOpen { get; private set; }
        public bool Won { get; private set; }
        public bool GateOpen => IsRunning && Phase == RunPhase.Waves && waveCleared && Wave >= TotalWaves;
        public int Wave { get; private set; }
        public int TotalWaves => settings != null && settings.waves != null ? settings.waves.Length : 0;
        public int EnemiesRemaining => waves?.Remaining ?? 0;
        public int Kills { get; private set; }
        public int Score => settings == null ? 0 : Kills * settings.pointsPerEnemy + Economy.OpenedChests * settings.pointsPerChest + scoreBonus;
        public int BestScore => PlayerPrefs.GetInt(BestScoreKey, 0);
        public bool TutorialCompleted => PlayerPrefs.GetInt(TutorialCompletedKey, 0) != 0;
        public float Elapsed { get; private set; }
        public float StoryElapsed { get; private set; }
        public bool NearNorthGate => Player != null && northGate != null &&
            ((Vector2)Player.transform.position - northGate.ClosestPoint(Player.transform.position)).sqrMagnitude <= GateReach * GateReach;
        public Vector2 NorthGatePosition => northGate != null ?
            new Vector2(northGate.bounds.center.x, northGate.bounds.min.y - 0.57f) : default;
        public string ObjectiveKey => Phase switch
        {
            RunPhase.Tutorial => Tutorial.ObjectiveKey,
            RunPhase.Waves => GateOpen ? "objective.gate" : "objective.waves",
            RunPhase.Boss => "objective.boss",
            _ => string.Empty
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            // Direct scene loads stay available for combat previews and the map tour.
            if (SceneManager.GetActiveScene().name == MenuScene && Instance == null)
                new GameObject("WinterCourt Run").AddComponent<RunSession>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            settings = Resources.Load<RunWaveSettings>("WinterCourtRunWaves");
            Economy = gameObject.AddComponent<RunEconomy>();
            Upgrades = gameObject.AddComponent<RunUpgrades>();
            Tutorial = gameObject.AddComponent<RunTutorial>();
            CombatEvents.EnemyKilled += EnemyKilled;
            CombatEvents.PlayerDied += PlayerDied;
            CombatEvents.BossDefeated += BossDefeated;
            SceneManager.sceneLoaded += SceneLoaded;
            ui = gameObject.AddComponent<RunUi>();
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            CombatEvents.EnemyKilled -= EnemyKilled;
            CombatEvents.PlayerDied -= PlayerDied;
            CombatEvents.BossDefeated -= BossDefeated;
            SceneManager.sceneLoaded -= SceneLoaded;
            ClearCutscene();
            ReleaseTime();
            Instance = null;
        }

        public void StartGame(bool skipTutorial = false)
        {
            if (loading || (Phase != RunPhase.Menu && Phase != RunPhase.Result && !Paused)) return;
            if (settings == null || !settings.HasEnemies || !CanLoad(CourtyardScene)) return;

            ResetProgress(skipTutorial);
            Phase = skipTutorial ? RunPhase.Waves : RunPhase.Tutorial;
            Load(CourtyardScene);
        }

        public void ReturnToMenu()
        {
            if (loading || Phase == RunPhase.Menu || !CanLoad(MenuScene)) return;
            ResetProgress(true);
            Phase = RunPhase.Menu;
            Load(MenuScene);
        }

        void ResetProgress(bool skip)
        {
            LeaveMap();
            Economy.ResetRun();
            Upgrades.ResetRun();
            Tutorial.ResetRun(skip);
            skipTutorial = skip;
            trainingChestStarted = false;
            waveActive = false;
            waveCleared = false;
            bossKillCounted = false;
            scoreBonus = 0;
            Wave = 0;
            Kills = 0;
            Elapsed = 0;
            StoryElapsed = 0;
            Won = false;
        }

        public void SetPaused(bool paused)
        {
            if (!IsRunning) return;
            Paused = paused;
            if (paused) SkillOpen = false;
            ApplyOverlayState();
        }

        public void SetSkillOpen(bool open)
        {
            if (!IsRunning) return;
            SkillOpen = open;
            if (open) Paused = false;
            ApplyOverlayState();
        }

        public bool TryGate()
        {
            if (!GateOpen || GameplayBlocked || !NearNorthGate || !CanLoad(BossScene)) return false;

            Upgrades.CaptureHealth();
            LeaveMap();
            Phase = RunPhase.Boss;
            Load(BossScene);
            return true;
        }

        void Update()
        {
            if (Cutscene != RunCutscene.None)
            {
                float watched = Mathf.Min(Time.unscaledDeltaTime, cutsceneDuration - cutsceneElapsed);
                cutsceneElapsed += watched;
                StoryElapsed += watched;
                if (Input.GetKeyDown(KeyCode.Escape) || cutsceneElapsed >= cutsceneDuration)
                    SkipCutscene();
                else if (Cutscene == RunCutscene.KingArrival && CutsceneProgress >= RunCutsceneShot.KingRevealAt && Boss != null && !Boss.IsEngaged)
                    Boss.Reveal();
                return;
            }

            if (!IsRunning) return;

            if (Input.GetKeyDown(KeyCode.Escape) && (ui == null || !ui.CloseSubmenu()))
            {
                if (SkillOpen) SetSkillOpen(false);
                else SetPaused(!Paused);
            }
            else if (!Paused && Input.GetKeyDown(KeyCode.Tab))
                SetSkillOpen(!SkillOpen);

            if (GameplayBlocked) return;
            Elapsed += Time.deltaTime;

            if (Phase == RunPhase.Tutorial)
                TickTutorial();
            else if (Phase == RunPhase.Waves)
                TickWaves();
        }

        void LateUpdate() => cutsceneShot?.Render(CutsceneProgress);

        void PlayCutscene(RunCutscene sequence)
        {
            Cutscene = sequence;
            cutsceneElapsed = 0;
            cutsceneDuration = sequence switch
            {
                RunCutscene.Intro => 15f,
                RunCutscene.KingArrival => 6.8f,
                RunCutscene.Epilogue => Mathf.Clamp(11f + settings.victoryPresentation, 10f, 15f),
                _ => 2.2f
            };

            ApplyOverlayState();
            cutsceneShot = new RunCutsceneShot(Camera.main, sequence, Player, Boss, settings.infantry);
            cutsceneShot.Render(0);
        }

        public void SkipCutscene()
        {
            RunCutscene finished = Cutscene;
            if (finished == RunCutscene.None) return;
            if (finished == RunCutscene.KingArrival && Boss != null && !Boss.IsEngaged)
                Boss.Reveal();

            ClearCutscene();
            if (finished is RunCutscene.Epilogue or RunCutscene.Defeat) FinishResult();
            else ApplyOverlayState();
        }

        void ClearCutscene()
        {
            cutsceneShot?.Restore();
            cutsceneShot = null;
            Cutscene = RunCutscene.None;
        }

        void TickTutorial()
        {
            if (Player == null || waves == null) return;
            if (Tutorial.IsComplete)
            {
                if (!Tutorial.WasSkipped)
                {
                    PlayerPrefs.SetInt(TutorialCompletedKey, 1);
                    PlayerPrefs.Save();
                }

                Phase = RunPhase.Waves;
                nextWaveAt = Time.time + Mathf.Max(0, settings.firstWaveDelay);
                return;
            }

            if (Tutorial.Step >= 4 && Kills == 0 && waves.Remaining == 0)
                waves.BeginTutorial();
            waves.Tick();

            if (!trainingChestStarted && Kills > 0 && Economy.CollectedCurrency > 0)
                trainingChestStarted = Economy.SpawnTutorialChest(Player.transform.position);
        }

        void TickWaves()
        {
            if (waves == null || Player == null) return;
            if (waveActive)
            {
                waves.Tick();
                if (waves.Remaining != 0) return;

                waveActive = false;
                waveCleared = true;
                nextWaveAt = Time.time + Mathf.Max(0, settings.betweenWaves);
                Economy.WaveReward(Wave, Player.transform.position);
                countdownSound = WaveCountdown;
                if (countdownSound > 0) RunFeedback.Play("wave.tick");
                if (GateOpen) RunFeedback.Play("gate.open");
            }
            else if (Wave < TotalWaves && Time.time >= nextWaveAt)
            {
                waveActive = true;
                waveCleared = false;
                waves.BeginWave(settings.waves[Wave]);
                Wave++;
                RunFeedback.Play("wave.start");
            }
            else if (WaveCountdown > 0 && countdownSound != WaveCountdown)
            {
                countdownSound = WaveCountdown;
                RunFeedback.Play("wave.tick");
            }
        }

        void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!loading) return;
            loading = false;
            if (scene.name == MenuScene) return;
            Player = InScene<OrbiWalker>(scene);
            if (Player == null)
            {
                Debug.LogError("The WinterCourt run scene is missing its Orbi player.", this);
                ReturnToMenu();
                return;
            }

            playerInputBlocked = false;
            if (scene.name == CourtyardScene)
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.name == "Stationary Nutcracker")
                        root.SetActive(false);

                    foreach (EnemyBrain enemy in root.GetComponentsInChildren<EnemyBrain>(true))
                        enemy.gameObject.SetActive(false);
                }

                foreach (OrbiMapExit exit in FindObjectsByType<OrbiMapExit>())
                    if (exit.gameObject.scene == scene && exit.name == NorthExitName)
                    {
                        northGate = exit.GetComponent<Collider2D>();
                        break;
                    }

                waves = new RunWaveDirector(settings, Player);
                if (!skipTutorial) Tutorial.Bind(Player);
                nextWaveAt = Time.time + Mathf.Max(0, settings.firstWaveDelay);
            }
            else if (scene.name == BossScene)
            {
                Boss = InScene<KingBrain>(scene);
                if (Boss == null)
                {
                    Debug.LogError("The FrozenMine run scene is missing the Nutcracker King.", this);
                    ReturnToMenu();
                    return;
                }
            }

            Upgrades.Bind(Player);
            Economy.EnterArena(Player);
            if (scene.name == CourtyardScene) PlayCutscene(RunCutscene.Intro);
            else if (scene.name == BossScene) PlayCutscene(RunCutscene.KingArrival);
        }

        static T InScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var component = root.GetComponentInChildren<T>();
                if (component != null) return component;
            }
            return null;
        }

        void EnemyKilled(EnemyBrain enemy)
        {
            if (!IsRunning || enemy == null || Player == null || enemy.gameObject.scene != Player.gameObject.scene) return;
            if (Phase == RunPhase.Boss)
            {
                if (enemy == Boss)
                {
                    if (bossKillCounted) return;
                    bossKillCounted = true;
                    scoreBonus += settings.pointsForBoss;
                }

                if (enemy != Boss) Economy.EnemyReward(enemy);
                Kills++;
                return;
            }

            if (waves != null && waves.RemoveDefeated(enemy))
            {
                Kills++;
                Economy.EnemyReward(enemy, isTutorial: Phase == RunPhase.Tutorial);
            }
        }

        void PlayerDied(Health health)
        {
            if (IsRunning && Player != null && health == Player.GetComponent<Health>())
                StartCoroutine(PresentDefeat());
        }

        void BossDefeated(KingBrain defeated)
        {
            if (IsRunning && Phase == RunPhase.Boss && Boss == defeated)
            {
                BeginEnding(true);
                PlayCutscene(RunCutscene.Epilogue);
            }
        }

        IEnumerator PresentDefeat()
        {
            BeginEnding(false);
            yield return new WaitForSeconds(Mathf.Max(0, settings.defeatPresentation));
            PlayCutscene(RunCutscene.Defeat);
        }

        void BeginEnding(bool won)
        {
            ending = true;
            Won = won;
            if (won) scoreBonus += settings.pointsForClearingRun;

            int finalScore = Score;
            if (finalScore > BestScore)
            {
                PlayerPrefs.SetInt(BestScoreKey, finalScore);
                PlayerPrefs.Save();
            }

            Paused = false;
            SkillOpen = false;
            ApplyOverlayState();
        }

        void FinishResult()
        {
            Phase = RunPhase.Result;
            ending = false;
            ApplyOverlayState();
            RunFeedback.Play(Won ? "result.victory" : "result.defeat");
        }

        void LeaveMap()
        {
            StopAllCoroutines();
            ClearCutscene();
            Tutorial.Unbind();
            Economy.LeaveArena();
            waves = null;
            northGate = null;
            Player = null;
            Boss = null;
            playerInputBlocked = false;
            Paused = false;
            SkillOpen = false;
            ending = false;
            ReleaseTime();
        }

        void Load(string scene)
        {
            loading = true;
            SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
        }

        bool CanLoad(string scene)
        {
            if (Application.CanStreamedLevelBeLoaded(scene)) return true;
            Debug.LogError($"The WinterCourt player is missing the '{scene}' scene in Build Settings.", this);
            return false;
        }

        void ApplyOverlayState()
        {
            bool pauseClock = Paused || SkillOpen || Cutscene != RunCutscene.None || Phase == RunPhase.Result;
            if (pauseClock && !timeBlocked)
            {
                timeScaleBeforeBlock = Time.timeScale;
                timeBlocked = true;
                Time.timeScale = 0;
            }
            else if (!pauseClock)
                ReleaseTime();

            if (Player == null) return;
            if (GameplayBlocked && !playerInputBlocked)
            {
                playerInputBlocked = true;
                playerInputBeforeBlock = Player.KeyboardMouseInput;
                Player.KeyboardMouseInput = false;
            }
            else if (!GameplayBlocked && playerInputBlocked)
            {
                playerInputBlocked = false;
                Player.KeyboardMouseInput = playerInputBeforeBlock;
            }
        }

        void ReleaseTime()
        {
            if (!timeBlocked) return;
            timeBlocked = false;
            Time.timeScale = timeScaleBeforeBlock;
        }
    }
}

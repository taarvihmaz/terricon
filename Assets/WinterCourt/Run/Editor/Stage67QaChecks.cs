using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WinterCourtAudio;
using WinterCourtCombat;
using Object = UnityEngine.Object;

namespace WinterCourtRun.Editor
{
    public static partial class Stage67Qa
    {
        [Serializable]
        sealed class PurchaseCheck
        {
            public string id;
            public string appliedEffect;
            public float before;
            public float after;
            public int cost;
        }

        [Serializable]
        sealed class CutsceneCheck
        {
            public string scene;
            public string end;
            public float wallSeconds;
            public float storySeconds;
            public bool blockedGameplay;
        }

        [Serializable]
        sealed class PerformanceCheck
        {
            public string location;
            public int screenWidth;
            public int screenHeight;
            public int playerFrames;
            public int peakLiveEnemies;
            public double wallSeconds;
            public double averageFps;
            public double p95FrameMilliseconds;
            public string method = "Native Unity Editor Play Mode, Time.captureDeltaTime = 0; unique player frames / wall time. Includes Editor and pilot overhead.";
        }

        sealed class PerformanceWindow : IDisposable
        {
            readonly bool enabled;
            readonly List<double> frameMilliseconds = new();
            bool sampledIntro;
            bool sampledWave;
            bool sampledBoss;
            double started;
            double previousFrame;
            int peakEnemies;
            string location;

            public PerformanceWindow(bool enabled) => this.enabled = enabled && !Application.isBatchMode;

            public void Tick(bool lateWave, bool bossWithReinforcements, int liveEnemies)
            {
                if (!enabled)
                    return;

                double now = EditorApplication.timeSinceStartup;
                if (location != null)
                {
                    frameMilliseconds.Add((now - previousFrame) * 1000);
                    previousFrame = now;
                    peakEnemies = Mathf.Max(peakEnemies, liveEnemies);
                    bool loadEnded = location switch
                    {
                        "wave-4" => !lateWave,
                        "king-phase-2" => !bossWithReinforcements,
                        _ => false
                    };
                    if (now - started >= 3 || loadEnded)
                        Complete();
                    return;
                }

                if (!sampledIntro)
                {
                    sampledIntro = true;
                    Begin("opening", now, liveEnemies);
                }
                else if (lateWave && !sampledWave)
                {
                    sampledWave = true;
                    Begin("wave-4", now, liveEnemies);
                }
                else if (bossWithReinforcements && !sampledBoss)
                {
                    sampledBoss = true;
                    Begin("king-phase-2", now, liveEnemies);
                }
            }

            void Begin(string sampleLocation, double now, int liveEnemies)
            {
                location = sampleLocation;
                started = previousFrame = now;
                peakEnemies = liveEnemies;
                frameMilliseconds.Clear();
                Time.captureDeltaTime = 0;
            }

            void Complete()
            {
                double duration = previousFrame - started;
                if (duration > 0 && frameMilliseconds.Count > 0)
                {
                    frameMilliseconds.Sort();
                    int p95Index = Mathf.FloorToInt((frameMilliseconds.Count - 1) * 0.95f);
                    report.performance.Add(new PerformanceCheck
                    {
                        location = location,
                        screenWidth = Screen.width,
                        screenHeight = Screen.height,
                        playerFrames = frameMilliseconds.Count,
                        peakLiveEnemies = peakEnemies,
                        wallSeconds = duration,
                        averageFps = frameMilliseconds.Count / duration,
                        p95FrameMilliseconds = frameMilliseconds[p95Index]
                    });
                }
                location = null;
                Time.captureDeltaTime = qaCaptureStep;
            }

            public void Dispose()
            {
                if (location != null)
                    Complete();
            }
        }

        static string WriteReport(bool inProgress = false)
        {
            string directory = Environment.GetEnvironmentVariable("WCA_STAGE67_QA_ROOT");
            if (string.IsNullOrEmpty(directory))
                directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "QAResults"));
            Directory.CreateDirectory(directory);
            string recipe = Environment.GetEnvironmentVariable("WINTERCOURT_QA_RECIPE");
            string stem = SessionState.GetBool(StateKey + "smoke", false) ? "WinterCourt-Smoke" :
                recipe is "ballistics" or "unupgraded" or "frost" or "survival" or "mixed" or "minimal" or "final" or "challenge" ?
                    "WinterCourt-" + recipe : "WinterCourt-PlayMode";
            string path = Path.Combine(directory, stem + (inProgress ? "-checkpoint.json" : ".json"));
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonUtility.ToJson(report, true));
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
            return path;
        }

        static bool Capture(string fileName)
        {
            string directory = Environment.GetEnvironmentVariable("WINTERCOURT_QA_SCREENSHOTS");
            if (string.IsNullOrEmpty(directory) || Application.isBatchMode)
                return false;

            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, fileName);
            if (File.Exists(path))
            {
                string recapture = Environment.GetEnvironmentVariable("WINTERCOURT_QA_RECAPTURE");
                if (recapture == null || !recapture.Split(',').Contains(fileName, StringComparer.Ordinal))
                    return false;
            }

            ScreenCapture.CaptureScreenshot(path);
            return true;
        }

        static IEnumerable<object> ObserveCutscene(RunSession session, RunCutscene scene, bool skip, string screenshot = null)
        {
            foreach (object frame in Until(() => session.Cutscene == scene && ActiveButton("cutscene.skip") != null,
                $"{scene} did not present a clickable Skip control.", 24f))
                yield return frame;

            float elapsed = session.Elapsed;
            float storyStart = session.StoryElapsed;
            float started = Time.realtimeSinceStartup;
            int wave = session.Wave;
            Vector3 startPosition = session.Player.transform.position;
            Require(!session.IsRunning && session.GameplayBlocked && Mathf.Approximately(Time.timeScale, 0f) &&
                !session.Player.KeyboardMouseInput, $"{scene} left gameplay input or the game clock active.");
            if (scene is RunCutscene.Epilogue or RunCutscene.Defeat)
                Require(session.BestScore >= session.Score && PlayerPrefs.GetInt(BestScoreKey, 0) == session.BestScore,
                    "The outcome did not persist its local record before the cinematic.");
            session.SetPaused(true);
            session.SetSkillOpen(true);
            Require(!session.Paused && !session.SkillOpen, $"{scene} could be interrupted by a gameplay overlay.");
            foreach (object frame in Until(() => !string.IsNullOrWhiteSpace(GameObject.Find("Cutscene Title")?.GetComponent<Text>()?.text) &&
                !string.IsNullOrWhiteSpace(GameObject.Find("Cutscene Body")?.GetComponent<Text>()?.text),
                $"{scene} did not render its title and body.", 4f))
                yield return frame;

            if (screenshot != null)
            {
                float captureAt = scene == RunCutscene.KingArrival ? 0.64f : 0.08f;
                foreach (object frame in Until(() => session.Cutscene != scene || session.CutsceneProgress >= captureAt,
                    $"{scene} did not reach the picture capture point."))
                    yield return frame;
                if (session.Cutscene == scene && Capture(screenshot)) yield return null;
            }
            else
                yield return null;

            Require(Mathf.Abs(session.Elapsed - elapsed) < 0.01f && session.Wave == wave &&
                Vector3.Distance(session.Player.transform.position, startPosition) < 0.02f,
                $"{scene} advanced the objective, gameplay time or Orbi position.");
            if (skip)
                Press("cutscene.skip");
            foreach (object frame in Until(() => session.Cutscene == RunCutscene.None,
                $"{scene} did not leave the cinematic state.", 25f))
                yield return frame;

            yield return null;
            Require(ActiveButton("cutscene.skip") == null, $"{scene} left its Skip control active.");
            if (scene is RunCutscene.Intro or RunCutscene.KingArrival)
                Require(session.IsRunning && !session.GameplayBlocked && Time.timeScale > 0,
                    $"{scene} did not restore combat controls and time scale.");
            report.cutscenes.Add(new CutsceneCheck
            {
                scene = scene.ToString(),
                end = skip ? "uGUI left-click" : "natural finish",
                wallSeconds = Time.realtimeSinceStartup - started,
                storySeconds = session.StoryElapsed - storyStart,
                blockedGameplay = true
            });
        }

        static void VerifySlider(string key, params AudioBus[] buses)
        {
            Slider slider = Object.FindObjectsByType<Slider>().FirstOrDefault(item =>
                item != null && item.isActiveAndEnabled && item.name == key);
            Require(slider != null, $"The settings slider {key} is missing.");

            var prior = buses.Select(bus =>
            {
                string pref = "WinterCourt.Audio." + bus;
                return (Bus: bus, Key: pref, Exists: PlayerPrefs.HasKey(pref),
                    Saved: PlayerPrefs.GetFloat(pref, 1f), Volume: observedAudio.GetVolume(bus));
            }).ToArray();
            try
            {
                slider.value = Mathf.Abs(slider.value - 0.37f) < 0.01f ? 0.46f : 0.37f;
                foreach (var item in prior)
                    Require(Mathf.Abs(observedAudio.GetVolume(item.Bus) - slider.value) < 0.001f &&
                        Mathf.Abs(PlayerPrefs.GetFloat(item.Key) - slider.value) < 0.001f,
                        $"Slider {key} did not control mixer bus {item.Bus} and persist the value.");
            }
            finally
            {
                foreach (var item in prior)
                {
                    observedAudio.SetVolume(item.Bus, item.Volume, persist: false);
                    if (item.Exists) PlayerPrefs.SetFloat(item.Key, item.Saved);
                    else PlayerPrefs.DeleteKey(item.Key);
                }
            }
        }

        static IEnumerable<object> VerifyCatalogue(RunSession session)
        {
            // Run these fixtures outside the timed campaign.
            Require(session.Upgrades.AcquiredCount == 0 && session.Economy.Currency == 0,
                "The dedicated catalogue fixture did not start with an empty workshop.");
            var nodes = session.Upgrades.Nodes.Where(node => node.Id != "core").ToList();
            Require(!session.Upgrades.TryBuy("impact") && session.Economy.Currency == 0,
                "An unaffordable root upgrade was purchased.");
            session.Economy.Give(10000);
            Require(!session.Upgrades.TryBuy("absolute_zero") && session.Economy.Currency == 10000,
                "A locked descendant purchase ignored its prerequisites.");
            Require(!session.Upgrades.TryBuy("core") && session.Upgrades.Level("core") == 1,
                "The starting core became a purchasable upgrade.");
            Press("hud.open_skills");
            foreach (object frame in Until(() => session.SkillOpen && ActiveButton("SkillBranch_snowball") != null,
                "The catalogue fixture could not open the production workshop."))
                yield return frame;

            Health health = session.Player.GetComponent<Health>();
            SnowballSettings ball = session.Player.GetComponent<OrbiSnowballThrower>().settings;
            while (nodes.Count > 0)
            {
                UpgradeNode node = nodes.FirstOrDefault(item => item.Prerequisites.All(id => session.Upgrades.Level(id) > 0));
                Require(node != null, "The workshop prerequisites contain an unresolved cycle or a missing node.");
                Require(session.Upgrades.CanBuy(node.Id) && session.Upgrades.Level(node.Id) == 0,
                    $"Expected an available level-one purchase for {node.Id}.");
                foreach (string locale in new[] { "ru", "kk", "en" })
                    Require(!string.IsNullOrWhiteSpace(node.TitleFor(locale)) && node.TitleFor(locale) != node.Id &&
                        !string.IsNullOrWhiteSpace(node.DescriptionFor(locale)), $"Upgrade {node.Id}/{locale} has missing copy.");

                PressUpgradeNode(session, node.Id);
                int price = session.Upgrades.Price(node.Id);
                int currency = session.Economy.Currency;
                int purchased = session.Upgrades.PurchasedCount;
                float before = ReadUpgradeEffect(node.Id, session, health, ball);
                Press("upgrade.install");
                float after = ReadUpgradeEffect(node.Id, session, health, ball);

                if (node.Id == "armor")
                {
                    const float fixtureDamage = 20f;
                    float hp = health.CurrentHealth;
                    Require(health.TryDamage(fixtureDamage), "The isolated armor damage probe was blocked.");
                    before = fixtureDamage;
                    after = hp - health.CurrentHealth;
                    Require(after > 0, "Armor erroneously prevented the entire probe hit.");
                }
                bool lowers = node.Id is "armor" or "servo" or "charge_speed" or "dash_cooldown" or
                    "dash_economy" or "sprint_economy" or "stamina_delay";
                Require(lowers ? after < before : after > before, $"Upgrade {node.Id} did not change its applied behavior.");
                Require(session.Upgrades.Level(node.Id) == 1 && currency - price == session.Economy.Currency &&
                    session.Upgrades.PurchasedCount == purchased + 1, $"Upgrade {node.Id} was not applied and charged exactly once.");
                if (node.MaxLevel == 1)
                {
                    int afterPurchase = session.Economy.Currency;
                    Require(!session.Upgrades.TryBuy(node.Id) && session.Upgrades.Price(node.Id) == 0 &&
                        session.Economy.Currency == afterPurchase, $"Upgrade {node.Id} exceeded its maximum level.");
                }
                report.purchases.Add(new PurchaseCheck
                {
                    id = node.Id,
                    appliedEffect = EffectMetric(node.Id),
                    before = before,
                    after = after,
                    cost = price
                });
                nodes.Remove(node);
                yield return null;
            }

            report.upgradesVerified = report.purchases.Count;
            int purchasable = session.Upgrades.Nodes.Count - 1;
            Require(report.upgradesVerified == purchasable && session.Upgrades.PurchasedCount == purchasable,
                $"Verified {report.upgradesVerified}/{purchasable} distinct purchases.");
            report.passed.Add($"All {purchasable} nodes can be purchased via workshop controls and change an applied stat or economy rule in an isolated fixture with test currency.");
            Press("menu.back");
            foreach (object frame in Until(() => !session.SkillOpen, "Workshop Back did not unblock gameplay."))
                yield return frame;
        }

        static void PressUpgradeNode(RunSession session, string id)
        {
            if (ActiveButton("SkillNode_" + id) == null)
            {
                UpgradeNode node = session.Upgrades.Nodes.Single(candidate => candidate.Id == id);
                Press("SkillBranch_" + node.Branch);
            }
            Press("SkillNode_" + id);
        }

        static float ReadUpgradeEffect(string id, RunSession session, Health health, SnowballSettings ball) => id switch
        {
            "armor" => 0,
            "impact" => ball.damage,
            "mass" => ball.projectileScale,
            "velocity" => ball.flightSpeed,
            "pierce" => ball.pierceCount,
            "compression" => ball.maximumDistance,
            "mobility" => session.Player.speed,
            "health" => health.MaxHealth,
            "repair" => health.CurrentHealth,
            "servo" => ball.preparationDuration,
            "fortress" => health.InvulnerabilityDuration,
            "critical" => ball.criticalChance,
            "capacitor" => session.Upgrades.CurrencyMultiplier,
            "prototype" => session.Upgrades.Luck,
            "sprint_speed" => session.Player.SprintSpeed,
            "sprint_economy" => session.Player.SprintCostPerSecond,
            "dash_distance" => session.Player.DashDistance,
            "dash_cooldown" => session.Player.DashCooldownDuration,
            "dash_economy" => session.Player.DashEnergyCost,
            "stamina_capacity" => session.Player.MaxStamina,
            "stamina_regen" => session.Player.StaminaRegenRate,
            "stamina_delay" => session.Player.StaminaRegenDelay,
            "charge_speed" => ball.chargeDuration,
            "charge_power" => ball.maxChargeMultiplier,
            "critical_power" => ball.criticalMultiplier,
            _ => Convert.ToSingle(typeof(SnowballSettings).GetField(EffectMetric(id),
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ball))
        };

        static string EffectMetric(string id) => id switch
        {
            "armor" => "20 HP probe damage",
            "impact" => "damage",
            "mass" => "projectileScale",
            "velocity" => "flightSpeed",
            "split" => "splitDamageScale",
            "pierce" => "pierceCount",
            "compression" => "maximumDistance",
            "barrage" => "barrageDamageScale",
            "freeze" or "deep_freeze" or "absolute_zero" => "slowFraction",
            "duration" => "slowDuration",
            "ice_shard" => "chilledDamageBonus",
            "ice_burst" => "blastDamageScale",
            "frost_field" => "frostRadius",
            "mobility" => "speed",
            "health" => "maxHealth",
            "repair" => "currentHealth",
            "servo" => "preparationDuration",
            "overdrive" => "throwRecoverySpeed",
            "fortress" => "invulnerabilityDuration",
            "electric" => "arcDamageScale",
            "magnet" or "vortex" => "pullStrength",
            "critical" => "criticalChance",
            "capacitor" => "currencyMultiplier",
            "conductivity" => "arcTargets",
            "prototype" => "luck",
            "sprint_speed" => "SprintSpeed",
            "sprint_economy" => "SprintCostPerSecond",
            "dash_distance" => "DashDistance",
            "dash_cooldown" => "DashCooldownDuration",
            "dash_economy" => "DashEnergyCost",
            "stamina_capacity" => "MaxStamina",
            "stamina_regen" => "StaminaRegenRate",
            "stamina_delay" => "StaminaRegenDelay",
            "charge_speed" => "chargeDuration",
            "charge_power" => "maxChargeMultiplier",
            "critical_power" => "criticalMultiplier",
            _ => throw new InvalidOperationException($"Missing probe for upgrade {id}.")
        };

        static IEnumerable<object> VerifyPauseToMenu(RunSession session)
        {
            foreach (object frame in Until(() => ActiveButton("hud.pause") != null,
                "HUD pause did not return after closing the workshop.")) yield return frame;
            Press("hud.pause");
            foreach (object frame in Until(() => session.Paused && ActiveButton("menu.main") != null,
                "The Pause menu route did not open."))
                yield return frame;
            Press("menu.main");
            Press("pause.confirm_no");
            Require(session.Paused && session.Phase == RunPhase.Waves, "Cancel unexpectedly abandoned the run.");
            Press("menu.main");
            Press("pause.confirm_yes");
            foreach (object frame in Until(() => SceneManager.GetActiveScene().name == "MainMenu" &&
                ActiveButton("menu.play") != null, "Confirm did not reopen the production main menu."))
                yield return frame;
            Require(Time.timeScale > 0 && session.Player == null && session.Upgrades.PurchasedCount == 0,
                "Returning to the main menu retained paused time or campaign state.");
            report.passed.Add("Pause → Main Menu can be cancelled or confirmed without retaining the old run.");
        }
    }
}

using UnityEngine;
using WinterCourtAnimation;
using WinterCourtCombat;
using Image = UnityEngine.UI.Image;
using Text = UnityEngine.UI.Text;

namespace WinterCourtRun
{
    public sealed partial class RunUi
    {
        static readonly Color InsetMetal = new Color32(13, 23, 33, 245);
        static readonly Color StaminaGreen = new Color32(133, 187, 105, 255);
        static readonly Color IceWhite = new Color32(221, 245, 249, 255);

        RectTransform objective, wavePanel, bossGauge, tutorial, lootPrompt, rewardToast, countdown, chargePanel;
        RectTransform staminaFill, dashFill, chargeFill;
        Image healthFill, bossFill, tutorialIcon, lootFrame, chargeIcon;
        Image staminaInk, dashInk, chargeInk;
        Text healthText, staminaText, waveText, clockText, currencyText, scoreText, enemiesText, objectiveText, bossText;
        Text stepText, tutorialText, lootHint, rewardTitle, rewardValue, rewardExtra;
        Text staminaWarning, dashState, countdownTitle, countdownValue, chargeState;

        OrbiWalker lastPlayer;
        Health playerHealth;
        OrbiAnimationDriver driver;
        Camera playCamera;
        int lastReward;
        float rewardUntil;

        void BuildHud()
        {
            hud = Layer("Game HUD", canvas);
            BuildPlayerVitals();
            BuildStatusHud();
            BuildCombatHud();
            BuildHudMessages();
        }

        void BuildPlayerVitals()
        {
            var left = At("Player Vitals", hud, UpperLeft, UpperLeft, 30, -26, 392, 129);
            Picture(left, GameArt + "HUD/hud_objective_panel", true);
            Artwork(left, GameArt + "HUD/hud_portrait_frame", 12, 17, 92, 92);
            Artwork(left, GameArt + "HUD/hud_orbi_portrait", 22, 27, 72, 72);
            Artwork(left, GameArt + "HUD/hud_health_icon", 118, 18, 26, 26);
            healthText = Copy(left, "", 27, 154, 13, 215, 35, Cream, true);
            healthFill = HudGauge(left, "HUD/hud_health", 113, 50, 257, 24, 6, 3);

            Artwork(left, "Stage9/stamina", 117, 84, 25, 25);
            staminaText = Copy(left, "", 22, 148, 79, 226, 31, Cream, true);
            staminaFill = HudMeter(left, "Stamina", 114, 112, 254, 7, StaminaGreen, out staminaInk);
            staminaWarning = Copy(hud, "", 23, 0, 0, 310, 35, Gold, true);
            Position(staminaWarning.rectTransform, UpperLeft, UpperLeft, 45, -159, 310, 36);
        }

        void BuildStatusHud()
        {
            wavePanel = At("Wave Status", hud, UpperCenter, UpperCenter, 0, -26, 720, 116);
            Artwork(wavePanel, GameArt + "HUD/hud_objective_panel", 149, 0, 422, 52, true, false);
            waveText = Copy(wavePanel, "", 29, 161, 2, 398, 47, Cream, true, TextAnchor.MiddleCenter);
            objective = Place("Objective", wavePanel, 0, 57, 720, 68);
            Picture(objective, GameArt + "HUD/hud_objective_panel", true);
            objectiveText = Copy(objective, "", 25, 18, 4, 683, 58, Cream, true, TextAnchor.MiddleCenter, true);
            Fit(objectiveText, 20, 25);

            bossGauge = At("King Health", hud, UpperCenter, UpperCenter, 0, -26, 820, 118);
            Picture(bossGauge, GameArt + "BossHUD/boss_health_panel", true);
            Artwork(bossGauge, GameArt + "BossHUD/boss_portrait_frame", 13, 13, 91, 91);
            Artwork(bossGauge, TreeArt + "Decorations/boss_king_icon", 24, 24, 69, 69);
            Text bossName = Key(bossGauge, "boss.name", 29, 113, 12, 484, 43, Cream, true);
            Fit(bossName, 22, 29);
            bossText = Copy(bossGauge, "", 23, 562, 12, 234, 43, Gold, true, TextAnchor.MiddleRight);
            Fit(bossText, 19, 23);
            bossFill = HudGauge(bossGauge, "BossHUD/boss_health", 108, 56, 688, 46, 14, 10);

            var right = At("Resources", hud, UpperRight, UpperRight, -30, -26, 456, 135);
            currencyText = HudBadge(right, "HUD/hud_currency_frame", CurrencyArt, 0, 0, 220);
            scoreText = HudBadge(right, "HUD/hud_score_frame", GameArt + "HUD/hud_score_icon", 234, 0, 222);
            Artwork(right, GameArt + "HUD/hud_timer_frame", 0, 53, 172, 48, true, false);
            clockText = Copy(right, "00:00", 27, 8, 56, 153, 42, Cream, true, TextAnchor.MiddleCenter);
            ButtonAt(right, "hud.pause", "stage9.hud.pause", 187, 53, 269, 48, () => session.SetPaused(true), textSize: 23);
            enemiesText = Copy(right, "", 22, 229, 103, 203, 35, Cream, true, TextAnchor.MiddleRight);
            Picture(Place("Enemy Count Backing", right, 217, 105, 239, 31), GameArt + "HUD/hud_enemy_counter_frame", true)
                .transform.SetSiblingIndex(enemiesText.transform.GetSiblingIndex());
        }

        void BuildCombatHud()
        {
            var sprint = At("Movement Controls", hud, LowerLeft, LowerLeft, 30, 28, 372, 106);
            Picture(sprint, GameArt + "HUD/hud_objective_panel", true);
            HudKey(sprint, "Space", 14, 12, 73, 35);
            dashState = Copy(sprint, "", 24, 100, 10, 254, 38, IceWhite, true);
            Fit(dashState, 19, 24);
            dashFill = HudMeter(sprint, "Dash Cooldown", 100, 52, 249, 5, Teal, out dashInk);
            HudKey(sprint, "Shift", 14, 63, 73, 32);
            Key(sprint, "stage9.hud.sprint", 22, 100, 64, 245, 32, Gray);

            var right = At("Workshop Control", hud, LowerRight, LowerRight, -30, 28, 324, 69);
            ButtonAt(right, "hud.open_skills", "stage9.hud.shop", 0, 0, 324, 69,
                () => session.SetSkillOpen(true), "secondary", 27);

            chargePanel = At("Orbi Snowball Charge", hud, Middle, Middle, 0, 0, 192, 39);
            Picture(chargePanel, GameArt + "HUD/hud_timer_frame", true);
            chargeIcon = Artwork(chargePanel, GameArt + "HUD/hud_snowball_icon", 6, 7, 25, 25);
            chargeState = Copy(chargePanel, "", 17, 35, 2, 149, 23, IceWhite, true, TextAnchor.MiddleCenter);
            Fit(chargeState, 14, 17);
            chargeFill = HudMeter(chargePanel, "Snowball Charge", 36, 29, 144, 4, Teal, out chargeInk);
            Show(chargePanel, false);
        }

        void BuildHudMessages()
        {
            countdown = At("Wave Intermission", hud, UpperCenter, UpperCenter, 0, -157, 532, 116);
            Picture(countdown, GameArt + "HUD/hud_objective_panel", true);
            countdownTitle = Copy(countdown, "", 24, 20, 12, 400, 42, Gold, true);
            Fit(countdownTitle, 20, 24);
            Key(countdown, "stage9.hud.next_wave", 25, 20, 61, 402, 40, Cream);
            countdownValue = Copy(countdown, "", 67, 414, 8, 98, 91, IceWhite, true, TextAnchor.MiddleCenter);

            tutorial = At("Tutorial", hud, LowerCenter, LowerCenter, 0, 28, 960, 122);
            Picture(tutorial, GameArt + "Tutorial/tutorial_hint_frame", true);
            tutorialIcon = Artwork(tutorial, GameArt + "Tutorial/tutorial_key_w", 19, 33, 64, 64);
            stepText = Copy(tutorial, "", 22, 101, 9, 821, 34, Gold, true);
            tutorialText = Copy(tutorial, "", 26, 101, 44, 816, 65, Cream, false, TextAnchor.MiddleLeft, true);
            Fit(tutorialText, 21, 26);

            lootPrompt = At("Chest Interaction", hud, LowerCenter, LowerCenter, 0, 165, 540, 60);
            Picture(lootPrompt, GameArt + "HUD/hud_objective_panel", true);
            Artwork(lootPrompt, GameArt + "Tutorial/tutorial_key_e", 12, 10, 42, 42);
            lootHint = Copy(lootPrompt, "", 24, 67, 2, 456, 56, Cream, true);
            Fit(lootHint, 20, 24);

            rewardToast = At("Chest Reward", hud, UpperCenter, UpperCenter, 0, -284, 424, 105);
            Picture(rewardToast, GameArt + "Loot/reward_popup", true);
            lootFrame = Artwork(rewardToast, GameArt + "Loot/common_reward_frame", 13, 11, 74, 83);
            Artwork(rewardToast, CurrencyArt, 29, 30, 45, 45);
            rewardTitle = Copy(rewardToast, "", 22, 101, 11, 305, 31, Gold, true);
            rewardValue = Copy(rewardToast, "", 32, 101, 43, 137, 50, Cream, true);
            rewardExtra = Copy(rewardToast, "", 20, 239, 44, 166, 48, Teal, false, TextAnchor.MiddleLeft, true);
            Fit(rewardExtra, 16, 20);
        }

        void RefreshHud()
        {
            if (lastPlayer != session.Player)
            {
                lastPlayer = session.Player;
                playerHealth = lastPlayer != null ? lastPlayer.GetComponent<Health>() : null;
                driver = lastPlayer != null ? lastPlayer.GetComponentInChildren<OrbiAnimationDriver>(true) : null;
                playCamera = Camera.main;
            }

            RefreshVitals();
            bool inTutorial = session.Phase == RunPhase.Tutorial && !session.Tutorial.IsComplete;
            bool showBoss = session.Boss != null && session.Boss.IsEngaged;
            Show(wavePanel, !showBoss);
            Show(objective, !inTutorial);
            Show(bossGauge, showBoss);
            Show(enemiesText.transform.parent.Find("Enemy Count Backing"), !showBoss && !inTutorial);
            Show(enemiesText, !showBoss && !inTutorial);
            if (showBoss)
            {
                Health boss = session.Boss.Health;
                bossFill.fillAmount = boss.CurrentHealth / boss.MaxHealth;
                string phase = RunText.Get(session.Boss.Phase == 2 ? "stage9.hud.boss_phase_2" : "stage9.hud.boss_phase_1");
                Set(bossText, $"{Mathf.CeilToInt(boss.CurrentHealth)} / {Mathf.CeilToInt(boss.MaxHealth)}   {phase}");
            }
            else
            {
                Set(waveText, inTutorial ? RunText.Get("stage9.hud.training")
                    : RunText.Get("hud.wave", Mathf.Max(1, session.Wave), session.TotalWaves));
                if (!inTutorial)
                    Set(objectiveText, session.GateOpen ? RunText.Get("stage9.hud.gate_ready")
                        : RunText.Get(session.ObjectiveKey));
            }

            Set(clockText, TimeLabel(session.Elapsed));
            Set(currencyText, session.Economy.Currency.ToString("N0"));
            Set(scoreText, session.Score.ToString("N0"));
            Set(enemiesText, RunText.Get("stage9.hud.remaining", session.EnemiesRemaining));
            RefreshContext(inTutorial, showBoss);
        }

        void RefreshVitals()
        {
            float max = playerHealth != null ? playerHealth.MaxHealth : 1;
            float hp = playerHealth != null ? playerHealth.CurrentHealth : 0;
            healthFill.fillAmount = hp / max;
            Set(healthText, $"{Mathf.CeilToInt(hp)} / {Mathf.CeilToInt(max)}");

            float stamina = lastPlayer != null ? lastPlayer.Stamina01 : 0;
            SetMeter(staminaFill, stamina);
            bool low = lastPlayer != null && (stamina < .22f || lastPlayer.StaminaWarning);
            staminaInk.color = low ? Gold : StaminaGreen;
            staminaText.color = low ? Gold : Cream;
            if (lastPlayer != null)
                Set(staminaText, $"{RunText.Get("stage9.hud.stamina")}  {Mathf.CeilToInt(lastPlayer.Stamina)}");
            Set(staminaWarning, low ? RunText.Get("stage9.hud.stamina_low") : "");

            float remaining = lastPlayer != null ? lastPlayer.DashCooldownRemaining : 0;
            float duration = lastPlayer != null ? lastPlayer.DashCooldownDuration : 1;
            SetMeter(dashFill, 1 - remaining / Mathf.Max(.01f, duration));
            bool ready = lastPlayer != null && lastPlayer.DashReady;
            dashInk.color = ready ? Teal : low ? Gold : Gray;
            dashState.color = ready ? IceWhite : low ? Gold : Gray;
            if (lastPlayer == null) return;
            Set(dashState, lastPlayer.IsDashing ? RunText.Get("stage9.hud.dash_active")
                : ready ? RunText.Get("stage9.hud.dash_ready")
                : remaining > 0 ? RunText.Get("stage9.hud.dash_wait", remaining.ToString("0.0"))
                : RunText.Get("stage9.hud.dash_low"));
        }

        void RefreshContext(bool inTutorial, bool showBoss)
        {
            int value = session.WaveCountdown;
            Show(countdown, value > 0);
            if (value > 0)
            {
                Set(countdownTitle, RunText.Get("stage9.hud.wave_done", session.Wave));
                Set(countdownValue, value.ToString());
            }

            Show(tutorial, inTutorial);
            if (inTutorial)
            {
                int step = session.Tutorial.Step;
                Set(stepText, RunText.Get("tutorial.step", step, 7));
                Set(tutorialText, session.Tutorial.Objective);
                tutorialIcon.sprite = SpriteOf(step switch
                {
                    2 => "Stage9/stamina",
                    3 => "Stage9/dash",
                    4 => GameArt + "Tutorial/tutorial_mouse_hold",
                    5 => GameArt + "Tutorial/tutorial_snowball_throw",
                    6 => GameArt + "Tutorial/tutorial_key_e",
                    7 => TreeArt + "Icons/core",
                    _ => GameArt + "Tutorial/tutorial_key_w"
                });
            }

            int nearby = session.Economy.NearbyChestRarity;
            bool gate = session.GateOpen && session.NearNorthGate;
            Show(lootPrompt, !showBoss && (nearby >= 0 || gate));
            if (nearby >= 0)
                Set(lootHint, $"{RunText.Get("loot.open")} · {RunText.Get("loot." + Rarities[Mathf.Clamp(nearby, 0, 2)])}");
            else if (gate)
                Set(lootHint, RunText.Get("stage9.hud.gate_use"));
            lootPrompt.anchoredPosition = new Vector2(0, inTutorial ? 164 : 28);

            if (session.Economy.RewardSerial != lastReward)
            {
                lastReward = session.Economy.RewardSerial;
                rewardUntil = lastReward > 0 ? Time.unscaledTime + 2.8f : 0;
            }
            bool showingReward = Time.unscaledTime < rewardUntil;
            Show(rewardToast, showingReward);
            if (!showingReward) return;
            int rarity = Mathf.Clamp(session.Economy.LastRewardRarity, 0, 2);
            lootFrame.sprite = SpriteOf(GameArt + "Loot/" + Rarities[rarity] + "_reward_frame");
            rewardTitle.color = RarityColors[rarity];
            Set(rewardTitle, RunText.Get("loot." + Rarities[rarity]));
            Set(rewardValue, $"+{session.Economy.LastRewardCurrency}");
            Set(rewardExtra, session.Economy.LastRewardGrantedUpgrade ? RunText.Get("loot.reward_upgrade") : "");
        }

        void LateUpdate()
        {
            bool preparing = driver != null && driver.PreparingSnowball;
            bool held = driver != null && driver.HasSnowball;
            bool visible = hud.gameObject.activeInHierarchy && !session.GameplayBlocked && (preparing || held);
            if (!visible || lastPlayer == null || playCamera == null)
            {
                Show(chargePanel, false);
                return;
            }

            Vector3 feet = lastPlayer.transform.position;
            Vector3 screen = playCamera.WorldToScreenPoint(feet);
            if (screen.z <= 0 || !playCamera.pixelRect.Contains(screen))
            {
                Show(chargePanel, false);
                return;
            }

            SpriteRenderer orbiArt = driver.actor != null ? driver.actor.artwork : null;
            float head = orbiArt != null ? orbiArt.bounds.max.y : feet.y + 1.6f;
            Vector3 overhead = playCamera.WorldToScreenPoint(new Vector3(feet.x, head + .23f, feet.z));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(hud, overhead, null, out Vector2 position);
            Rect rect = hud.rect;
            float top = rect.yMax - 148;
            if (position.y > top)
            {
                // Move the meter sideways near the top so it leaves Orbi’s face visible.
                position.x += position.x < rect.center.x ? 154 : -154;
                position.y = top;
            }
            Vector2 world = new Vector2(
                Mathf.Clamp(position.x, rect.xMin + 110, rect.xMax - 110),
                Mathf.Clamp(position.y, rect.yMin + 150, top));
            Show(chargePanel, true);
            chargePanel.anchoredPosition = world;
            float charge = held ? driver.Charge01 : 0;
            SetMeter(chargeFill, preparing ? .38f * driver.Preparation01 : .38f + .62f * charge);
            chargeInk.color = preparing ? Gold : charge >= .999f ? Teal : IceWhite;
            chargeState.color = chargeInk.color;
            chargeIcon.sprite = SpriteOf(held && driver.SnowballHasRock ? "Stage9/snowball_rock" : GameArt + "HUD/hud_snowball_icon");
            string key = preparing ? "stage9.hud.preparing"
                : charge >= .999f ? "stage9.hud.full_charge"
                : charge > .02f ? "stage9.hud.charging"
                : "stage9.hud.snowball_ready";
            Set(chargeState, RunText.Get(key));
        }

        Image HudGauge(RectTransform parent, string asset, float x, float top, float width, float height,
            float insetX, float insetY)
        {
            Artwork(parent, GameArt + asset + "_background", x + insetX, top + insetY,
                width - insetX * 2, height - insetY * 2, false, false);
            Image fill = Artwork(parent, GameArt + asset + "_fill", x + insetX, top + insetY,
                width - insetX * 2, height - insetY * 2, false, false);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            Artwork(parent, GameArt + asset + "_frame", x, top, width, height, true, false);
            return fill;
        }

        RectTransform HudMeter(RectTransform parent, string name, float x, float y, float width,
            float height, Color ink, out Image graphic)
        {
            var track = Place(name, parent, x, y, width, height);
            Solid(track, InsetMetal);
            var fill = Layer("Level", track);
            graphic = Solid(fill, ink);
            return fill;
        }

        static void SetMeter(RectTransform fill, float value)
        {
            Vector2 end = new Vector2(Mathf.Clamp01(value), 1);
            if (fill.anchorMax != end) fill.anchorMax = end;
        }

        Text HudBadge(RectTransform parent, string frame, string icon, float x, float y, float width)
        {
            var slot = Artwork(parent, GameArt + frame, x, y, width, 45, true, false).rectTransform;
            Artwork(slot, icon, 13, 8, 30, 30);
            return Copy(slot, "", 27, 52, 2, width - 67, 42, Cream, true, TextAnchor.MiddleRight);
        }

        void HudKey(RectTransform parent, string key, float x, float top, float width, float height)
        {
            var frame = Artwork(parent, GameArt + "HUD/hud_timer_frame", x, top, width, height, true, false);
            Copy(frame.transform, key, 20, 4, 0, width - 8, height, Gold, true, TextAnchor.MiddleCenter);
        }

        static string TimeLabel(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{total / 60:00}:{total % 60:00}";
        }
    }
}

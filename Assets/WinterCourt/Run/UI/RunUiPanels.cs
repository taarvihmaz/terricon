using System;
using UnityEngine;
using UnityEngine.UI;
using WinterCourtAudio;
using Text = UnityEngine.UI.Text;

namespace WinterCourtRun
{
    public sealed partial class RunUi
    {
        static readonly string[] LocaleCodes = { "ru", "kk", "en" };
        static readonly string[] LocaleNames = { "Русский", "Қазақша", "English" };
        static readonly Vector2Int[] DisplaySizes = { new(1280, 720), new(1920, 1080), new(2560, 1440) };
        readonly Text[] volumeValues = new Text[3];

        RectTransform ModalPanel(RectTransform layer, string asset, float width, float height)
        {
            Solid(Layer("Dim", layer), DimColor, true);
            var panel = At("Panel", layer, Middle, Middle, 0, 0, width, height);
            Picture(panel, asset, true);
            return panel;
        }

        void BuildPause()
        {
            pause = Layer("Pause", canvas);
            var panel = ModalPanel(pause, GameArt + "Pause/pause_panel", 666, 489);
            Key(panel, "pause.title", 50, 48, 42, 570, 80, Cream, true, TextAnchor.MiddleCenter);
            pauseFirst = ButtonAt(panel, "pause.resume", "pause.resume", 74, 143, 518, 79,
                () => session.SetPaused(false), "primary", 34);
            ButtonAt(panel, "menu.settings", "menu.settings", 74, 245, 518, 67,
                () => SetModal(Modal.Settings), textSize: 29);
            ButtonAt(panel, "menu.main", "menu.main", 74, 335, 518, 67,
                () => SetModal(Modal.ExitConfirm), "danger", 29);
        }

        void BuildSettings()
        {
            settings = Layer("Settings", canvas);
            var panel = ModalPanel(settings, GameArt + "Settings/settings_main_panel", 1452, 882);
            Key(panel, "menu.settings", 49, 61, 36, 1330, 83, Cream, true);

            var audio = Artwork(panel, GameArt + "Settings/audio_section_frame", 59, 137, 685, 381, true, false).rectTransform;
            Key(audio, "settings.audio", 30, 32, 16, 610, 55, Gold, true);
            volumeSliders[0] = VolumeSlider(audio, "settings.master_volume", 0, 89, ApplyMaster);
            volumeSliders[1] = VolumeSlider(audio, "settings.music", 1, 174, ApplyMusic);
            volumeSliders[2] = VolumeSlider(audio, "settings.effects", 2, 259, ApplyEffects);

            var graphics = Artwork(panel, GameArt + "Settings/graphics_section_frame", 769, 137, 624, 222, true, false).rectTransform;
            Key(graphics, "settings.graphics", 30, 31, 16, 560, 50, Gold, true);
            Key(graphics, "settings.fullscreen", 24, 30, 82, 342, 55, Cream);
            var fullscreen = ButtonAt(graphics, "settings.fullscreen", "", 394, 82, 191, 55, () =>
            {
                requestedFullscreen = !requestedFullscreen;
                RefreshSettingsLabels();
            }, textSize: 26, localized: false);
            displayLabel = fullscreen.GetComponentInChildren<Text>();
#if !UNITY_WEBGL || UNITY_EDITOR
            Key(graphics, "settings.resolution", 24, 30, 149, 278, 48, Cream);
            var resolution = ButtonAt(graphics, "settings.resolution", "", 312, 147, 273, 56, () =>
            {
                resolutionChoice = (resolutionChoice + 1) % DisplaySizes.Length;
                RefreshSettingsLabels();
            }, textSize: 26, localized: false);
            resolutionLabel = resolution.GetComponentInChildren<Text>();
#endif

            var locale = Artwork(panel, GameArt + "Settings/language_selection_frame", 769, 377, 624, 141, true, false).rectTransform;
            Key(locale, "settings.language", 28, 30, 9, 556, 53, Gold, true);
            var lang = ButtonAt(locale, "settings.language", LocaleNames[0], 30, 66, 555, 57, () =>
            {
                int current = Array.IndexOf(LocaleCodes, RunText.Language);
                RunText.SetLanguage(LocaleCodes[(current + 1) % LocaleCodes.Length]);
            }, textSize: 28, localized: false);
            localeLabel = lang.GetComponentInChildren<Text>();

            var controls = Artwork(panel, GameArt + "Settings/controls_section_frame", 59, 540, 1334, 181, true, false).rectTransform;
            Key(controls, "settings.controls", 27, 30, 11, 1274, 43, Gold, true);
            Fit(Key(controls, "stage9.settings.controls_move", 24, 30, 56, 1274, 33, Cream, wrap: true), 20, 24);
            Fit(Key(controls, "stage9.settings.controls_throw", 24, 30, 91, 1274, 34, Cream, wrap: true), 20, 24);
            Fit(Key(controls, "stage9.settings.controls_other", 24, 30, 126, 1274, 35, Cream, wrap: true), 20, 24);

            settingsFirst = ButtonAt(panel, "menu.back", "menu.back", 59, 755, 321, 69, () => SetModal(Modal.None), textSize: 29);
            ButtonAt(panel, "settings.apply", "settings.apply", 1044, 755, 349, 69, ApplyDisplay, "primary", 29);
            RefreshSettingsLabels();
        }

        Slider VolumeSlider(RectTransform panel, string key, int channel, float top, Action<float> changed)
        {
            Key(panel, key, 23, 32, top, 255, 60, Cream, false, TextAnchor.MiddleLeft, true);
            var rect = Place(key, panel, 286, top + 11, 260, 38);
            var track = Picture(Layer("Slider track", rect), GameArt + "Buttons/V2/slider_track", true);
            track.raycastTarget = true;
            var fillArea = Layer("Fill area", rect);
            Stretch(fillArea, 5);
            var fill = Picture(Layer("Fill", fillArea), GameArt + "Buttons/V2/slider_fill", true);
            var handleArea = Layer("Handle slide area", rect);
            Stretch(handleArea, 12);
            var handleRect = At("Handle", handleArea, Middle, Middle, 0, 0, 40, 48);
            var handle = Picture(handleRect, GameArt + "Buttons/V2/slider_handle", false, true);
            var slider = rect.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handleRect;
            slider.targetGraphic = handle;
            slider.minValue = 0;
            slider.maxValue = 1;
            slider.value = 1;
            volumeValues[channel] = Copy(panel, "100%", 23, 558, top, 92, 60, Teal, true, TextAnchor.MiddleRight);
            slider.onValueChanged.AddListener(value =>
            {
                changed(value);
                Set(volumeValues[channel], $"{Mathf.RoundToInt(value * 100)}%");
            });
            return slider;
        }

        void ApplyMaster(float value) => GameAudio.Instance?.SetVolume(AudioBus.Master, value);
        void ApplyMusic(float value) => GameAudio.Instance?.SetVolume(AudioBus.Music, value);
        void ApplyEffects(float value)
        {
            var gameAudio = GameAudio.Instance;
            if (gameAudio == null) return;
            foreach (AudioBus bus in EffectBuses) gameAudio.SetVolume(bus, value);
        }

        void RefreshSettingsLabels()
        {
            int index = Array.IndexOf(LocaleCodes, RunText.Language);
            Set(localeLabel, LocaleNames[Mathf.Max(0, index)] + "   ›");
            Set(displayLabel, RunText.Get(requestedFullscreen ? "stage9.settings.tile_on" : "stage9.settings.tile_off"));
            Vector2Int resolution = DisplaySizes[resolutionChoice];
            Set(resolutionLabel, $"{resolution.x} × {resolution.y}");
            for (int channel = 0; channel < volumeSliders.Length; channel++)
            {
                if (volumeSliders[channel] != null)
                    Set(volumeValues[channel], $"{Mathf.RoundToInt(volumeSliders[channel].value * 100)}%");
            }
        }

        void ApplyDisplay()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            Vector2Int resolution = DisplaySizes[resolutionChoice];
            Screen.SetResolution(resolution.x, resolution.y, requestedFullscreen);
#else
            Screen.fullScreen = requestedFullscreen;
#endif
            SetModal(Modal.None);
        }

        void BuildCredits()
        {
            credits = Layer("Credits", canvas);
            var panel = ModalPanel(credits, GameArt + "Settings/settings_main_panel", 1030, 628);
            Key(panel, "menu.credits", 49, 60, 39, 910, 86, Cream, true);
            Fit(Key(panel, "credits.development", 29, 60, 153, 910, 72, Cream, wrap: true), 25, 29);
            Fit(Key(panel, "credits.art", 29, 60, 236, 910, 72, Cream, wrap: true), 25, 29);
            Fit(Key(panel, "credits.audio", 29, 60, 319, 910, 72, Cream, wrap: true), 25, 29);
            Fit(Key(panel, "credits.ai", 24, 60, 402, 910, 72, Gray, wrap: true), 23, 24);
            creditsFirst = ButtonAt(panel, "menu.back", "menu.back", 60, 509, 316, 67, () => SetModal(Modal.None), textSize: 28);
        }

        void BuildConfirm()
        {
            confirm = Layer("Main Menu Confirmation", canvas);
            var panel = ModalPanel(confirm, GameArt + "Pause/confirmation_dialog", 768, 315);
            Fit(Key(panel, "pause.confirm", 36, 45, 41, 678, 111, Cream, true, TextAnchor.MiddleCenter, true), 29, 36);
            confirmFirst = ButtonAt(panel, "pause.confirm_no", "pause.confirm_no", 59, 190, 292, 71,
                () => SetModal(Modal.None), textSize: 29);
            ButtonAt(panel, "pause.confirm_yes", "pause.confirm_yes", 417, 190, 292, 71,
                () => { SetModal(Modal.None); session.ReturnToMenu(); }, "danger", 29);
        }

        void BuildResult(bool won)
        {
            var layer = Layer(won ? "Victory" : "Defeat", canvas);
            if (won) victory = layer; else defeat = layer;
            int index = won ? 0 : 1;
            string folder = GameArt + (won ? "Victory/" : "Defeat/");
            string prefix = won ? "victory" : "defeat";
            Backdrop(layer, folder + prefix + "_background");
            var panel = At("Result Panel", layer, Middle, Middle, 0, 0, 1148, 753);
            Picture(panel, folder + prefix + "_results_panel", true);
            Key(panel, prefix + ".title", 62, 57, 45, 1034, 108, won ? Gold : Red, true, TextAnchor.MiddleCenter);

            Text[] values = resultValues[index] = new Text[7];
            var score = ResultSlot(panel, 60, 164, 421, 209);
            Key(score, "stage9.result.score", 26, 25, 24, 371, 44, Gray, true, TextAnchor.MiddleCenter);
            values[0] = Copy(score, "", 75, 20, 74, 381, 107, won ? Gold : Cream, true, TextAnchor.MiddleCenter);

            var timings = ResultSlot(panel, 509, 164, 579, 209);
            Key(timings, "stage9.result.active", 26, 27, 29, 390, 63, Gray, true);
            values[1] = Copy(timings, "", 37, 401, 28, 147, 64, Cream, true, TextAnchor.MiddleRight);
            Key(timings, "stage9.result.total", 26, 27, 110, 390, 62, Gray, true);
            values[2] = Copy(timings, "", 37, 401, 109, 147, 64, Cream, true, TextAnchor.MiddleRight);

            string[] stats = { "enemies", "chests", "upgrades" };
            for (int i = 0; i < stats.Length; i++)
            {
                RectTransform slot = ResultSlot(panel, 60 + 350 * i, 391, 328, 110);
                Key(slot, "stage9.result." + stats[i], 25, 14, 11, 300, 36, Gray, true, TextAnchor.MiddleCenter);
                values[3 + i] = Copy(slot, "", 38, 14, 47, 300, 55, Cream, true, TextAnchor.MiddleCenter);
            }

            Key(panel, "stage9.result.record", 27, 63, 530, 201, 58, Gray, true);
            values[6] = Copy(panel, "", 35, 261, 530, 378, 58, Gold, true);
            string retry = won ? "victory.replay" : "defeat.retry";
            var start = ButtonAt(panel, retry, retry, 60, 622, 506, 76,
                () => session.StartGame(true), "primary", 31);
            if (won) victoryFirst = start; else defeatFirst = start;
            ButtonAt(panel, "menu.main", "menu.main", 584, 622, 504, 76, session.ReturnToMenu, textSize: 29);
        }

        RectTransform ResultSlot(RectTransform parent, float x, float y, float width, float height)
            => Artwork(parent, GameArt + "HUD/hud_objective_panel", x, y, width, height, true, false).rectTransform;

        void RefreshResult(int index)
        {
            Text[] values = resultValues[index];
            Set(values[0], session.Score.ToString("N0"));
            Set(values[1], TimeLabel(session.Elapsed));
            Set(values[2], TimeLabel(session.Elapsed + session.StoryElapsed));
            Set(values[3], session.Kills.ToString());
            Set(values[4], session.Economy.OpenedChests.ToString());
            Set(values[5], session.Upgrades.PurchasedCount.ToString());
            Set(values[6], session.BestScore.ToString("N0"));
        }
    }
}

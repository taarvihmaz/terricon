using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WinterCourtAnimation;
using WinterCourtAudio;
using WinterCourtCombat;
using Image = UnityEngine.UI.Image;
using Text = UnityEngine.UI.Text;
using Button = UnityEngine.UI.Button;

namespace WinterCourtRun
{
    [DisallowMultipleComponent]
    public sealed partial class RunUi : MonoBehaviour
    {
        enum Modal { None, Settings, Credits, ExitConfirm }

        static readonly string[] Rarities = { "common", "rare", "legendary" };
        static readonly Color[] RarityColors = { Cream, Teal, Gold };
        static readonly AudioBus[] EffectBuses = { AudioBus.Player, AudioBus.Enemies, AudioBus.Boss, AudioBus.UI, AudioBus.Ambient };

        RunSession session;
        GraphicRaycaster raycaster;
        PointerEventData pointer;
        readonly List<RaycastResult> raycastHits = new List<RaycastResult>();
        EventSystem events;
        RectTransform canvas, menu, hud, pause, settings, credits, confirm, victory, defeat, tree;
        Text localeLabel, displayLabel, resolutionLabel;
        Button menuFirst, pauseFirst, settingsFirst, creditsFirst, confirmFirst, victoryFirst, defeatFirst, treeFirst;
        readonly Text[][] resultValues = new Text[2][];
        readonly Slider[] volumeSliders = new Slider[3];
        RunPhase previousPhase = (RunPhase)(-1);
        bool skipTutorial, requestedFullscreen;
        float nextHudUpdate;
        int resolutionChoice = 1;
        Modal modal;
        GameObject lastFocusLayer;

        public static RunUi Instance { get; private set; }

        public static bool IsPointerOverUi
        {
            get
            {
                RunUi ui = Instance;
                if (ui == null || ui.raycaster == null || EventSystem.current == null) return false;
                if (ui.pointer == null || ui.events != EventSystem.current)
                {
                    ui.events = EventSystem.current;
                    ui.pointer = new PointerEventData(ui.events);
                }

                ui.pointer.position = Input.mousePosition;
                ui.raycastHits.Clear();
                ui.raycaster.Raycast(ui.pointer, ui.raycastHits);
                return ui.raycastHits.Count > 0;
            }
        }

        void Awake()
        {
            Instance = this;
            session = GetComponent<RunSession>();
            font = RunText.Font;
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            canvas = Layer("WinterCourt Interface", transform);
            var c = canvas.gameObject.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 30;
            c.pixelPerfect = true;
            var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            raycaster = canvas.gameObject.AddComponent<GraphicRaycaster>();

            var input = new GameObject("WinterCourt EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            input.transform.SetParent(transform, false);
            events = input.GetComponent<EventSystem>();
            BuildMenu();
            BuildHud();
            BuildResult(true);
            BuildResult(false);
            BuildPause();
            BuildWorkshop();
            BuildSettings();
            BuildCredits();
            BuildConfirm();
            BuildCutscene();
            RunText.Changed += RefreshLanguage;
            RefreshVisibility();
        }

        void OnDestroy()
        {
            RunText.Changed -= RefreshLanguage;
            if (Instance == this) Instance = null;
        }

        public bool CloseSubmenu()
        {
            if (modal == Modal.None) return false;
            SetModal(Modal.None);
            return true;
        }

        void Update()
        {
            if (session == null) return;
            if (previousPhase != session.Phase)
            {
                previousPhase = session.Phase;
                if (modal != Modal.None) modal = Modal.None;
                if (session.Phase == RunPhase.Menu)
                {
                    SetTutorialSkip(false);
                    lastReward = 0;
                    rewardUntil = 0;
                }
            }

            if (session.Phase == RunPhase.Menu && modal != Modal.None && Input.GetKeyDown(KeyCode.Escape))
                CloseSubmenu();
            RefreshVisibility();
            if (session.Cutscene != RunCutscene.None) RefreshCutscene();
            if (hud.gameObject.activeSelf && Time.unscaledTime >= nextHudUpdate)
            {
                nextHudUpdate = Time.unscaledTime + .05f;
                RefreshHud();
            }
            if (tree.gameObject.activeSelf) RefreshWorkshop();
            if (victory.gameObject.activeSelf) RefreshResult(0);
            if (defeat.gameObject.activeSelf) RefreshResult(1);
        }

        void RefreshVisibility()
        {
            if (session == null) return;
            bool front = session.Phase == RunPhase.Menu;
            bool results = session.Phase == RunPhase.Result;
            bool cinematic = session.Cutscene != RunCutscene.None;
            bool playing = !front && !results && !cinematic;
            Show(menu, front);
            Show(hud, playing && !session.Paused && !session.SkillOpen);
            Show(victory, results && session.Won);
            Show(defeat, results && !session.Won);
            Show(pause, playing && session.Paused && !session.SkillOpen);
            Show(tree, playing && session.SkillOpen);
            Show(settings, modal == Modal.Settings);
            Show(credits, modal == Modal.Credits);
            Show(confirm, modal == Modal.ExitConfirm);
            Show(cutsceneLayer, cinematic);
            Button focus = cinematic ? cutsceneSkip : modal switch
            {
                Modal.Settings => settingsFirst,
                Modal.Credits => creditsFirst,
                Modal.ExitConfirm => confirmFirst,
                _ => tree.gameObject.activeSelf ? treeFirst :
                     pause.gameObject.activeSelf ? pauseFirst :
                     front ? menuFirst : results ? (session.Won ? victoryFirst : defeatFirst) : null
            };
            GameObject focusLayer = focus != null ? focus.transform.parent.gameObject : null;
            if (focusLayer != lastFocusLayer && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(focus != null && focus.isActiveAndEnabled ? focus.gameObject : null);
            lastFocusLayer = focusLayer;
        }

        void RefreshLanguage()
        {
            foreach (var action in localize) action();
            RefreshSettingsLabels();
            workshopDirty = true;
        }

        void SetModal(Modal next)
        {
            modal = next;
            if (next == Modal.Settings)
            {
                var sound = GameAudio.Instance;
                if (sound != null)
                {
                    volumeSliders[0].SetValueWithoutNotify(sound.GetVolume(AudioBus.Master));
                    volumeSliders[1].SetValueWithoutNotify(sound.GetVolume(AudioBus.Music));
                    volumeSliders[2].SetValueWithoutNotify(sound.GetVolume(AudioBus.Player));
                }
                requestedFullscreen = Screen.fullScreen;
                RefreshSettingsLabels();
            }
            RefreshVisibility();
        }

        Image skipMarker;
        Text tutorialChoice;

        void BuildMenu()
        {
            menu = Layer("Main Menu", canvas);
            Backdrop(menu, GameArt + "MainMenu/main_menu_background");
            var design = Design(menu);
            Artwork(design, GameArt + "MainMenu/logo_frame", 88, 113, 743, 157);
            Artwork(design, GameArt + "MainMenu/wintercourt_logo", 135, 136, 650, 113);
            var panel = Place("MenuPanel", design, 88, 305, 644, 612);
            Picture(panel, GameArt + "MainMenu/main_menu_panel", true);
            Key(panel, "stage9.menu.summary", 26, 49, 44, 546, 66, Gray, false, TextAnchor.MiddleLeft, true);
            menuFirst = ButtonAt(panel, "menu.play", "menu.play", 44, 126, 556, 92,
                () => session.StartGame(skipTutorial), "primary", 39);
            ButtonAt(panel, "menu.settings", "menu.settings", 44, 241, 267, 67,
                () => SetModal(Modal.Settings), textSize: 27);
            ButtonAt(panel, "menu.credits", "menu.credits", 333, 241, 267, 67,
                () => SetModal(Modal.Credits), textSize: 27);
            var toggle = ButtonAt(panel, "menu.skip_tutorial", "menu.skip_tutorial", 44, 335, 556, 70,
                () => SetTutorialSkip(!skipTutorial), textSize: 26);
            RectTransform toggleLabel = toggle.GetComponentInChildren<Text>().rectTransform;
            toggleLabel.offsetMin = new Vector2(59, 8);
            toggleLabel.offsetMax = new Vector2(-16, -8);
            skipMarker = Artwork(toggle.transform, GameArt + "Buttons/V2/checkbox_unchecked", 22, 21, 28, 28);
            tutorialChoice = Copy(panel, "", 24, 63, 420, 510, 54, Teal);
            localize.Add(RefreshTutorialChoice);
#if !UNITY_WEBGL || UNITY_EDITOR
            ButtonAt(panel, "menu.exit", "menu.exit", 44, 503, 556, 61, Application.Quit, "danger", 25);
#endif
            RefreshTutorialChoice();
        }

        void SetTutorialSkip(bool skip)
        {
            skipTutorial = skip;
            RefreshTutorialChoice();
        }

        void RefreshTutorialChoice()
        {
            skipMarker.sprite = SpriteOf(GameArt + "Buttons/V2/checkbox_" + (skipTutorial ? "checked" : "unchecked"));
            Set(tutorialChoice, RunText.Get(skipTutorial ? "stage9.menu.tutorial_off" : "stage9.menu.tutorial_on"));
            tutorialChoice.color = skipTutorial ? Gray : Teal;
        }
    }
}

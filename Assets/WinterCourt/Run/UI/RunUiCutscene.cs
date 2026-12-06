using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using Button = UnityEngine.UI.Button;
using Text = UnityEngine.UI.Text;

namespace WinterCourtRun
{
    public sealed partial class RunUi
    {
        static readonly Color Matte = new Color32(9, 15, 24, 250);
        static readonly Color AlertLight = new Color32(220, 86, 88, 255);
        static readonly string[] ShotNames = { "first", "second", "third", "fourth", "fifth" };

        RectTransform cutsceneLayer;
        Image cutsceneIllustration, cutsceneFade;
        Text cutsceneTitle, cutsceneBody;
        Button cutsceneSkip;
        RunCutscene lastCutscene;
        int lastShot = -1;

        void BuildCutscene()
        {
            cutsceneLayer = Layer("Cutscene", canvas);
            Solid(Layer("Input Shield", cutsceneLayer), Color.clear, true);
            RectTransform frame = Design(cutsceneLayer);
            frame.name = "Frame";
            frame.gameObject.AddComponent<RectMask2D>();
            cutsceneIllustration = PictureFill(frame, null);
            cutsceneFade = Solid(Layer("Fade", frame), Matte);
            Solid(At("Top Matte", frame, UpperCenter, UpperCenter, 0, 0, 1920, RunCutsceneShot.TopMatteHeight), Matte);

            var captions = At("Captions", frame, LowerCenter, LowerCenter, 0, 0, 1920, RunCutsceneShot.CaptionHeight);
            Solid(captions, Matte);
            Solid(Place("Caption Rule", captions, 64, 20, 60, 4), Gold);
            cutsceneTitle = Label(Place("Cutscene Title", captions, 64, 32, 1360, 62),
                "", 46, TextAnchor.MiddleLeft, Gold, true);
            cutsceneBody = Label(Place("Cutscene Body", captions, 64, 104, 1341, 99),
                "", 34, TextAnchor.UpperLeft, Cream, wrap: true);
            Fit(cutsceneTitle, 34, 46);
            Fit(cutsceneBody, 28, 34);
            cutsceneSkip = ButtonAt(captions, "cutscene.skip", "cutscene.skip", 1461, 111, 391, 73,
                session.SkipCutscene, textSize: 25);
            localize.Add(RefreshCutsceneCopy);
        }

        void RefreshCutscene()
        {
            RunCutscene scene = session.Cutscene;
            float progress = session.CutsceneProgress;
            int count = RunCutsceneShot.ShotCount(scene);
            int shot = RunCutsceneShot.ShotIndex(scene, progress);
            if (scene != lastCutscene || shot != lastShot)
            {
                lastCutscene = scene;
                lastShot = shot;
                cutsceneIllustration.sprite = SpriteOf(Illustration(scene, shot));
                Show(cutsceneIllustration, cutsceneIllustration.sprite != null);
                RefreshCutsceneCopy();
            }

            float step = progress * count - shot;
            if (cutsceneIllustration.gameObject.activeSelf)
            {
                cutsceneIllustration.rectTransform.localScale = Vector3.one * (1 + .035f * step);
                cutsceneIllustration.color = scene == RunCutscene.Intro && shot == 1
                    ? Color.Lerp(Color.white, AlertLight, .68f + .12f * Mathf.Sin(step * Mathf.PI * 2f))
                    : scene == RunCutscene.Intro && shot == 3 ? new Color32(122, 139, 163, 255) : Color.white;
            }

            float fadeIn = Mathf.InverseLerp(.15f, 0f, step);
            float fadeOut = scene == RunCutscene.Defeat
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.27f, 1f, step))
                : Mathf.InverseLerp(.93f, 1f, step) * (shot < count - 1 ? .9f : .65f);
            float mineShadows = scene == RunCutscene.KingArrival
                ? .36f * Mathf.InverseLerp(RunCutsceneShot.KingRevealAt + .14f, .13f, progress) : 0f;
            cutsceneFade.color = new Color(Matte.r, Matte.g, Matte.b, Mathf.Max(Mathf.Max(fadeIn, fadeOut), mineShadows));
        }

        void RefreshCutsceneCopy()
        {
            string section = lastCutscene switch
            {
                RunCutscene.Intro => "intro",
                RunCutscene.KingArrival => "king",
                RunCutscene.Epilogue => "epilogue",
                RunCutscene.Defeat => "defeat",
                _ => null
            };
            if (section == null) return;

            string prefix = "cutscene." + section + ".";
            Set(cutsceneTitle, RunText.Get(prefix + "title"));
            Set(cutsceneBody, RunText.Get(prefix + ShotNames[lastShot]));
        }

        static string Illustration(RunCutscene sequence, int shot) => (sequence, shot) switch
        {
            (RunCutscene.Intro, 0 or 1) => TreeArt + "Background/factory_background",
            (RunCutscene.Intro, 3) => GameArt + "MainMenu/main_menu_background",
            (RunCutscene.Epilogue, 1) => TreeArt + "Background/factory_background",
            (RunCutscene.Epilogue, 2) => GameArt + "Victory/victory_background",
            _ => null
        };
    }
}

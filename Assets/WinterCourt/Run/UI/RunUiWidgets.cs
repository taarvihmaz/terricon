using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using Text = UnityEngine.UI.Text;
using Button = UnityEngine.UI.Button;

namespace WinterCourtRun
{
    public sealed partial class RunUi
    {
        const string Art = "RunUI/";
        const string GameArt = "GameUI/";
        const string TreeArt = "SkillTree/";
        static readonly Vector2 Middle = new Vector2(0.5f, 0.5f);
        static readonly Vector2 UpperLeft = new Vector2(0, 1);
        static readonly Vector2 UpperCenter = new Vector2(0.5f, 1);
        static readonly Vector2 UpperRight = Vector2.one;
        static readonly Vector2 LowerLeft = Vector2.zero;
        static readonly Vector2 LowerCenter = new Vector2(0.5f, 0);
        static readonly Vector2 LowerRight = new Vector2(1, 0);
        static readonly Color Cream = new Color32(246, 234, 205, 255);
        static readonly Color Gold = new Color32(230, 192, 130, 255);
        static readonly Color Gray = new Color32(178, 196, 205, 255);
        static readonly Color Teal = new Color32(130, 224, 230, 255);
        static readonly Color Green = new Color32(170, 220, 150, 255);
        static readonly Color Red = new Color32(245, 148, 130, 255);
        static readonly Color DimColor = new Color(0.027f, 0.055f, 0.091f, .76f);
        readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        readonly List<Action> localize = new List<Action>();
        Font font;

        static RectTransform Layer(string objectName, Transform parent)
        {
            var rect = new GameObject(objectName, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Stretch(rect);
            return rect;
        }

        static void Stretch(RectTransform rect, float padding = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = Middle;
            rect.offsetMin = new Vector2(padding, padding);
            rect.offsetMax = new Vector2(-padding, -padding);
        }

        static RectTransform At(string name, Transform parent, Vector2 anchor, Vector2 pivot,
            float x, float y, float width, float height)
        {
            var rect = Layer(name, parent);
            return Position(rect, anchor, pivot, x, y, width, height);
        }

        static RectTransform Position(RectTransform rect, Vector2 anchor, Vector2 pivot,
            float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        static RectTransform Design(Transform parent) => At("Design", parent, Middle, Middle, 0, 0, 1920, 1080);

        static RectTransform Place(string name, Transform parent, float x, float top, float width, float height)
            => At(name, parent, UpperLeft, UpperLeft, x, -top, width, height);

        const string CurrencyArt = "Stage9/currency";

        public static Sprite Stage9CurrencySprite() => Instance != null
            ? Instance.SpriteOf(CurrencyArt)
            : Resources.Load<Sprite>(Art + CurrencyArt);

        Sprite SpriteOf(string asset)
        {
            if (string.IsNullOrEmpty(asset)) return null;
            if (!sprites.TryGetValue(asset, out var sprite))
                sprites[asset] = sprite = Resources.Load<Sprite>(Art + asset);
            return sprite;
        }

        Image Picture(RectTransform rect, string asset, bool sliced = false, bool fit = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = SpriteOf(asset);
            image.raycastTarget = false;
            image.type = sliced && image.sprite != null && image.sprite.border.sqrMagnitude > 0
                ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = fit;
            return image;
        }

        Image Artwork(Transform parent, string asset, float x, float top, float w, float h, bool sliced = false, bool fit = true)
            => Picture(Place(asset[(asset.LastIndexOf('/') + 1)..], parent, x, top, w, h), asset, sliced, fit);

        Image PictureFill(Transform parent, string asset, bool fit = false)
            => Picture(Layer("Artwork", parent), asset, false, fit);

        static Image Solid(RectTransform rect, Color color, bool blocksInput = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = blocksInput;
            return image;
        }

        void Backdrop(RectTransform root, string asset)
        {
            var image = PictureFill(root, asset);
            var aspect = image.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            aspect.aspectRatio = 16f / 9f;
        }

        Text Label(RectTransform rect, string value, int size, TextAnchor alignment, Color color,
            bool strong = false, bool wrap = false)
        {
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.fontStyle = strong ? FontStyle.Bold : FontStyle.Normal;
            label.color = color;
            label.text = value;
            label.alignment = alignment;
            label.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        Text Copy(Transform parent, string value, int size, float x, float top, float w, float h,
            Color? color = null, bool strong = false, TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false)
            => Label(Place("Text", parent, x, top, w, h), value, size, align, color ?? Cream, strong, wrap);

        Text Key(Transform parent, string key, int size, float x, float top, float w, float h,
            Color? color = null, bool strong = false, TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false)
        {
            var label = Copy(parent, RunText.Get(key), size, x, top, w, h, color, strong, align, wrap);
            localize.Add(() => label.text = RunText.Get(key));
            return label;
        }

        Button ButtonAt(Transform parent, string objectName, string titleKey, float x, float top, float w, float h,
            Action onClick, string grade = "secondary", int textSize = 27, bool localized = true)
            => BuildButton(Place(objectName, parent, x, top, w, h), titleKey, onClick, grade, textSize, localized);

        Button BuildButton(RectTransform rect, string titleKey, Action onClick, string grade = "secondary",
            int textSize = 27, bool localized = true)
        {
            string asset = GameArt + "Buttons/V2/btn_" + grade + "_";
            Image artwork = Picture(rect, asset + "normal", true, false);
            artwork.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = artwork;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState
            {
                highlightedSprite = SpriteOf(asset + "hover"),
                pressedSprite = SpriteOf(asset + "pressed"),
                selectedSprite = SpriteOf(asset + "selected"),
                disabledSprite = SpriteOf(asset + "disabled")
            };
            var name = Label(Layer("Label", rect), localized ? RunText.Get(titleKey) : titleKey,
                textSize, TextAnchor.MiddleCenter, Cream, true);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = Mathf.RoundToInt(textSize * .62f);
            name.resizeTextMaxSize = textSize;
            name.horizontalOverflow = HorizontalWrapMode.Wrap;
            Stretch(name.rectTransform, 9);
            if (localized)
                localize.Add(() => name.text = RunText.Get(titleKey));
            button.onClick.AddListener(() =>
            {
                RunFeedback.Play("ui.click");
                onClick();
            });
            return button;
        }

        static void Fit(Text label, int min, int max)
        {
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = min;
            label.resizeTextMaxSize = max;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
        }

        static void Set(Text label, string value)
        {
            if (label != null && label.text != value) label.text = value;
        }

        static void Show(Component element, bool visible)
        {
            if (element != null && element.gameObject.activeSelf != visible)
                element.gameObject.SetActive(visible);
        }
    }
}

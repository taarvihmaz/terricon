using UnityEngine;
using UnityEngine.UI;

namespace WinterCourtRun
{
    sealed class WorldCoinFeedback : MonoBehaviour
    {
        const int Capacity = 12;
        const float Duration = .95f;
        readonly Popup[] active = new Popup[Capacity];

        sealed class Popup
        {
            public RectTransform Root;
            public CanvasGroup Opacity;
            public Text Amount;
            public Image Icon;
            public Vector2 Origin;
            public float Age;
        }

        public void Show(Vector2 worldPosition, int amount, bool critical = false)
        {
            int slot = 0;
            for (int i = 0; i < active.Length; i++)
            {
                if (active[i] == null || !active[i].Root.gameObject.activeSelf)
                {
                    slot = i;
                    break;
                }
                if (active[i].Age > active[slot].Age) slot = i;
            }

            Popup popup = active[slot] ??= Create();
            popup.Amount.text = (critical ? "−" : "+") + amount;
            popup.Amount.color = critical ? new Color32(255, 171, 77, 255) : new Color32(255, 217, 141, 255);
            popup.Amount.rectTransform.anchoredPosition = critical ? Vector2.right * 4 : Vector2.right * 16;
            popup.Icon.enabled = !critical && popup.Icon.sprite != null;
            popup.Origin = worldPosition + Vector2.up * .85f;
            popup.Age = 0;
            Position(popup);
            popup.Root.gameObject.SetActive(true);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            foreach (Popup popup in active)
            {
                if (popup == null || !popup.Root.gameObject.activeSelf) continue;
                popup.Age += dt;
                if (popup.Age >= Duration) popup.Root.gameObject.SetActive(false);
                else Position(popup);
            }
        }

        static void Position(Popup popup)
        {
            float t = popup.Age / Duration;
            popup.Root.position = popup.Origin + Vector2.up * (.84f * Mathf.SmoothStep(0, 1, t));
            popup.Opacity.alpha = 1f - Mathf.InverseLerp(.58f, 1f, t);
        }

        Popup Create()
        {
            var root = new GameObject("Coin reward", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            var rect = (RectTransform)root.transform;
            rect.SetParent(transform, false);
            rect.sizeDelta = new Vector2(80, 24);
            rect.localScale = Vector3.one * .014f;
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 31400;

            var icon = new GameObject("Coin", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            icon.rectTransform.SetParent(rect, false);
            icon.rectTransform.sizeDelta = Vector2.one * 19;
            icon.rectTransform.anchoredPosition = Vector2.left * 25;
            icon.sprite = RunUi.Stage9CurrencySprite();
            icon.preserveAspect = true;
            icon.enabled = icon.sprite != null;
            icon.raycastTarget = false;

            var label = new GameObject("Amount", typeof(RectTransform), typeof(Text), typeof(Outline)).GetComponent<Text>();
            label.rectTransform.SetParent(rect, false);
            label.rectTransform.sizeDelta = new Vector2(58, 24);
            label.rectTransform.anchoredPosition = Vector2.right * 16;
            label.font = RunText.Font;
            label.fontSize = 18;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            var outline = label.GetComponent<Outline>();
            outline.effectColor = new Color32(38, 23, 33, 235);
            outline.effectDistance = new Vector2(1, -1);
            return new Popup { Root = rect, Opacity = root.GetComponent<CanvasGroup>(), Amount = label, Icon = icon };
        }
    }
}

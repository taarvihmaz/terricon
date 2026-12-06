using UnityEngine;
using UnityEngine.SceneManagement;

namespace WinterCourtCombat
{
    internal static class EnemyThoughts
    {
        const string Assets = "EnemyThoughts/";
        const float Lifetime = 1.72f;
        static readonly string[] IconNames =
        {
            "Horse", "Goat", "Baursaks", "Tea", "Dombra", "Yurt", "Beshbarmak", "Ornament"
        };
        static readonly Bubble[] Pool = new Bubble[2];
        static Sprite[] icons;
        static Sprite background;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetPool()
        {
            for (int i = 0; i < Pool.Length; i++) Pool[i] = null;
            icons = null;
            background = null;
        }

        public static Bubble Borrow(EnemyFeedback owner, int choice)
        {
            for (int i = 0; i < Pool.Length; i++)
            {
                Bubble bubble = Pool[i];
                if (bubble == null || bubble.Root == null)
                    Pool[i] = bubble = new Bubble(owner.gameObject.scene);
                if (bubble.Owner != null || bubble.Root.scene != owner.gameObject.scene) continue;

                LoadSprites();
                Sprite icon = icons[choice % icons.Length];
                if (background == null || icon == null) return null;
                bubble.Set(owner, icon);
                return bubble;
            }
            return null;
        }

        static void LoadSprites()
        {
            if (icons != null) return;
            background = Resources.Load<Sprite>(Assets + "Bubble");
            icons = new Sprite[IconNames.Length];
            for (int i = 0; i < icons.Length; i++) icons[i] = Resources.Load<Sprite>(Assets + IconNames[i]);
        }

        internal sealed class Bubble
        {
            public readonly GameObject Root;
            public EnemyFeedback Owner { get; private set; }
            readonly SpriteRenderer cloud;
            readonly SpriteRenderer icon;
            float visibleAt;

            public Bubble(Scene scene)
            {
                Root = new GameObject("Enemy Thought Bubble");
                SceneManager.MoveGameObjectToScene(Root, scene);
                cloud = Root.AddComponent<SpriteRenderer>();
                icon = new GameObject("Thought Icon").AddComponent<SpriteRenderer>();
                icon.transform.SetParent(Root.transform, false);
                icon.transform.localPosition = Vector3.up * .08f;
                icon.transform.localScale = Vector3.one * .80f;
                Root.SetActive(false);
            }

            public void Set(EnemyFeedback owner, Sprite symbol)
            {
                Owner = owner;
                visibleAt = Time.time;
                cloud.sprite = background;
                icon.sprite = symbol;
                Root.SetActive(true);
            }

            public bool Show(Vector2 basePosition, SpriteRenderer actor)
            {
                float age = Time.time - visibleAt;
                if (age >= Lifetime) return false;
                float up = Mathf.SmoothStep(0f, .2f, Mathf.Clamp01(age / Lifetime));
                float opacity = Mathf.Min(age / .24f, (Lifetime - age) / .3f);
                var tint = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(opacity)));
                Root.transform.position = basePosition + Vector2.up * up;
                cloud.color = icon.color = tint;
                cloud.sharedMaterial = icon.sharedMaterial = actor.sharedMaterial;
                cloud.sortingLayerID = icon.sortingLayerID = actor.sortingLayerID;
                cloud.sortingOrder = Mathf.Min(short.MaxValue - 1, actor.sortingOrder + 8);
                icon.sortingOrder = cloud.sortingOrder + 1;
                return true;
            }

            public void Release()
            {
                if (Root != null) Root.SetActive(false);
                Owner = null;
            }
        }
    }
}

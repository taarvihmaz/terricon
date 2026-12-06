using UnityEngine;

namespace WinterCourtCombat
{
    [DisallowMultipleComponent]
    public sealed class EnemyFeedback : MonoBehaviour
    {
        static Sprite pixel;

        [Min(0.1f)] public float barHeight = 2.2f;
        [Min(0.1f)] public float barWidth = 0.82f;
        public GameObject blockEffect;

        EnemyBrain brain;
        SpriteRenderer background;
        SpriteRenderer fill;
        KingAttackOutline warning;
        SpriteRenderer preparedSnowball;
        bool warningActive;
        float warningStarted;
        float warningUntil;
        Color warningColor;
        EnemyThoughts.Bubble thought;
        float nextThoughtAt;
        int nextIcon;

        void Awake()
        {
            brain = GetComponent<EnemyBrain>();
            int seed = GetEntityId().GetHashCode() & int.MaxValue;
            nextIcon = seed & 7;
            nextThoughtAt = Time.time + 1.6f + (seed % 91) * .037f;
        }

        public void ShowHealth()
        {
            DismissThought();
            nextThoughtAt = Mathf.Max(nextThoughtAt, Time.time + 2.1f);
            if (brain.Health.IsDead) return;
            if (background == null)
            {
                background = CreateBar("Health bar background", new Color32(20, 27, 46, 255));
                fill = CreateBar("Health bar fill", new Color32(232, 102, 81, 255));
            }
            UpdateHealth();
        }

        public void ShowWarning(float range, float duration)
        {
            BeginWarning(duration, new Color(1f, .57f, .23f));
            warning.Circle(brain.Position, range);
        }

        public void ShowSector(Vector2 heading, float range, float halfAngle, float duration)
        {
            BeginWarning(duration, new Color(1f, .57f, .23f));
            warning.Sector(brain.Position, heading, range, halfAngle);
        }

        public void ShowThrow(Vector2 source, Vector2 heading, float range, float duration)
        {
            BeginWarning(duration, new Color(.47f, .82f, 1f));
            warning.Lane(source, heading, range, .14f);
            var projectile = brain.Settings.thrownSnowball;
            if (projectile == null || projectile.Renderer == null) return;
            if (preparedSnowball == null)
            {
                preparedSnowball = new GameObject("Enemy Snowball In Hands").AddComponent<SpriteRenderer>();
                preparedSnowball.transform.SetParent(transform);
                preparedSnowball.sprite = projectile.Renderer.sprite;
                preparedSnowball.sharedMaterial = projectile.Renderer.sharedMaterial;
            }
            preparedSnowball.transform.position = source;
            preparedSnowball.transform.localScale = Vector3.one * .18f;
            preparedSnowball.enabled = true;
        }

        void BeginWarning(float duration, Color tint)
        {
            warning ??= new KingAttackOutline(transform, brain.Actor.artwork, "Enemy Attack Warning");
            DismissThought();
            warningActive = true;
            warningStarted = Time.time;
            warningUntil = Time.time + Mathf.Max(.01f, duration);
            warningColor = tint;
        }

        public void ClearWarning()
        {
            warningActive = false;
            warning?.Hide();
            if (preparedSnowball != null) preparedSnowball.enabled = false;
        }

        public void FlashBlock()
        {
            if (blockEffect == null) return;
            Vector2 position = brain.Position + brain.Forward * 0.37f + Vector2.up * 0.95f;
            SnowballProjectile.SpawnEffect(blockEffect, position, 0.42f, 0.42f, brain.Actor.artwork);
        }

        public void Dismiss()
        {
            if (background != null) background.gameObject.SetActive(false);
            if (fill != null) fill.gameObject.SetActive(false);
            ClearWarning();
            DismissThought();
        }

        void OnDisable()
        {
            ClearWarning();
            DismissThought();
        }

        void LateUpdate()
        {
            if (background != null && background.gameObject.activeSelf) UpdateHealth();
            TickThought();
            if (!warningActive) return;
            if (Time.time >= warningUntil)
            {
                ClearWarning();
                return;
            }
            var art = brain.Actor.artwork;
            warning.SetSorting(art);
            float progress = Mathf.InverseLerp(warningStarted, warningUntil, Time.time);
            Color tint = warningColor;
            tint.a = Mathf.Lerp(.65f, .95f, progress);
            warning.Show(tint, Mathf.Lerp(.043f, .068f, progress));
            if (preparedSnowball == null || !preparedSnowball.enabled) return;

            preparedSnowball.transform.localScale = Vector3.one * Mathf.Lerp(.18f, .44f, progress);
            preparedSnowball.sortingLayerID = art.sortingLayerID;
            preparedSnowball.sortingOrder = art.sortingOrder + 2;
            preparedSnowball.color = new Color(.68f, .9f, 1f);
        }

        void TickThought()
        {
            if (brain is KingBrain || warningActive || brain.Health.IsDead ||
                brain.State is not (EnemyState.Inactive or EnemyState.Idle or EnemyState.GuardHold))
            {
                DismissThought();
                return;
            }

            SpriteRenderer art = brain.Actor.artwork;
            if (art == null || !art.enabled) return;
            if (thought == null && Time.timeScale > 0f && Time.time >= nextThoughtAt)
            {
                thought = EnemyThoughts.Borrow(this, nextIcon);
                if (thought != null) nextIcon = (nextIcon + 3) & 7;
                nextThoughtAt = Time.time + (thought == null ? 1.3f : 9.3f + nextIcon * .54f);
            }
            if (thought == null) return;

            float height = Mathf.Max(art.bounds.max.y, transform.position.y + barHeight) + .65f;
            if (!thought.Show(new Vector2(art.bounds.center.x + .14f, height), art)) DismissThought();
        }

        void DismissThought()
        {
            thought?.Release();
            thought = null;
        }

        SpriteRenderer CreateBar(string name, Color color)
        {
            if (pixel == null)
                pixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(transform, false);
            renderer.sprite = pixel;
            renderer.sharedMaterial = brain.Actor.artwork.sharedMaterial;
            renderer.color = color;
            return renderer;
        }

        void UpdateHealth()
        {
            var art = brain.Actor.artwork;
            Vector3 scale = transform.lossyScale;
            float health = Mathf.Clamp01(brain.Health.CurrentHealth / brain.Health.MaxHealth);
            float width = barWidth / scale.x;
            float height = barHeight / scale.y;
            float inset = 0.035f / scale.x;
            float innerWidth = (width - inset * 2f) * health;
            background.transform.localPosition = new Vector3(0f, height);
            background.transform.localScale = new Vector3(width, 0.13f / scale.y, 1f);
            background.sortingLayerID = art.sortingLayerID;
            background.sortingOrder = art.sortingOrder + 3;
            fill.transform.localPosition = new Vector3(-width * 0.5f + inset + innerWidth * 0.5f, height);
            fill.transform.localScale = new Vector3(innerWidth, 0.067f / scale.y, 1f);
            fill.sortingLayerID = art.sortingLayerID;
            fill.sortingOrder = art.sortingOrder + 4;
        }
    }
}

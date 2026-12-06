using UnityEngine;

namespace WinterCourtCombat
{
    [DisallowMultipleComponent, RequireComponent(typeof(KingBrain))]
    public sealed class KingBossHud : MonoBehaviour
    {
        [SerializeField] string displayName = "Король щелкунчиков";

        KingBrain boss;
        GUIStyle label;
        bool playerDefeated;
        bool victory;

        void Awake() => boss = GetComponent<KingBrain>();

        void OnEnable()
        {
            CombatEvents.PlayerDied += OnPlayerDied;
            CombatEvents.BossDefeated += OnBossDefeated;
        }

        void OnDisable()
        {
            CombatEvents.PlayerDied -= OnPlayerDied;
            CombatEvents.BossDefeated -= OnBossDefeated;
        }

        void OnPlayerDied(Health player)
        {
            if (player.gameObject.scene == gameObject.scene && boss.IsEngaged && !victory)
                playerDefeated = true;
        }

        void OnBossDefeated(KingBrain defeated)
        {
            if (defeated == boss && !playerDefeated)
                victory = true;
        }

        void OnGUI()
        {
            if (WinterCourtRun.RunSession.Instance != null ||
                Event.current.type != EventType.Repaint || boss.Health == null)
                return;

            if (victory || playerDefeated)
            {
                float resultWidth = Mathf.Min(360, Screen.width - 24);
                var result = new Rect((Screen.width - resultWidth) / 2, Screen.height * 0.36f, resultWidth, 62);
                Fill(result, new Color(0.07f, 0.09f, 0.14f, 0.95f));
                GUI.Label(result, victory ? "Король щелкунчиков повержен" : "Orbi отключён", Label);
                return;
            }
            if (!boss.IsEngaged || boss.IsDefeated)
                return;

            float width = Mathf.Min(460, Screen.width - 24);
            var panel = new Rect((Screen.width - width) / 2, 12, width, 66);
            var bar = new Rect(panel.x + 10, panel.y + 31, panel.width - 20, 9);
            Fill(panel, new Color(0.07f, 0.09f, 0.14f, 0.88f));
            GUI.Label(new Rect(panel.x, panel.y + 2, panel.width, 26), displayName, Label);
            Fill(bar, new Color(0.23f, 0.27f, 0.34f));
            bar.width *= Mathf.Clamp01(boss.Health.CurrentHealth / boss.Health.MaxHealth);
            Fill(bar, boss.Phase == 2 ? new Color(0.98f, 0.49f, 0.31f) : new Color(0.47f, 0.76f, 0.98f));
            GUI.Label(new Rect(panel.x, panel.y + 40, panel.width, 23),
                $"{Mathf.CeilToInt(boss.Health.CurrentHealth)} / {Mathf.CeilToInt(boss.Health.MaxHealth)} HP    •    Фаза {boss.Phase}", Label);
        }

        GUIStyle Label => label ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 15
        };

        static void Fill(Rect rect, Color color)
        {
            Color saved = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = saved;
        }
    }
}

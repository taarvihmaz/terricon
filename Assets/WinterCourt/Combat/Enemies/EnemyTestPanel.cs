using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WinterCourtCombat
{
    public sealed class EnemyTestPanel : MonoBehaviour
    {
        static readonly string[] EnemyLabels = { "Пехотинец", "Гвардеец", "Стрелок", "Снеговик", "Все типы" };
        const int Mixed = 4;
        const int MaximumCount = 40;

        [SerializeField] EnemyBrain[] prefabs;

        readonly List<EnemyBrain> spawned = new List<EnemyBrain>(MaximumCount);
        OrbiWalker player;
        Health playerHealth;
        bool visible = true;
        bool showRoutes;
        bool showRanges;
        bool reloading;
        bool mouseCaptured;
        int type = Mixed;
        int count = 4;
        Vector2 scroll;

        Rect Area => new Rect(12f, 12f, Mathf.Min(292f, Screen.width - 24f), Mathf.Min(470f, Screen.height - 24f));

        void Start()
        {
            foreach (var candidate in FindObjectsByType<OrbiWalker>())
                if (candidate.gameObject.scene == gameObject.scene)
                {
                    player = candidate;
                    playerHealth = player.GetComponent<Health>();
                    break;
                }
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1)) visible = !visible;
            if (player == null) return;

            Vector2 pointer = Input.mousePosition;
            pointer.y = Screen.height - pointer.y;
            bool overPanel = visible && Area.Contains(pointer);
            if (overPanel == mouseCaptured) return;

            mouseCaptured = overPanel;
            player.MouseAnimationInput = !mouseCaptured;
        }

        void OnDisable()
        {
            if (mouseCaptured && player != null) player.MouseAnimationInput = true;
        }

        void OnGUI()
        {
            if (!visible || prefabs == null || prefabs.Length != 4) return;
            GUILayout.BeginArea(Area, GUI.skin.box);
            GUILayout.Label("EnemyTest  ·  F1 скрывает панель");
            type = GUILayout.SelectionGrid(type, EnemyLabels, 2);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Количество {count}", GUILayout.Width(103f));
            count = Mathf.RoundToInt(GUILayout.HorizontalSlider(count, 1, MaximumCount));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Расставить")) SetRoster(type, count);
            if (GUILayout.Button("Очистить")) ClearRoster();
            if (GUILayout.Button("Перезапуск")) Restart();
            GUILayout.EndHorizontal();

            showRoutes = GUILayout.Toggle(showRoutes, "Маршруты");
            showRanges = GUILayout.Toggle(showRanges, "Дальность обнаружения и атаки");
            GUILayout.Label("Метки видны при включённом Gizmos.");
            if (playerHealth != null) GUILayout.Label($"Orbi  {playerHealth.CurrentHealth:0}/{playerHealth.MaxHealth:0} HP");

            scroll = GUILayout.BeginScrollView(scroll);
            foreach (var enemy in spawned)
                if (enemy != null)
                    GUILayout.Label($"{EnemyName(enemy)}  {enemy.State}\n{enemy.Health.CurrentHealth:0}/{enemy.Health.MaxHealth:0} HP  ·  урон {enemy.Settings.damage:0}");
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        public void SetRoster(int kind, int quantity)
        {
            if (prefabs == null || prefabs.Length != 4 || kind < 0 || kind > Mixed) return;
            ClearRoster();
            quantity = Mathf.Clamp(quantity, 1, MaximumCount);
            for (int index = 0; index < quantity; index++)
            {
                int columns = Mathf.Min(quantity, 8);
                int column = index % columns;
                int row = index / columns;
                Vector2 position = new Vector2((column - (columns - 1) * 0.5f) * 2.15f, -2.2f + row * 1.05f);
                EnemyBrain enemy = Instantiate(prefabs[kind == Mixed ? index % prefabs.Length : kind], position,
                    Quaternion.identity, transform);
                spawned.Add(enemy);
            }
        }

        void ClearRoster()
        {
            foreach (var enemy in spawned)
                if (enemy != null)
                {
                    enemy.gameObject.SetActive(false);
                    Destroy(enemy.gameObject);
                }
            spawned.Clear();
        }

        void Restart()
        {
            if (reloading) return;
            reloading = true;
            #if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(gameObject.scene.path,
                new LoadSceneParameters(LoadSceneMode.Single));
            #else
            SceneManager.LoadSceneAsync(gameObject.scene.name);
            #endif
        }

        void OnDrawGizmos()
        {
            if (!Application.isPlaying || !visible || (!showRoutes && !showRanges)) return;
            foreach (var enemy in spawned)
            {
                if (enemy == null || enemy.Health.IsDead) continue;
                if (showRanges)
                {
                    DrawCircle(enemy.Position, enemy.Settings.detectionRadius, new Color(0.35f, 0.8f, 1f, 0.4f));
                    DrawCircle(enemy.Position, enemy.Settings.attackRange, new Color(1f, 0.5f, 0.3f, 0.8f));
                }
                if (showRoutes)
                {
                    Gizmos.color = Color.cyan;
                    Vector2 last = enemy.Position;
                    foreach (Vector2 point in enemy.Motor.Path)
                    {
                        Gizmos.DrawLine(last, point);
                        last = point;
                    }
                }
            }
        }

        static void DrawCircle(Vector2 origin, float radius, Color color)
        {
            const int segments = 36;
            Gizmos.color = color;
            Vector2 last = origin + Vector2.up * radius;
            for (int index = 1; index <= segments; index++)
            {
                float angle = index * Mathf.PI * 2f / segments;
                Vector2 point = origin + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
                Gizmos.DrawLine(last, point);
                last = point;
            }
        }

        static string EnemyName(EnemyBrain enemy) => enemy switch
        {
            InfantryBrain => EnemyLabels[0], GuardBrain => EnemyLabels[1],
            ShooterBrain => EnemyLabels[2], SnowmanBrain => EnemyLabels[3], _ => enemy.name
        };
    }
}

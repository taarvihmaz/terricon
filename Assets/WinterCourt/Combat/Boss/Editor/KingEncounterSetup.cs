using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace WinterCourtCombat
{
    public static class KingEncounterSetup
    {
        public const string ArenaPath = "Assets/WinterCourt/Scenes/Atlas/FrozenMine.unity";
        const string Boss = "Assets/WinterCourt/Combat/Boss";
        const string Generated = "Assets/WinterCourt/AnimationIntegration/Generated";
        const string Auxiliary = Generated + "/Auxiliary/Prefabs/";
        const string KingPath = Boss + "/Prefabs/NutcrackerKing.prefab";
        const string ProjectilePath = Boss + "/Prefabs/KingProjectile.prefab";

        [MenuItem("WinterCourt/Combat/Bind King encounter")]
        public static void Sync()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Any(scene => scene.isDirty))
                throw new InvalidOperationException("Exit Play Mode and save the open scenes before binding the King.");

            EnsureFolder("Prefabs");
            EnsureFolder("Settings");
            KingBossSettings balance = LoadOrCreate("KingBalance", (KingBossSettings _) => { });
            EnemySettings motor = LoadOrCreate("KingCombat", (EnemySettings config) =>
            {
                config.maxHealth = 1000;
                config.moveSpeed = 0.8f;
                config.detectionRadius = 8.5f;
                config.attackRange = 2.45f;
                config.damage = 20;
                config.attackInterval = 1.55f;
                config.recoveryDuration = 0.55f;
                config.knockbackResistance = 1;
                config.hitReactionInterval = 1.5f;
                config.interruptAttackOnHit = false;
                config.startsInactive = true;
            });
            SnowballSettings ice = LoadOrCreate("KingIceProjectile", (SnowballSettings config) =>
            {
                config.damage = 15;
                config.flightSpeed = 10;
                config.projectileScale = 1.05f;
                config.maximumDistance = 12;
                config.maximumLifetime = 1.4f;
                config.collisionRadius = 0.20f;
            });

            GameObject shot = BindVariant(ProjectilePath, Auxiliary + "PRJ.KingProjectile.prefab", root =>
            {
                var projectile = Ensure<SnowballProjectile>(root);
                projectile.spriteRenderer = root.GetComponent<SpriteRenderer>();
                projectile.impactPrefab = Require<GameObject>(Auxiliary + "VFX.SnowScatter.prefab");
                projectile.impactScale = 0.75f;
                projectile.showTrail = true;
            });
            GameObject king = BindVariant(KingPath, Generated + "/Prefabs/Nutcracker_King.prefab", root =>
            {
                var body = Ensure<Rigidbody2D>(root);
                body.bodyType = RigidbodyType2D.Kinematic;
                body.gravityScale = 0;
                body.interpolation = RigidbodyInterpolation2D.Interpolate;
                body.constraints = RigidbodyConstraints2D.FreezeRotation;

                var footprint = Ensure<CircleCollider2D>(root);
                footprint.radius = 0.45f;
                footprint.offset = new Vector2(0f, 0.045f);
                footprint.isTrigger = true;

                var hitbox = root.transform.Find("Combat hitbox");
                if (hitbox == null)
                {
                    hitbox = new GameObject("Combat hitbox").transform;
                    hitbox.SetParent(root.transform, false);
                }
                var torso = Ensure<BoxCollider2D>(hitbox.gameObject);
                torso.size = new Vector2(1.52f, 2.95f);
                torso.offset = new Vector2(0f, 1.4f);
                torso.isTrigger = true;

                var health = new SerializedObject(Ensure<Health>(root));
                health.FindProperty("maxHealth").floatValue = motor.maxHealth;
                health.FindProperty("invulnerabilityDuration").floatValue = 0;
                health.ApplyModifiedPropertiesWithoutUndo();

                Ensure<EnemyMotor>(root);
                Ensure<OrbiLighting>(root);
                var attacks = new SerializedObject(Ensure<KingAttacks>(root));
                attacks.FindProperty("projectilePrefab").objectReferenceValue = shot.GetComponent<SnowballProjectile>();
                attacks.FindProperty("projectileSettings").objectReferenceValue = ice;
                attacks.FindProperty("shockwavePrefab").objectReferenceValue = Require<GameObject>(Auxiliary + "VFX.BossShockwave.prefab");
                attacks.ApplyModifiedPropertiesWithoutUndo();

                var brain = new SerializedObject(Ensure<KingBrain>(root));
                brain.FindProperty("settings").objectReferenceValue = motor;
                brain.FindProperty("bossSettings").objectReferenceValue = balance;
                brain.FindProperty("reinforcementPrefab").objectReferenceValue =
                    Require<GameObject>("Assets/WinterCourt/Combat/Enemies/Prefabs/Infantry.prefab");
                brain.FindProperty("phaseEffectPrefab").objectReferenceValue = Require<GameObject>(Auxiliary + "VFX.ElectricArc.prefab");
                brain.FindProperty("defeatEffectPrefab").objectReferenceValue = Require<GameObject>(Auxiliary + "VFX.Sparks.prefab");
                var colliders = brain.FindProperty("hitColliders");
                colliders.arraySize = 2;
                colliders.GetArrayElementAtIndex(0).objectReferenceValue = footprint;
                colliders.GetArrayElementAtIndex(1).objectReferenceValue = torso;
                brain.ApplyModifiedPropertiesWithoutUndo();
                Ensure<KingBossHud>(root);
            });

            Scene arena = EditorSceneManager.OpenScene(ArenaPath);
            var player = arena.GetRootGameObjects().FirstOrDefault(root => root.GetComponent<OrbiWalker>() != null);
            // The archive entrance marker is outside the existing closed edge collider.
            if (player != null && Mathf.Approximately(player.transform.position.y, -8.27f))
            {
                Vector3 spawn = player.transform.position;
                spawn.y = -5.65f;
                player.transform.position = spawn;
                PrefabUtility.RecordPrefabInstancePropertyModifications(player.transform);
                EditorSceneManager.MarkSceneDirty(arena);
            }

            if (arena.GetRootGameObjects().All(root => root.GetComponent<KingBrain>() == null))
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(king, arena);
                instance.transform.position = new Vector3(0f, 1.1f, 0f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                EditorSceneManager.MarkSceneDirty(arena);
            }
            if (arena.isDirty && !EditorSceneManager.SaveScene(arena))
                throw new IOException("Unable to save the FrozenMine scene.");
            AssetDatabase.SaveAssets();
        }

        static void EnsureFolder(string name)
        {
            if (!AssetDatabase.IsValidFolder(Boss + "/" + name))
                AssetDatabase.CreateFolder(Boss, name);
        }

        static T LoadOrCreate<T>(string name, Action<T> configure) where T : ScriptableObject
        {
            string path = $"{Boss}/Settings/{name}.asset";
            T settings = AssetDatabase.LoadAssetAtPath<T>(path);
            if (settings != null)
                return settings;

            settings = ScriptableObject.CreateInstance<T>();
            configure(settings);
            AssetDatabase.CreateAsset(settings, path);
            return settings;
        }

        static GameObject BindVariant(string path, string source, Action<GameObject> configure)
        {
            bool existing = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
            Scene preview = existing ? default : EditorSceneManager.NewPreviewScene();
            GameObject root = existing ? PrefabUtility.LoadPrefabContents(path) :
                (GameObject)PrefabUtility.InstantiatePrefab(Require<GameObject>(source), preview);
            try
            {
                configure(root);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                if (!saved)
                    throw new IOException("Unable to save " + path);
                return prefab;
            }
            finally
            {
                if (existing)
                    PrefabUtility.UnloadPrefabContents(root);
                else
                    EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        static T Ensure<T>(GameObject root) where T : Component =>
            root.TryGetComponent(out T component) ? component : root.AddComponent<T>();

        static T Require<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path) ??
            throw new FileNotFoundException("Required asset is missing.", path);
    }
}

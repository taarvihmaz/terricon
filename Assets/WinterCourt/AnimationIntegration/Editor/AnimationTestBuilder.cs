using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WinterCourtAnimation
{
    public static class AnimationTestBuilder
    {
        public const string ScenePath = "Assets/WinterCourt/Scenes/AnimationTest.unity";
        const string PrefabDirectory = "Assets/WinterCourt/AnimationIntegration/Generated/Prefabs/";

        [MenuItem("WinterCourt/Build Animation Test")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play Mode before rebuilding AnimationTest.");

            var existing = SceneManager.GetSceneByPath(ScenePath);
            if (existing.isLoaded && existing.isDirty)
                throw new InvalidOperationException("AnimationTest has unsaved changes. Save them before rebuilding.");

            Vector3 orbiScale = ReadGameScale();
            var prefabs = new GameObject[AnimationTestPanel.Characters.Length];
            for (int i = 0; i < prefabs.Length; ++i)
            {
                string path = PrefabDirectory + AnimationTestPanel.Characters[i] + ".prefab";
                prefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefabs[i] || !prefabs[i].GetComponentInChildren<DirectionalActor>()
                    || !prefabs[i].GetComponentInChildren<Animator>())
                    throw new InvalidOperationException($"Import the animated prefab before building the scene: {path}");
            }

            if (existing.isLoaded)
                EditorSceneManager.CloseScene(existing, true);

            var active = SceneManager.GetActiveScene();
            if (active.IsValid() && string.IsNullOrEmpty(active.path))
            {
                if (active.isDirty || SceneManager.sceneCount != 1)
                    throw new InvalidOperationException("Save the untitled scene before rebuilding AnimationTest.");
                EditorSceneManager.OpenScene(WinterCourtIntegration.MainScene, OpenSceneMode.Single);
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                var cameraObject = InScene(scene, "Animation Camera");
                cameraObject.tag = "MainCamera";
                cameraObject.transform.position = new Vector3(0, -0.35f, -20f);
                var camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 8.93023f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.10f, 0.145f, 0.19f);
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.rect = new Rect(0.25f, 0, 0.75f, 1);

                var actors = new DirectionalActor[prefabs.Length];
                for (int i = 0; i < prefabs.Length; ++i)
                {
                    var actor = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i], scene);
                    actor.transform.position = new Vector3((i % 3 - 1) * 6.3f, i < 3 ? 2.2f : -5.45f, 0f);
                    actors[i] = actor.GetComponentInChildren<DirectionalActor>();
                    actor.transform.localScale = orbiScale;
                }

                var orbi = actors[0].GetComponent<OrbiAnimationDriver>();
                if (!orbi)
                    orbi = actors[0].gameObject.AddComponent<OrbiAnimationDriver>();
                orbi.actor = actors[0];
                InScene(scene, "Animation QA").AddComponent<AnimationTestPanel>().Bind(camera, actors, orbi);

                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new InvalidOperationException($"Could not save {ScenePath}.");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        static Vector3 ReadGameScale()
        {
            const string path = "Assets/WinterCourt/Scenes/Atlas/WinterCourt.unity";
            Scene window = SceneManager.GetSceneByPath(path);
            bool opened = !window.isLoaded;
            if (opened)
                window = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                foreach (GameObject root in window.GetRootGameObjects())
                {
                    OrbiWalker walker = root.GetComponentInChildren<OrbiWalker>(true);
                    if (walker && walker.artwork)
                        return walker.artwork.transform.lossyScale;
                }
                throw new InvalidOperationException("The original Orbi scale could not be read from WinterCourt.");
            }
            finally
            {
                if (opened)
                    EditorSceneManager.CloseScene(window, true);
            }
        }

        static GameObject InScene(Scene scene, string name)
        {
            var instance = new GameObject(name);
            SceneManager.MoveGameObjectToScene(instance, scene);
            return instance;
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtRun;

public sealed class WinterMapTour : MonoBehaviour
{
    const string MapFolder = "Assets/WinterCourt/Scenes/";
    AsyncOperation transition;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void StartTour()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
        Install(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    static void Install(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid() || !scene.isLoaded || !IsWinterMap(scene.path))
            return;

        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponent<WinterMapTour>() != null)
                return;

        var controls = new GameObject("Map tour controls");
        SceneManager.MoveGameObjectToScene(controls, scene);
        controls.AddComponent<WinterMapTour>();
    }

    static bool IsWinterMap(string path)
    {
        return !string.IsNullOrEmpty(path) &&
               path.StartsWith(MapFolder, StringComparison.Ordinal) &&
               path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase);
    }

    void Update()
    {
        bool left = Input.GetKeyDown(KeyCode.LeftArrow);
        bool right = Input.GetKeyDown(KeyCode.RightArrow);
        if (left == right)
            return;

        Step(right ? 1 : -1);
    }

    public bool TryAdvance() => Step(1);

    bool Step(int step)
    {
        if (RunSession.Instance != null || gameObject.scene != SceneManager.GetActiveScene() ||
            (transition != null && !transition.isDone))
            return false;

        int count = SceneManager.sceneCountInBuildSettings;
        int current = gameObject.scene.buildIndex;
        if (count < 2 || current < 0 || current >= count)
            return false;

        int target = current;
        for (int i = 1; i < count; i++)
        {
            target = (target + step + count) % count;
            if (IsWinterMap(SceneUtility.GetScenePathByBuildIndex(target)))
            {
                transition = SceneManager.LoadSceneAsync(target, LoadSceneMode.Single);
                return transition != null;
            }
        }
        return false;
    }
}

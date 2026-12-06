using System;
using UnityEditor;
using UnityEngine;

namespace WinterCourtAnimation
{
    public static class WinterCourtIntegration
    {
        public const string MainScene = "Assets/WinterCourt/Scenes/Atlas/WinterCourt.unity";
        public const string OrbiPrefab = "Assets/WinterCourt/Orbi/Orbi.prefab";
        const string Generated = "Assets/WinterCourt/AnimationIntegration/Generated";

        [MenuItem("WinterCourt/Animations/Prepare integration")]
        public static void PrepareBatch()
        {
            GameeImporter.ImportBatch();
            AnimationTestBuilder.Build();
        }

        [MenuItem("WinterCourt/Animations/Update existing Orbi")]
        public static void BindMainBatch()
        {
            var generated = AssetDatabase.LoadAssetAtPath<GameObject>(Generated + "/Prefabs/Orbi.prefab");
            var template = generated == null ? null : generated.GetComponentInChildren<DirectionalActor>(true);
            if (template == null || template.animator == null || template.artwork == null)
                throw new InvalidOperationException("Import the Orbi animation set before updating its game prefab.");

            var prefabGuid = AssetDatabase.AssetPathToGUID(OrbiPrefab);
            if (string.IsNullOrEmpty(prefabGuid))
                throw new InvalidOperationException("The existing game prefab was not found.");

            var root = PrefabUtility.LoadPrefabContents(OrbiPrefab);
            try
            {
                var walker = root.GetComponent<OrbiWalker>();
                if (walker == null || walker.animator == null || walker.artwork == null)
                    throw new InvalidOperationException("Existing Orbi movement or renderer references are missing.");

                var actor = walker.animator.GetComponent<DirectionalActor>();
                if (actor == null) actor = walker.animator.gameObject.AddComponent<DirectionalActor>();
                var driver = actor.GetComponent<OrbiAnimationDriver>();
                if (driver == null) driver = actor.gameObject.AddComponent<OrbiAnimationDriver>();

                actor.character = template.character;
                actor.animator = walker.animator;
                actor.artwork = walker.artwork;
                actor.actions = (string[])template.actions.Clone();
                actor.initialDirection = template.initialDirection;
                actor.sortByY = true;
                actor.sortingBase = walker.artwork.sortingOrder;
                actor.sortingReferenceY = -5.34f;
                actor.sortingUnitsPerUnit = 1f;
                actor.sortingOrigin = root.transform;
                actor.companionRenderer = root.transform.Find("Contact shadow")?.GetComponent<SpriteRenderer>();
                actor.companionSortingOffset = -1;
                actor.artwork.sprite = template.artwork.sprite;
                actor.artwork.flipX = false;
                actor.artwork.flipY = false;
                actor.artwork.spriteSortPoint = SpriteSortPoint.Pivot;
                actor.animator.runtimeAnimatorController = template.animator.runtimeAnimatorController;
                driver.actor = actor;
                walker.MouseAnimationInput = true;
                PrefabUtility.SaveAsPrefabAsset(root, OrbiPrefab, out var saved);
                if (!saved) throw new InvalidOperationException("Unity could not save the existing game prefab.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            if (AssetDatabase.AssetPathToGUID(OrbiPrefab) != prefabGuid)
                throw new InvalidOperationException("The existing prefab GUID changed.");
            AssetDatabase.SaveAssets();
            Debug.Log("WinterCourt's existing Orbi prefab now uses the directional controller.");
        }
    }
}

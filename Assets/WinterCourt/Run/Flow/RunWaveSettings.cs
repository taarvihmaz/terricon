using System;
using UnityEngine;

namespace WinterCourtRun
{
    [Serializable]
    public struct WaveComposition
    {
        [Min(0)] public int infantry;
        [Min(0)] public int shooters;
        [Min(0)] public int guards;
        [Min(0)] public int snowmen;
    }

    [CreateAssetMenu(menuName = "WinterCourt/Run and wave settings")]
    public sealed class RunWaveSettings : ScriptableObject
    {
        public GameObject infantry;
        public GameObject shooter;
        public GameObject guard;
        public GameObject snowman;
        public GameObject spawnEffect;

        public WaveComposition[] waves =
        {
            new WaveComposition { infantry = 3 },
            new WaveComposition { infantry = 3, shooters = 2 },
            new WaveComposition { infantry = 3, guards = 2, snowmen = 1 },
            new WaveComposition { infantry = 3, shooters = 2, guards = 1, snowmen = 1 }
        };

        [Min(0)] public float firstWaveDelay = 2f;
        [Min(0)] public float betweenWaves = 5f;
        [Min(0.15f)] public float spawnInterval = 0.9f;
        [Min(5)] public float unreachableRecoveryAfter = 17f;
        [Min(0)] public float victoryPresentation = 1.1f;
        [Min(0)] public float defeatPresentation = 1.25f;
        [Min(0)] public int pointsPerEnemy = 100;
        [Min(0)] public int pointsPerChest = 150;
        [Min(0)] public int pointsForBoss = 1000;
        [Min(0)] public int pointsForClearingRun = 500;

        public bool HasEnemies => infantry != null && shooter != null && guard != null && snowman != null &&
            waves != null && waves.Length != 0;
    }
}

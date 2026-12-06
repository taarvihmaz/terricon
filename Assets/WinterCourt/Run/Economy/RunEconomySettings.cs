using System;
using UnityEngine;

namespace WinterCourtRun
{
    [CreateAssetMenu(menuName = "WinterCourt/Run Economy", fileName = "WinterCourtEconomy")]
    public sealed class RunEconomySettings : ScriptableObject
    {
        [Serializable]
        public sealed class ChestStyle
        {
            public GameObject closed;
            public GameObject opening;
            public GameObject opened;
            [Min(0)] public int currency;
            [Range(0f, 1f)] public float upgradeChance;
            public Color shadowTint = new Color(0.72f, 0.88f, 1f, 1f);
        }

        public GameObject openingEffect;
        public ChestStyle common = new ChestStyle { currency = 32, upgradeChance = 0.30f };
        public ChestStyle rare = new ChestStyle { currency = 46, upgradeChance = 1f };
        public ChestStyle legendary = new ChestStyle { currency = 62, upgradeChance = 1f };
        [Min(1)] public int infantryCurrency = 10;
        [Min(1)] public int guardCurrency = 25;
        [Min(1)] public int shooterCurrency = 15;
        [Min(1)] public int snowmanCurrency = 20;
        [Min(0)] public int tutorialChestCurrency = 32;
        [Range(0f, 1f)] public float enemyChestChance = 0.12f;
        [Range(0f, 1f)] public float rareChestChance = 0.22f;
        [Range(0f, 1f)] public float legendaryChestChance = 0.04f;
        [Min(0.1f)] public float interactReach = 1.25f;
        [Min(0.1f)] public float chestClearance = 0.50f;
        [Min(0.1f)] public float chestFallHeight = 2.6f;
        [Min(0.1f)] public float chestFallDuration = 0.85f;
        [Min(0.1f)] public float chestWorldSize = 1.28f;

        public ChestStyle StyleAt(int rarity) => rarity switch
        {
            2 => legendary,
            1 => rare,
            _ => common
        };
    }
}

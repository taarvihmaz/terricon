using System;
using System.Collections.Generic;
using UnityEngine;
using WinterCourtCombat;

namespace WinterCourtRun
{
    [Serializable]
    public sealed class UpgradeNode
    {
        [Serializable]
        sealed class Localization
        {
            [SerializeField] string ru;
            [SerializeField] string en;
            [SerializeField] string kk;

            public string For(string language)
            {
                string selected = language switch { "en" => en, "kk" => kk, _ => ru };
                return string.IsNullOrEmpty(selected) ? en ?? ru ?? kk ?? "" : selected;
            }
        }

        [SerializeField] string id;
        [SerializeField] string branch;
        [SerializeField] string type;
        [SerializeField] string icon;
        [SerializeField] int x;
        [SerializeField] int y;
        [SerializeField] int tier;
        [SerializeField] int maxLevel;
        [SerializeField] int basePrice;
        [SerializeField] int priceStep;
        [SerializeField] float amount;
        [SerializeField] string[] prerequisites;
        [SerializeField] Vector2[] route;
        [SerializeField] Localization title;
        [SerializeField] Localization description;

        public string Id => id;
        public string Branch => branch;
        public string Type => type;
        public string Icon => icon;
        public int X => x;
        public int Y => y;
        public int Tier => tier;
        public int MaxLevel => Mathf.Clamp(maxLevel, 1, 9);
        public IReadOnlyList<string> Prerequisites => prerequisites ?? Array.Empty<string>();
        public IReadOnlyList<Vector2> Route => route ?? Array.Empty<Vector2>();
        public string Title => TitleFor("ru");
        public string Description => DescriptionFor("ru");
        public string TitleFor(string language) => title?.For(language) ?? id;
        public string DescriptionFor(string language) => description?.For(language) ?? "";

        internal int BasePrice => Mathf.Clamp(basePrice, 1, 9999);
        internal int PriceStep => Mathf.Clamp(priceStep, 0, 9999);
        internal float Amount => float.IsFinite(amount) ? Mathf.Clamp(amount, 0f, 100f) : 0f;
        internal int Rarity => type switch { "advanced" => 1, "major" or "special" => 2, _ => 0 };
    }

    [DisallowMultipleComponent]
    public sealed class RunUpgrades : MonoBehaviour
    {
        [Serializable]
        sealed class Catalog
        {
            public UpgradeNode[] nodes;
        }

        const string Core = "core";
        const string CatalogPath = "WinterCourt/SkillTree";

        readonly Dictionary<string, UpgradeNode> definitions = new(StringComparer.Ordinal);
        readonly Dictionary<string, int> levels = new(StringComparer.Ordinal);
        readonly List<UpgradeNode> catalog = new();
        readonly List<UpgradeNode> eligibleAwards = new();
        readonly Queue<float> repairCharges = new();

        RunUpgradeVisuals visuals;
        OrbiWalker player;
        Health health;
        OrbiSnowballThrower thrower;
        SnowballSettings originalBall;
        SnowballSettings runBall;
        float originalHealth;
        float originalSpeed;
        float? carriedHealth;
        float? carriedStamina;
        bool changing;

        public IReadOnlyList<UpgradeNode> Nodes => catalog;
        public int PurchasedCount { get; private set; }
        public int AcquiredCount { get; private set; }
        public float CurrencyMultiplier => 1f + Mathf.Clamp(Effect("capacitor") +
            (Level("magnet") > 0 ? 0.08f : 0f) + (Level("vortex") > 0 ? 0.16f : 0f), 0f, 1f);
        public float Luck => Mathf.Clamp(Effect("prototype"), 0f, 0.35f);

        public event Action<UpgradeNode, bool> Unlocked;

        void Awake()
        {
            var source = Resources.Load<TextAsset>(CatalogPath);
            if (source == null)
            {
                Debug.LogError($"Missing upgrade catalog Resources/{CatalogPath}.json.");
                return;
            }

            var parsed = JsonUtility.FromJson<Catalog>(source.text);
            if (parsed?.nodes == null)
                return;

            foreach (UpgradeNode node in parsed.nodes)
            {
                if (node == null || string.IsNullOrWhiteSpace(node.Id) || !definitions.TryAdd(node.Id, node))
                    continue;
                catalog.Add(node);
            }
            visuals = Resources.Load<RunUpgradeVisuals>("WinterCourt/UpgradeVisuals");
        }

        public void ResetRun()
        {
            Unbind();
            levels.Clear();
            repairCharges.Clear();
            carriedHealth = null;
            carriedStamina = null;
            PurchasedCount = 0;
            AcquiredCount = 0;
            changing = false;
        }

        void OnDestroy() => Unbind();

        public void CaptureHealth()
        {
            if (health != null && !health.IsDead)
                carriedHealth = health.CurrentHealth;
            if (player != null)
                carriedStamina = player.Stamina;
        }

        public void Bind(OrbiWalker next)
        {
            if (next == null || player == next)
                return;

            Unbind();
            player = next;
            originalSpeed = player.speed;
            health = player.GetComponent<Health>();
            if (health != null)
            {
                originalHealth = health.MaxHealth;
                health.Damaged += ApplyRepairCharge;
            }

            thrower = player.GetComponent<OrbiSnowballThrower>();
            originalBall = thrower != null ? thrower.settings : null;
            if (originalBall != null)
            {
                runBall = Instantiate(originalBall);
                runBall.name = "Run Snowball Settings";
                runBall.hideFlags = HideFlags.DontSave;
                thrower.settings = runBall;
            }
            ApplyStats(carriedHealth, carriedStamina);
            carriedHealth = null;
            carriedStamina = null;
        }

        void Unbind()
        {
            if (player != null)
            {
                player.speed = originalSpeed;
                player.ApplyMotionBonuses(default);
            }
            if (health != null)
            {
                health.Damaged -= ApplyRepairCharge;
                health.ClearRunStats();
            }

            if (thrower != null && thrower.settings == runBall)
            {
                thrower.settings = originalBall;
                thrower.ApplySettings();
            }
            if (runBall != null)
                Destroy(runBall);

            player = null;
            health = null;
            thrower = null;
            originalBall = null;
            runBall = null;
        }

        public int Level(string id) => id == Core && definitions.ContainsKey(Core) ? 1 :
            id != null && levels.TryGetValue(id, out int count) ? count : 0;

        public int Price(string id)
        {
            if (id == null || id == Core || !definitions.TryGetValue(id, out var node) || Level(id) >= node.MaxLevel)
                return 0;

            int basePrice = node.BasePrice + node.PriceStep * Level(id);
            float discount = Level("prototype") > 0 ? 0.12f : 0f;
            return Mathf.Max(1, Mathf.CeilToInt(basePrice * (1f - discount)));
        }

        public bool CanBuy(string id)
        {
            var session = RunSession.Instance;
            return !changing && session != null && session.IsRunning && session.Economy != null &&
                id != null && definitions.TryGetValue(id, out var node) && Eligible(node) &&
                session.Economy.Currency >= Price(id);
        }

        public bool TryBuy(string id)
        {
            if (!CanBuy(id))
                return false;

            changing = true;
            try
            {
                if (!RunSession.Instance.Economy.TrySpend(Price(id)))
                    return false;

                Grant(definitions[id], purchased: true);
                return true;
            }
            finally
            {
                changing = false;
            }
        }

        public bool TryAward(int rarity)
        {
            var session = RunSession.Instance;
            if (changing || session == null || !session.IsRunning)
                return false;

            eligibleAwards.Clear();
            int best = -1;
            foreach (UpgradeNode node in catalog)
            {
                if (node.Rarity > rarity || node.Rarity < best || !Eligible(node))
                    continue;

                if (node.Rarity > best)
                {
                    eligibleAwards.Clear();
                    best = node.Rarity;
                }
                eligibleAwards.Add(node);
            }
            if (eligibleAwards.Count == 0)
                return false;

            var selection = eligibleAwards[UnityEngine.Random.Range(0, eligibleAwards.Count)];
            changing = true;
            try
            {
                Grant(selection, purchased: false);
                return true;
            }
            finally
            {
                changing = false;
            }
        }

        bool Eligible(UpgradeNode node)
        {
            if (node.Id == Core || Level(node.Id) >= node.MaxLevel)
                return false;

            foreach (string predecessor in node.Prerequisites)
                if (Level(predecessor) == 0)
                    return false;

            return true;
        }

        void Grant(UpgradeNode node, bool purchased)
        {
            levels[node.Id] = Level(node.Id) + 1;
            AcquiredCount++;
            if (purchased)
                PurchasedCount++;

            ApplyStats();
            if (node.Id == "repair" && node.Amount > 0f)
            {
                repairCharges.Enqueue(node.Amount);
                ApplyRepairCharge(health);
            }
            Unlocked?.Invoke(node, purchased);
        }

        void ApplyStats(float? restored = null, float? restoredStamina = null)
        {
            if (player == null)
                return;

            player.speed = originalSpeed * Mathf.Clamp(1f + Effect("mobility"), 1f, 1.5f);
            player.ApplyMotionBonuses(new OrbiWalker.MotionBonuses
            {
                SprintSpeed = Mathf.Min(Effect("sprint_speed"), 0.25f),
                SprintEconomy = Mathf.Min(Effect("sprint_economy"), 0.5f),
                DashCooldown = Mathf.Min(Effect("dash_cooldown"), 0.55f),
                DashDistance = Mathf.Min(Effect("dash_distance"), 0.5f),
                DashEconomy = Mathf.Min(Effect("dash_economy"), 0.6f),
                StaminaCapacity = Mathf.Min(Effect("stamina_capacity"), 60f),
                StaminaRegen = Mathf.Min(Effect("stamina_regen"), 0.6f),
                StaminaDelay = Mathf.Min(Effect("stamina_delay"), 0.65f)
            }, restoredStamina);
            if (health != null)
                health.ConfigureRunStats(originalHealth + Mathf.Min(Effect("health"), 60f),
                    1f - Effect("armor"), Effect("fortress"), restored);

            if (runBall == null || originalBall == null || thrower == null)
                return;

            float size = 1f + Mathf.Min(Effect("mass"), 0.5f);
            float speed = 1f + Mathf.Min(Effect("velocity"), 0.65f);
            float range = 1f + Mathf.Min(Effect("compression"), 0.55f);
            runBall.damage = originalBall.damage * (1f + Mathf.Min(Effect("impact"), 0.6f));
            runBall.flightSpeed = originalBall.flightSpeed * speed;
            runBall.projectileScale = originalBall.projectileScale * size;
            runBall.collisionRadius = originalBall.collisionRadius * size;
            runBall.maximumDistance = originalBall.maximumDistance * range;
            runBall.maximumLifetime = originalBall.maximumLifetime * range;
            runBall.preparationDuration = Mathf.Max(0.20f, originalBall.preparationDuration * (1f - Effect("servo")));
            runBall.minimumThrowInterval = Mathf.Max(0.11f,
                originalBall.minimumThrowInterval / (1f + Effect("overdrive")));
            runBall.throwRecoverySpeed = 1f + Mathf.Min(Effect("overdrive"), 0.5f);
            runBall.pierceCount = Mathf.Clamp(originalBall.pierceCount + Mathf.RoundToInt(Effect("pierce")), 0, 3);
            runBall.criticalChance = Mathf.Clamp(originalBall.criticalChance + Effect("critical"), 0f, 0.4f);
            runBall.criticalMultiplier = Mathf.Clamp(originalBall.criticalMultiplier + Effect("critical_power"), 1f, 1.8f);
            runBall.chargeDuration = Mathf.Max(0.4f, originalBall.chargeDuration / (1f + Mathf.Min(Effect("charge_speed"), 0.5f)));
            runBall.maxChargeMultiplier = Mathf.Clamp(originalBall.maxChargeMultiplier + Effect("charge_power"), 1f, 2.25f);
            runBall.splitDamageScale = Mathf.Clamp(Effect("split"), 0f, 0.5f);
            runBall.barrageDamageScale = Mathf.Clamp(Effect("barrage"), 0f, 0.4f);

            runBall.slowFraction = Mathf.Clamp(Effect("freeze") + Effect("deep_freeze") + Effect("absolute_zero"), 0f, 0.8f);
            runBall.slowDuration = runBall.slowFraction > 0f ? Mathf.Clamp(1.15f + Effect("duration"), 0f, 4f) : 0f;
            runBall.chilledDamageBonus = Mathf.Clamp(Effect("ice_shard"), 0f, 0.25f);
            runBall.frostRadius = Mathf.Clamp(Effect("frost_field") + (Level("absolute_zero") > 0 ? 0.55f : 0f), 0f, 2f);
            runBall.blastDamageScale = Mathf.Clamp(Effect("ice_burst"), 0f, 0.5f);
            runBall.blastRadius = runBall.blastDamageScale > 0f ? 1.2f : 0f;
            runBall.arcDamageScale = Mathf.Clamp(Effect("electric"), 0f, 0.4f);
            runBall.arcTargets = runBall.arcDamageScale > 0f ?
                Mathf.Clamp(1 + Mathf.RoundToInt(Effect("conductivity")), 1, 4) : 0;
            runBall.pullStrength = Level("magnet") == 0 ? 0f : 1.7f + Effect("vortex") * 1.9f;
            runBall.pullRadius = runBall.pullStrength > 0f ? 1.3f + Effect("vortex") * 0.7f : 0f;
            runBall.specialVisuals = visuals;
            thrower.ApplySettings();
        }

        void ApplyRepairCharge(Health receiver)
        {
            if (receiver != null && repairCharges.Count > 0 && receiver.TryHeal(repairCharges.Peek()))
                repairCharges.Dequeue();
        }

        float Effect(string id) => definitions.TryGetValue(id, out var node) ? node.Amount * Level(id) : 0f;
    }
}

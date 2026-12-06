using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtAnimation;
using WinterCourtCombat;

namespace WinterCourtRun
{
    [DisallowMultipleComponent]
    public sealed class RunEconomy : MonoBehaviour
    {
        const float ChestWarning = 0.22f;
        const int ScanDirections = 8;

        enum ChestState { Falling, Ready, Opening }

        sealed class Chest
        {
            public ChestState State;
            public Vector2 Ground;
            public GameObject View;
            public SpriteRenderer Shadow;
            public RunEconomySettings.ChestStyle Style;
            public int Rarity;
            public bool IsTutorial;
            public float Age;
            public float OpeningDuration;
            public CapsuleCollider2D Footprint;
            public Vector3 RestScale;
        }

        [SerializeField] RunEconomySettings settings;

        WorldCoinFeedback coinFeedback;
        readonly List<Chest> chests = new List<Chest>();
        readonly List<Vector2> openedSites = new List<Vector2>();
        readonly HashSet<EnemyBrain> rewardedEnemies = new HashSet<EnemyBrain>();
        readonly HashSet<int> rewardedWaves = new HashSet<int>();
        readonly List<Vector2> placementRoute = new List<Vector2>();
        GameObject worldRoot;
        OrbiWalker player;
        Health playerHealth;
        DirectionalActor playerArtwork;
        EnemyNavigation navigation;
        Sprite shadowSprite;
        bool tutorialChestSpawned;

        public int Currency { get; private set; }
        public int OpenedChests { get; private set; }
        public int CollectedCurrency { get; private set; }
        public int RewardSerial { get; private set; }
        public int LastRewardCurrency { get; private set; }
        public int LastRewardRarity { get; private set; } = -1;
        public bool LastRewardGrantedUpgrade { get; private set; }
        public int NearbyChestRarity => FindInteractableChest(player)?.Rarity ?? -1;
        public string InteractionKey => NearbyChestRarity >= 0 ? "open_chest" : string.Empty;
        public event Action<string> Reward;

        RunUpgrades Upgrades => RunSession.Instance?.Upgrades;

        void Awake()
        {
            if (settings == null) settings = Resources.Load<RunEconomySettings>("WinterCourtEconomy");
            if (settings == null) Debug.LogError("WinterCourt run economy is missing its settings asset.", this);
        }

        public void ResetRun()
        {
            LeaveArena();
            Currency = 0;
            OpenedChests = 0;
            CollectedCurrency = 0;
            RewardSerial = 0;
            LastRewardCurrency = 0;
            LastRewardRarity = -1;
            LastRewardGrantedUpgrade = false;
            tutorialChestSpawned = false;
            rewardedWaves.Clear();
        }

        public void EnterArena(OrbiWalker nextPlayer)
        {
            LeaveArena();
            if (settings == null || nextPlayer == null) return;

            player = nextPlayer;
            player.TryGetComponent(out playerHealth);
            playerArtwork = player.GetComponentInChildren<DirectionalActor>();
            navigation = EnemyNavigation.For(player.gameObject.scene);
            worldRoot = new GameObject("WinterCourt world loot");
            SceneManager.MoveGameObjectToScene(worldRoot, player.gameObject.scene);
            coinFeedback = worldRoot.AddComponent<WorldCoinFeedback>();
        }

        public void LeaveArena()
        {
            if (worldRoot != null)
            {
                worldRoot.SetActive(false);
                Destroy(worldRoot);
            }
            worldRoot = null;
            player = null;
            playerHealth = null;
            playerArtwork = null;
            navigation = null;
            coinFeedback = null;
            chests.Clear();
            openedSites.Clear();
            rewardedEnemies.Clear();
        }

        void OnDestroy()
        {
            LeaveArena();
            if (shadowSprite == null) return;
            Destroy(shadowSprite.texture);
            Destroy(shadowSprite);
        }

        public bool TrySpend(int cost)
        {
            if (cost < 0 || cost > Currency) return false;
            Currency -= cost;
            return true;
        }

        public void Give(int amount)
        {
            if (amount > 0) Currency = AddBounded(Currency, amount);
        }

        public void ShowCriticalDamage(Vector2 worldPosition, int damage)
        {
            if (damage > 0 && coinFeedback != null) coinFeedback.Show(worldPosition, damage, critical: true);
        }

        public void EnemyReward(EnemyBrain enemy, bool isTutorial = false)
        {
            if (worldRoot == null || enemy == null || enemy.gameObject.scene != worldRoot.scene) return;
            int baseAmount = enemy switch
            {
                InfantryBrain => settings.infantryCurrency,
                GuardBrain => settings.guardCurrency,
                ShooterBrain => settings.shooterCurrency,
                SnowmanBrain => settings.snowmanCurrency,
                _ => 0
            };
            if (baseAmount <= 0 || !rewardedEnemies.Add(enemy)) return;
            Vector2 target = enemy.transform.position;
            int amount = Mathf.Max(1, Mathf.RoundToInt(baseAmount * (Upgrades?.CurrencyMultiplier ?? 1f)));
            Give(amount);
            CollectedCurrency = AddBounded(CollectedCurrency, amount);
            coinFeedback.Show(target, amount);
            Signal("currency_pickup", "currency.pickup", target);

            if (isTutorial) return;
            float luck = Mathf.Clamp01(Upgrades?.Luck ?? 0f);
            if (UnityEngine.Random.value >= Mathf.Clamp01(settings.enemyChestChance + luck * 0.15f)) return;
            float roll = UnityEngine.Random.value;
            float legendaryChance = Mathf.Clamp01(settings.legendaryChestChance + luck * 0.18f);
            float rareChance = Mathf.Clamp01(settings.rareChestChance + luck * 0.40f);
            int rarity = roll < legendaryChance ? 2 : roll < legendaryChance + rareChance ? 1 : 0;
            SpawnChest(target, rarity, isTutorial: false);
        }

        public bool SpawnTutorialChest(Vector2 nearPlayer)
        {
            if (tutorialChestSpawned) return true;
            tutorialChestSpawned = SpawnChest(nearPlayer + Vector2.up * 1.25f, 0, isTutorial: true);
            return tutorialChestSpawned;
        }

        public void WaveReward(int wave, Vector2 nearPlayer)
        {
            if (wave <= 0 || rewardedWaves.Contains(wave)) return;
            int rarity = wave >= 4 ? 2 : wave >= 2 ? 1 : 0;
            if (SpawnChest(nearPlayer + Vector2.up * 1.35f, rarity, isTutorial: false))
                rewardedWaves.Add(wave);
        }

        public bool TryInteract(OrbiWalker actor)
        {
            if (RunSession.Instance != null && RunSession.Instance.GameplayBlocked) return false;
            Chest chest = FindInteractableChest(actor);
            if (chest == null) return false;

            if (chest.Footprint != null) chest.Footprint.enabled = false;
            navigation.Invalidate(true);
            chest.State = ChestState.Opening;
            chest.Age = 0f;
            chest.View.SetActive(false);
            Destroy(chest.View);
            GameObject art = chest.Style.opening != null ? chest.Style.opening : chest.Style.opened;
            chest.View = SpawnArt(art, chest.Ground, settings.chestWorldSize, 0, out _);
            Animator animator = chest.View != null ? chest.View.GetComponentInChildren<Animator>() : null;
            chest.OpeningDuration = 0.67f;
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
                if (clips.Length > 0) chest.OpeningDuration = Mathf.Clamp(clips[0].length, 0.18f, 3f);
            }
            switch (chest.Rarity)
            {
                case 2: Signal("chest_legendary_open", "chest.open.legendary", chest.Ground); break;
                case 1: Signal("chest_rare_open", "chest.open.rare", chest.Ground); break;
                default: Signal("chest_common_open", "chest.open.common", chest.Ground); break;
            }
            return true;
        }

        public bool TryGetNearestLandedChestPosition(Vector2 origin, out Vector2 position)
        {
            Chest chest = FindNearestReadyChest(origin);
            position = chest?.Ground ?? default;
            return chest != null;
        }

        Chest FindInteractableChest(OrbiWalker actor)
        {
            if (player == null || actor != player || (playerHealth != null && playerHealth.IsDead)) return null;
            return FindNearestReadyChest(actor.transform.position, settings.interactReach, requireSight: true);
        }

        Chest FindNearestReadyChest(Vector2 origin, float reach = float.PositiveInfinity, bool requireSight = false)
        {
            float nearestDistance = reach * reach;
            Chest nearest = null;
            foreach (Chest chest in chests)
            {
                if (chest.State != ChestState.Ready || chest.View == null) continue;
                float distance = (chest.Ground - origin).sqrMagnitude;
                Vector2 edge = chest.Footprint != null ? chest.Footprint.ClosestPoint(origin) : chest.Ground;
                if (distance > nearestDistance || (requireSight && !navigation.ClearSight(origin, Vector2.MoveTowards(edge, origin, .035f))))
                    continue;
                nearestDistance = distance;
                nearest = chest;
            }
            return nearest;
        }

        bool SpawnChest(Vector2 near, int rarity, bool isTutorial)
        {
            if (worldRoot == null || player == null) return false;
            RunEconomySettings.ChestStyle style = settings.StyleAt(rarity);
            if (style == null || style.closed == null || style.opened == null ||
                !FindPlacement(near, settings.chestClearance, out Vector2 ground))
                return false;

            SpriteRenderer shadow = SpawnShadow(ground, style.shadowTint);
            GameObject view = SpawnArt(style.closed, ground, settings.chestWorldSize, 0, out _);
            view.name = rarity switch
            {
                2 => "Falling legendary chest",
                1 => "Falling rare chest",
                _ => "Falling common chest"
            };
            var baseObject = new GameObject("Chest footprint");
            baseObject.transform.SetParent(worldRoot.transform, false);
            baseObject.transform.position = ground;
            var footprint = baseObject.AddComponent<CapsuleCollider2D>();
            footprint.direction = CapsuleDirection2D.Horizontal;
            footprint.size = new Vector2(settings.chestWorldSize * .58f, settings.chestWorldSize * .25f);
            footprint.enabled = false;
            view.SetActive(false);
            chests.Add(new Chest
            {
                Ground = ground, Shadow = shadow, View = view, RestScale = view.transform.localScale, Footprint = footprint,
                Style = style, Rarity = rarity, IsTutorial = isTutorial
            });
            return true;
        }

        bool FindPlacement(Vector2 desired, float radius, out Vector2 ground)
        {
            ground = default;
            if (player == null || navigation == null) return false;
            Vector2 playerPosition = player.transform.position;
            Vector2 nearPlayer = playerPosition + Vector2.up * 1.2f;
            for (int search = 0; search < 2; search++)
            {
                Vector2 center = search == 0 ? desired : nearPlayer;
                for (int i = 0; i <= ScanDirections * 3; i++)
                {
                    Vector2 candidate = center;
                    if (i > 0)
                    {
                        int ring = (i - 1) / ScanDirections + 1;
                        float angle = ((i - 1) % ScanDirections + ring * 0.5f) * (Mathf.PI * 2f / ScanDirections);
                        candidate += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * ring * 0.48f;
                    }
                    if (!navigation.CanStand(candidate, radius) ||
                        !ChestSiteClear(candidate, playerPosition, radius))
                        continue;

                    float walkingRadius = Mathf.Min(radius, 0.27f);
                    if (!navigation.CanTraverse(playerPosition, candidate, walkingRadius) &&
                        !navigation.FindRoute(playerPosition, candidate, walkingRadius, placementRoute))
                        continue;

                    ground = candidate;
                    return true;
                }
            }
            return false;
        }

        bool ChestSiteClear(Vector2 point, Vector2 playerPosition, float radius)
        {
            float spacing = Mathf.Max(0.65f, radius * 1.65f);
            if ((point - playerPosition).sqrMagnitude < spacing * spacing) return false;
            for (int i = 0; i < chests.Count; i++)
                if ((point - chests[i].Ground).sqrMagnitude < spacing * spacing) return false;
            for (int i = 0; i < openedSites.Count; i++)
                if ((point - openedSites[i]).sqrMagnitude < spacing * spacing) return false;
            return true;
        }

        GameObject SpawnArt(GameObject prefab, Vector2 point, float width, int sortingOffset, out SpriteRenderer renderer)
        {
            renderer = null;
            if (prefab == null) return null;

            GameObject view = Instantiate(prefab, point, Quaternion.identity, worldRoot.transform);
            renderer = view.GetComponentInChildren<SpriteRenderer>();
            if (renderer != null)
            {
                float originalWidth = renderer.bounds.size.x;
                if (originalWidth > 0.01f) view.transform.localScale *= width / originalWidth;
                SetSorting(renderer, point.y, sortingOffset);
            }
            return view;
        }

        void SetSorting(SpriteRenderer renderer, float y, int offset)
        {
            if (renderer == null || playerArtwork == null || playerArtwork.artwork == null) return;
            renderer.spriteSortPoint = SpriteSortPoint.Pivot;
            renderer.sortingLayerID = playerArtwork.artwork.sortingLayerID;
            float order = playerArtwork.sortByY
                ? playerArtwork.sortingBase + (playerArtwork.sortingReferenceY - y) * playerArtwork.sortingUnitsPerUnit
                : playerArtwork.artwork.sortingOrder;
            renderer.sortingOrder = Mathf.RoundToInt(Mathf.Clamp(order + offset, short.MinValue, short.MaxValue));
        }

        SpriteRenderer SpawnShadow(Vector2 ground, Color tint)
        {
            if (shadowSprite == null)
            {
                const int width = 32, height = 14;
                var pixels = new Color32[width * height];
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float px = (x + 0.5f) * (2f / width) - 1f;
                    float py = (y + 0.5f) * (2f / height) - 1f;
                    float ellipse = px * px + py * py;
                    if (ellipse <= 1f)
                        pixels[y * width + x] = new Color32(42, 52, 79,
                            (byte)Mathf.RoundToInt(170f * (1f - ellipse)));
                }
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave, name = "Loot landing shadow"
                };
                texture.SetPixels32(pixels);
                texture.Apply(false);
                shadowSprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 35,
                    0, SpriteMeshType.FullRect);
                shadowSprite.hideFlags = HideFlags.DontSave;
            }

            var shadow = new GameObject("Chest landing area").AddComponent<SpriteRenderer>();
            shadow.transform.SetParent(worldRoot.transform, false);
            shadow.transform.position = ground;
            shadow.sprite = shadowSprite;
            tint = Color.Lerp(new Color(.37f, .46f, .59f), tint, .22f);
            tint.a = .82f;
            shadow.color = tint;
            shadow.sortingOrder = 8;
            return shadow;
        }

        void Update()
        {
            if (worldRoot == null || player == null || (playerHealth != null && playerHealth.IsDead)) return;
            RunSession session = RunSession.Instance;
            if (session != null && (!session.IsRunning || session.GameplayBlocked)) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            for (int i = chests.Count - 1; i >= 0; i--)
                if (AdvanceChest(chests[i], dt)) chests.RemoveAt(i);
        }

        bool AdvanceChest(Chest chest, float dt)
        {
            if (chest.State == ChestState.Ready)
            {
                if (chest.Age < .18f)
                {
                    chest.Age = Mathf.Min(.18f, chest.Age + dt);
                    float squash = Mathf.Sin(chest.Age / .18f * Mathf.PI) * .13f;
                    chest.View.transform.localScale = Vector3.Scale(chest.RestScale, new Vector3(1 + squash, 1 - squash, 1));
                }
                // Wait until Orbi clears the drop before enabling the collider.
                if (!chest.Footprint.enabled && ((Vector2)player.transform.position - chest.Ground).sqrMagnitude > .75f * .75f)
                {
                    chest.Footprint.enabled = true;
                    navigation.Invalidate(true);
                }
                return false;
            }

            chest.Age += dt;
            if (chest.State == ChestState.Falling)
            {
                float t = Mathf.Clamp01(chest.Age / Mathf.Max(0.1f, settings.chestFallDuration));
                chest.Shadow.transform.localScale = Vector3.one * Mathf.Lerp(0.70f, 1.15f, t);
                if (chest.Age >= ChestWarning)
                {
                    float drop = Mathf.InverseLerp(ChestWarning, Mathf.Max(ChestWarning + 0.05f, settings.chestFallDuration), chest.Age);
                    chest.View.transform.position = chest.Ground + Vector2.up * settings.chestFallHeight * (1f - drop * drop);
                    if (!chest.View.activeSelf) chest.View.SetActive(true);
                }
                if (t >= 1f)
                {
                    chest.View.transform.position = chest.Ground;
                    chest.View.SetActive(true);
                    chest.State = ChestState.Ready;
                    chest.Age = 0f;
                    chest.Shadow.transform.localScale = new Vector3(settings.chestWorldSize * .90f, .76f, 1);
                    Signal("chest_drop", "chest.drop", chest.Ground);
                }
                return false;
            }

            if (chest.Age < chest.OpeningDuration) return false;

            if (chest.View != null) Destroy(chest.View);
            SpawnArt(chest.Style.opened, chest.Ground, settings.chestWorldSize, 0, out _);
            GameObject effect = SpawnArt(settings.openingEffect, chest.Ground, 1.55f, 3, out _);
            if (effect != null) Destroy(effect, 0.82f);
            if (chest.Footprint != null) Destroy(chest.Footprint.gameObject);
            openedSites.Add(chest.Ground);

            int amount = Mathf.Max(0, chest.IsTutorial ? settings.tutorialChestCurrency : chest.Style.currency);
            Give(amount);
            OpenedChests = AddBounded(OpenedChests, 1);
            LastRewardRarity = chest.Rarity;
            LastRewardCurrency = amount;
            LastRewardGrantedUpgrade = !chest.IsTutorial &&
                UnityEngine.Random.value < Mathf.Clamp01(chest.Style.upgradeChance) &&
                (Upgrades?.TryAward(chest.Rarity) ?? false);
            RewardSerial = AddBounded(RewardSerial, 1);
            if (LastRewardGrantedUpgrade) Signal("upgrade_received", "upgrade.reward", chest.Ground);
            else Signal("item_pickup", "loot.received", chest.Ground);
            return true;
        }

        void Signal(string eventKey, string audioKey, Vector2 point)
        {
            RunFeedback.Play(audioKey, point);
            Reward?.Invoke(eventKey);
        }

        static int AddBounded(int current, int amount) => amount > int.MaxValue - current
            ? int.MaxValue
            : current + amount;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtCombat;
using Object = UnityEngine.Object;

namespace WinterCourtRun.Editor
{
    public static partial class Stage67Qa
    {
        static IEnumerable<object> VerifyStage9KingMoves()
        {
            foreach (string name in new[] { "Horse", "Goat", "Baursaks", "Tea", "Dombra", "Yurt", "Beshbarmak", "Ornament", "Bubble" })
            {
                Sprite sprite = Resources.Load<Sprite>("EnemyThoughts/" + name);
                int side = name == "Bubble" ? 64 : 48;
                Require(sprite != null && sprite.rect.size == Vector2.one * side && sprite.texture.filterMode == FilterMode.Point,
                    $"The cultural sprite {name} does not import as a {side}px point-filtered sprite.");
            }
            report.passed.Add("All eight cultural thought icons and their cloud import as point-filtered Unity sprites.");

            Require(!SceneManager.GetSceneByName(RunSession.BossScene).isLoaded, "An existing boss scene would collide with the move fixture.");
            AsyncOperation load = SceneManager.LoadSceneAsync(RunSession.BossScene, LoadSceneMode.Additive);
            Require(load != null, "Could not load the production FrozenMine scene for move verification.");
            while (!load.isDone) yield return null;
            Scene mine = SceneManager.GetSceneByName(RunSession.BossScene);
            try
            {
                KingBrain king = Object.FindObjectsByType<KingBrain>().FirstOrDefault(actor => actor.gameObject.scene == mine);
                OrbiWalker player = Object.FindObjectsByType<OrbiWalker>().FirstOrDefault(actor => actor.gameObject.scene == mine);
                Require(king != null && player != null, "FrozenMine does not have a live King and Orbi for the move fixture.");
                player.KeyboardMouseInput = false;
                Place(player, king.Position + Vector2.down * 3f);
                foreach (object frame in Until(() => king.TargetHealth != null, "The live King could not bind the player in FrozenMine."))
                    yield return frame;

                // Exercise the real attack handlers without AI scheduling.
                KingAttacks attack = king.GetComponent<KingAttacks>();
                Require(attack != null, "The live King's attack component is missing.");
                king.enabled = false;
                attack.Cancel();
                Vector2 home = king.transform.position;
                Rigidbody2D body = king.GetComponent<Rigidbody2D>();
                Health health = player.GetComponent<Health>();
                int rays = 0;
                KingAttack? resolved = null;
                void Fired(SnowballProjectile _) => rays++;
                void Resolved(KingAttack move) => resolved = move;
                attack.ProjectileFired += Fired;
                attack.AttackResolved += Resolved;
                try
                {
                    foreach (KingAttack move in Enum.GetValues(typeof(KingAttack)))
                    {
                        attack.Cancel();
                        rays = 0;
                        resolved = null;
                        body.position = home;
                        king.transform.position = home;
                        float distance = move == KingAttack.Punch ? 1.7f : move == KingAttack.GroundSlam ? 3f : 4.4f;
                        Place(player, king.Position + Vector2.down * distance);
                        health.TryHeal(health.MaxHealth);
                        float beforeHealth = health.CurrentHealth;
                        GameObject wall = null;
                        if (move == KingAttack.Ram)
                        {
                            wall = new GameObject("QA ram barrier");
                            SceneManager.MoveGameObjectToScene(wall, mine);
                            wall.transform.position = king.Position + Vector2.down * 2.8f;
                            wall.AddComponent<BoxCollider2D>().size = new Vector2(3.3f, .3f);
                            Physics2D.SyncTransforms();
                        }

                        attack.BeginWindup(move, Vector2.down, player.transform.position, .55f);
                        Require(attack.HasTelegraph && king.GetComponentsInChildren<LineRenderer>().Any(line => line.enabled),
                            $"{move} did not draw a live pre-contact danger area.");
                        for (float deadline = Time.time + .53f; Time.time < deadline; ) yield return null;
                        Require(Mathf.Approximately(health.CurrentHealth, beforeHealth), $"{move} dealt damage before its contact marker.");
                        string signal = move switch
                        {
                            KingAttack.Punch => "damage",
                            KingAttack.GroundSlam => "ground_slam",
                            KingAttack.RingVolley => "ring_release",
                            KingAttack.Ram => "ram_start",
                            _ => "projectile_spawn"
                        };
                        Require(attack.HandleAnimationSignal(signal), $"{move} did not consume its release signal.");
                        Require(!attack.HandleAnimationSignal(signal), $"{move} accepted a duplicate release signal.");

                        if (move == KingAttack.Ram)
                        {
                            float startY = king.Position.y;
                            foreach (object frame in Until(() => attack.AdvanceRam(), "The King did not finish a wall-bounded ram."))
                                yield return frame;
                            Require(king.Position.y < startY - .2f && king.Position.y > wall.transform.position.y + .15f,
                                "The ram did not travel toward the target or penetrated a solid wall.");
                            Require(Mathf.Approximately(health.CurrentHealth, beforeHealth), "The ram hit through a wall.");
                            Object.Destroy(wall);
                        }
                        else if (move is KingAttack.Punch or KingAttack.GroundSlam or KingAttack.SnowBarrage)
                        {
                            foreach (object frame in Until(() => health.CurrentHealth < beforeHealth,
                                $"{move} did not damage stationary Orbi after its warning.", 3f)) yield return frame;
                        }

                        int expected = move switch
                        {
                            KingAttack.RangedShot => 1,
                            KingAttack.FanVolley => king.BossSettings.fanShots,
                            KingAttack.RingVolley => king.BossSettings.ringShots,
                            _ => 0
                        };
                        Require(resolved == move && rays == expected,
                            $"{move} did not resolve exactly once with the expected {expected} projectile rays.");
                        report.passed.Add($"FrozenMine fixture verified {move} telegraph, production contact handler, and one resolution (projectiles: {rays}).");
                        attack.Cancel();
                        for (float deadline = Time.time + .62f; Time.time < deadline; ) yield return null;
                    }
                }
                finally
                {
                    attack.ProjectileFired -= Fired;
                    attack.AttackResolved -= Resolved;
                    attack.Cancel();
                }
                foreach (object frame in VerifyThoughtPool(mine)) yield return frame;
            }
            finally
            {
                SceneManager.UnloadSceneAsync(mine);
            }
            while (mine.isLoaded) yield return null;
        }

        static IEnumerable<object> VerifyThoughtPool(Scene mine)
        {
            var settings = Resources.Load<RunWaveSettings>("WinterCourtRunWaves");
            Require(settings != null && settings.infantry != null, "The thought fixture is missing the production infantry prefab.");
            for (int i = 0; i < 4; i++)
            {
                GameObject enemy = Object.Instantiate(settings.infantry, new Vector2(-6f + 3.5f * i, -2.2f), Quaternion.identity);
                enemy.SetActive(false);
                SceneManager.MoveGameObjectToScene(enemy, mine);
                enemy.GetComponent<EnemyBrain>().enabled = false;
                enemy.SetActive(true);
            }

            int peak = 0;
            for (float deadline = Time.time + 5.8f; Time.time < deadline; )
            {
                int active = Object.FindObjectsByType<SpriteRenderer>().Count(sprite =>
                    sprite.name == "Thought Icon" && sprite.gameObject.scene == mine && sprite.enabled &&
                    sprite.sprite != null && sprite.color.a > .05f);
                peak = Mathf.Max(peak, active);
                Require(active <= 2, "More than two idle enemy thoughts appeared at once.");
                yield return null;
            }
            Require(peak > 0, "The cultural thought pool never displayed an imported sprite on quiet live enemies.");
            report.passed.Add($"Live infantry showed the cultural thought icons with a peak of {peak} and a cap of two.");
        }
    }
}

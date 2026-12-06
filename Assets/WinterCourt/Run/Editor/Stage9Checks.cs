using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtAnimation;
using WinterCourtCombat;

namespace WinterCourtRun.Editor
{
    public static partial class Stage67Qa
    {
        static IEnumerable<object> VerifyStage9Setup(RunSession session)
        {
            for (int completed = 0; completed <= 1; completed++)
            for (int skip = 0; skip <= 1; skip++)
            {
                if (completed == 0) PlayerPrefs.DeleteKey(TutorialKey);
                else PlayerPrefs.SetInt(TutorialKey, 1);
                if (skip == 1) Press("menu.skip_tutorial");
                Press("menu.play");
                foreach (object frame in ObserveCutscene(session, RunCutscene.Intro, skip: true)) yield return frame;
                Require(skip == 0
                    ? session.Phase == RunPhase.Tutorial && session.Tutorial.Step == 1 && !session.Tutorial.WasSkipped
                    : session.Phase == RunPhase.Waves && session.Tutorial.Step == 0 && session.Tutorial.WasSkipped,
                    $"Menu tutorial choice ignored. Saved={completed}, Skip={skip}.");

                if (completed == 1 && skip == 0)
                    foreach (object frame in VerifyServiceYard(session)) yield return frame;

                session.ReturnToMenu();
                foreach (object frame in Until(() => session.Phase == RunPhase.Menu && SceneManager.GetActiveScene().name == RunSession.MenuScene &&
                    ActiveButton("menu.play") != null,
                    "The gameplay session did not return to its main menu.")) yield return frame;
                yield return null;
            }
            report.passed.Add("MainMenu respects default tutorial and explicit Skip with clean and previously completed saves.");
        }

        static IEnumerable<object> VerifyServiceYard(RunSession session)
        {
            var player = session.Player;
            session.Tutorial.Unbind();
            using var pilot = new Pilot(new Trial());
            pilot.Bind(player);
            Place(player, new Vector2(0, -6.10f));
            float deadline = Time.time + 7f;
            while (player.transform.position.y > -14.3f)
            {
                Require(Time.time < deadline, "Orbi could not walk through the southern doorway.");
                player.SetMovement(Vector2.down);
                yield return null;
            }
            player.SetMovement(Vector2.zero);
            foreach (object frame in Until(() => Camera.main.transform.position.y < -12f,
                "The courtyard camera did not follow Orbi into the southern yard.")) yield return frame;
            Require(GameObject.Find("Southern service yard")?.GetComponent<SpriteRenderer>()?.sprite != null,
                "The southern court is missing its imported artwork.");
            Require(GameObject.Find("Compressor")?.GetComponent<Collider2D>() != null &&
                GameObject.Find("Supply crates")?.GetComponent<Collider2D>() != null, "Map cover did not load solid colliders.");
            if (Capture("08-southern-service-yard.png")) yield return null;
            report.passed.Add("Orbi crossed from the original courtyard into the southern yard. Follow camera and both cover objects loaded.");

            OrbiAnimationDriver driver = player.GetComponentInChildren<OrbiAnimationDriver>();
            foreach (object frame in VerifyStage9Motion(player, driver)) yield return frame;
            foreach (object frame in VerifyStage9Shots(player, driver)) yield return frame;
            foreach (object frame in VerifyStage9SprintExhaustion(player)) yield return frame;
            foreach (object frame in VerifyStage9ThrowCancellation(player, driver)) yield return frame;
            for (int rarity = 0; rarity < 3; rarity++)
            {
                Vector2 start = new Vector2(-6 + 6 * rarity, -19);
                Place(player, start);
                session.Economy.WaveReward(rarity == 2 ? 4 : rarity + 1, start);
                foreach (object frame in Until(() => session.Economy.TryGetNearestLandedChestPosition(start, out _),
                    $"Chest rarity {rarity} did not land.")) yield return frame;
                session.Economy.TryGetNearestLandedChestPosition(start, out Vector2 ground);

                string name = rarity == 0 ? "Falling common chest" : rarity == 1 ? "Falling rare chest" : "Falling legendary chest";
                SpriteRenderer chest = GameObject.Find(name)?.GetComponentInChildren<SpriteRenderer>();
                Require(chest != null, $"Rarity {rarity} missing sprite after landing.");
                Vector2 front = ground + Vector2.down * .91f;
                Vector2 back = ground + Vector2.up * .91f;
                Place(player, front);
                yield return null;
                yield return null;
                Require(driver.actor.artwork.sortingOrder > chest.sortingOrder, $"Orbi is underneath the chest from the front, rarity {rarity}.");
                Place(player, back);
                yield return null;
                yield return null;
                Require(driver.actor.artwork.sortingOrder < chest.sortingOrder, $"Orbi is on top of the chest from the back, rarity {rarity}.");
                float blockedUntil = Time.time + .65f;
                while (Time.time < blockedUntil)
                {
                    player.SetMovement(Vector2.down);
                    yield return null;
                }
                player.SetMovement(Vector2.zero);
                Require(player.transform.position.y > ground.y + .15f, $"Orbi crossed a closed solid chest, rarity {rarity}.");
                if (rarity == 0)
                    foreach (object frame in VerifyStage9ChestDashContact(player, ground)) yield return frame;
                int opened = session.Economy.OpenedChests;
                Require(player.GetComponent<OrbiInteraction>().TryInteract(), $"E did not interact with landed chest rarity {rarity}.");
                foreach (object frame in Until(() => session.Economy.OpenedChests > opened,
                    $"Rarity {rarity} did not pay its opening reward.")) yield return frame;
                driver.CancelAction();
            }
            report.passed.Add("Common, rare and legendary chest tests verified both depth directions, a blocked footprint and the E reward.");
        }

        static IEnumerable<object> VerifyStage9Motion(OrbiWalker player, OrbiAnimationDriver driver)
        {
            Vector2 center = new Vector2(0, -16f);
            foreach (Direction8 direction in Enum.GetValues(typeof(Direction8)))
            {
                Vector2 heading = EnemyBrain.DirectionVector(direction);
                Place(player, center);
                player.SetAim(Vector2.zero);
                player.SetMovement(heading);
                player.SetSprint(true);
                foreach (object frame in Until(() => player.IsSprinting && driver.actor.Facing == direction &&
                    driver.CurrentAction == "Run", $"Sprint drawing did not reach Run_{direction}.")) yield return frame;
                Require(player.Stamina < player.MaxStamina && player.Stamina >= 0, "Sprinting failed to spend bounded stamina.");

                player.SetSprint(false);
                Vector2 beforeDash = player.transform.position;
                Require(player.TryDash(), $"Dash could not start in {direction}.");
                player.SetMovement(Vector2.zero);
                Require(!player.TryDash() && player.DashCooldownRemaining > 0,
                    "Dash accepted an immediate second request.");
                foreach (object frame in Until(() => !player.IsDashing, "Dash never ended.")) yield return frame;
                yield return null;
                Require(Vector2.Dot((Vector2)player.transform.position - beforeDash, heading) >= player.DashDistance * .74f,
                    $"Dash failed to advance in {direction}.");
                foreach (object frame in Until(() => player.DashReady && player.Stamina >= player.MaxStamina - 1f,
                    "Dash did not recover its cooldown and stamina.")) yield return frame;
            }
            report.passed.Add("Real sprint states and dash movement were observed in all eight directions. Energy spend and cooldown recovered.");
        }

        static IEnumerable<object> VerifyStage9Shots(OrbiWalker player, OrbiAnimationDriver driver)
        {
            OrbiSnowballThrower thrower = player.GetComponent<OrbiSnowballThrower>();
            int shotCount = 0;
            float damage = 0;
            float charge = 0;
            bool critical = false;
            void RecordShot(SnowballProjectile shot)
            {
                shotCount++;
                damage = shot.ImpactDamage;
                charge = shot.Charge;
                critical = shot.IsCritical;
            }

            float previousChance = thrower.settings.criticalChance;
            thrower.ProjectileSpawned += RecordShot;
            try
            {
                for (int mode = 0; mode <= 2; mode++)
                {
                    Place(player, new Vector2(-8, -13.4f));
                    thrower.settings.criticalChance = mode == 2 ? 1 : 0;
                    thrower.ApplySettings();
                    player.SetAim(Vector2.right);
                    player.SetMovement(mode == 0 ? Vector2.zero : Vector2.right);
                    player.SetSprint(mode == 2);
                    Require(driver.BeginPrepare(), $"Snowball preparation could not start in mode {mode}.");
                    foreach (object frame in Until(() => driver.Charge01 >= .99f, "Snowball did not charge to maximum while in motion."))
                        yield return frame;

                    if (mode == 2)
                    {
                        if (Capture("11-charged-snowball.png")) yield return null;
                        Require(player.IsSprinting && driver.CurrentAction == "Snowball_Run",
                            "Sprinting with the snowball did not select the new eight-direction asset.");
                        Require(player.TryDash(), "A dash with a charged snowball could not start.");
                        player.SetMovement(Vector2.zero);
                        foreach (object frame in Until(() => !driver.Dashing, "Charged dash failed to finish.")) yield return frame;
                        Require(driver.HasSnowball && driver.SnowballHasRock && driver.Charge01 >= .99f,
                            "A dash lost the prepared snowball, its charge, or its stone attribute.");
                        player.SetMovement(Vector2.right);
                    }

                    Require(driver.RequestThrow(), "Prepared snowball rejected the throw request.");
                    int expected = mode + 1;
                    foreach (object frame in Until(() => shotCount == expected, "Throw did not emit exactly one projectile."))
                        yield return frame;
                    Require(critical == (mode == 2) && charge >= .99f && Mathf.Abs(damage - (mode == 2 ? 60f : 40f)) < .4f,
                        $"Unexpected charged shot {mode}: charge={charge}, damage={damage}, stone={critical}.");
                    player.SetSprint(false);
                    player.SetMovement(Vector2.zero);
                    foreach (object frame in Until(() => driver.CanInteract, "Throw did not return to locomotion."))
                        yield return frame;
                    Require(shotCount == expected, "A throw emitted a second projectile during recovery.");
                }
            }
            finally
            {
                thrower.ProjectileSpawned -= RecordShot;
                thrower.settings.criticalChance = previousChance;
                thrower.ApplySettings();
            }
            report.passed.Add("Actual stationary, walking and sprint preparation reached full charge. Ordinary shots launched at 40 HP and a forced stone shot retained through dash at 60 HP.");
        }

        static void Place(OrbiWalker player, Vector2 point)
        {
            player.SetMovement(Vector2.zero);
            Rigidbody2D body = player.GetComponent<Rigidbody2D>();
            body.position = point;
            player.transform.position = point;
            body.linearVelocity = Vector2.zero;
            Physics2D.SyncTransforms();
        }
    }
}

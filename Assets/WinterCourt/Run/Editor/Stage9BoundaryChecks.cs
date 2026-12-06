using System.Collections.Generic;
using UnityEngine;
using WinterCourtAnimation;
using WinterCourtCombat;

namespace WinterCourtRun.Editor
{
    public static partial class Stage67Qa
    {
        static IEnumerable<object> VerifyStage9SprintExhaustion(OrbiWalker player)
        {
            Vector2 center = new Vector2(0f, -16f);
            Vector2[] route =
            {
                center + new Vector2(-0.9f, 0.9f), center + new Vector2(0.9f, 0.9f),
                center + new Vector2(0.9f, -0.9f), center + new Vector2(-0.9f, -0.9f)
            };
            player.SetSprint(false);
            Place(player, center);
            foreach (object frame in Until(() => player.DashReady && player.Stamina >= player.MaxStamina - 0.01f,
                "Orbi was not ready at the start of the depletion test."))
                yield return frame;

            float started = Time.time;
            float startStamina = player.Stamina;
            float finishBy = started + startStamina / player.SprintCostPerSecond + 1.5f;
            int nextCorner = 0;
            player.SetSprint(true);
            try
            {
                while (player.IsSprinting || player.Stamina >= player.SprintCostPerSecond * Time.fixedDeltaTime)
                {
                    Require(Time.time < finishBy, "Continuous sprint never exhausted stamina in the open yard.");
                    GuideAcrossYard();
                    yield return null;
                }

                float depleted = player.Stamina;
                Require(depleted >= 0f && depleted < 0.5f && Time.time - started >= 4f,
                    $"Sprint stopped away from the energy boundary or exhausted too soon. Stamina={depleted:F2}.");
                Require(!player.DashReady && !player.TryDash() && player.StaminaWarning,
                    "An empty stamina pool accepted Dash or failed to signal the insufficient cost.");

                Rigidbody2D body = player.GetComponent<Rigidbody2D>();
                Vector2 startWalking = body.position;
                float walkingTestEnd = Time.time + Mathf.Min(0.45f, player.StaminaRegenDelay * 0.55f);
                while (Time.time < walkingTestEnd)
                {
                    GuideAcrossYard();
                    Require(!player.IsSprinting && player.Stamina <= depleted + 0.02f,
                        "Sprint flickered on or stamina regenerated before its recovery delay.");
                    yield return null;
                }
                Require(Vector2.Distance(startWalking, body.position) > 0.25f &&
                    body.linearVelocity.magnitude <= player.speed + 0.04f,
                    "Orbi did not continue walking at ordinary speed after depletion.");
                report.passed.Add("Continuous sprint drains stamina to its lower bound, denies dash, keeps walking available and honors the recovery delay.");
            }
            finally
            {
                player.SetSprint(false);
                player.SetMovement(Vector2.zero);
            }

            void GuideAcrossYard()
            {
                Vector2 offset = route[nextCorner] - (Vector2)player.transform.position;
                if (offset.sqrMagnitude < 0.13f * 0.13f)
                {
                    nextCorner = (nextCorner + 1) % route.Length;
                    offset = route[nextCorner] - (Vector2)player.transform.position;
                }
                player.SetMovement(offset);
            }
        }

        static IEnumerable<object> VerifyStage9ChestDashContact(OrbiWalker player, Vector2 ground)
        {
            Vector2 start = ground + Vector2.up * 0.91f;
            Place(player, start);
            foreach (object frame in Until(() => player.DashReady, "Dash did not recover for solid-chest verification."))
                yield return frame;

            player.SetMovement(Vector2.down);
            Require(player.TryDash(), "Solid-chest dash could not start.");
            player.SetMovement(Vector2.zero);
            foreach (object frame in Until(() => !player.IsDashing, "Dash never stopped at the chest.")) yield return frame;
            yield return null;
            float stoppedAt = player.transform.position.y;
            Require(stoppedAt > ground.y + 0.15f && start.y - stoppedAt < player.DashDistance * 0.7f,
                $"Dash crossed a closed chest instead of clipping at its solid footprint. y={stoppedAt:F2}, chest={ground.y:F2}.");
            report.passed.Add("Dash collides with a closed chest and stops on the departure side of its solid footprint.");
        }

        static IEnumerable<object> VerifyStage9ThrowCancellation(OrbiWalker player, OrbiAnimationDriver driver)
        {
            Place(player, new Vector2(0, -16f));
            OrbiSnowballThrower thrower = player.GetComponent<OrbiSnowballThrower>();
            int spawned = 0;
            float lastDamage = 0f;
            float lastCharge = 0f;
            bool lastCritical = false;
            float previousChance = thrower.settings.criticalChance;
            void CountShot(SnowballProjectile shot)
            {
                spawned++;
                lastDamage = shot.ImpactDamage;
                lastCharge = shot.Charge;
                lastCritical = shot.IsCritical;
            }

            foreach (object frame in Until(() => driver.CanInteract && player.DashReady,
                "The action state did not reset for throw cancellation.")) yield return frame;
            thrower.ProjectileSpawned += CountShot;
            try
            {
                thrower.settings.criticalChance = 0f;
                thrower.ApplySettings();
                player.SetAim(Vector2.right);
                Require(driver.BeginPrepare() && driver.RequestThrow(), "An ordinary quick tap did not queue a snowball.");
                foreach (object frame in Until(() => spawned == 1, "The ordinary quick tap did not release a snowball."))
                    yield return frame;
                Require(Mathf.Abs(lastDamage - 20f) < 0.01f && Mathf.Approximately(lastCharge, 0f) && !lastCritical,
                    $"Quick tap incorrectly gained charge or damage. Damage={lastDamage:F2}, charge={lastCharge:F2}.");
                foreach (object frame in Until(() => driver.CanInteract, "The ordinary throw did not recover."))
                    yield return frame;
                report.passed.Add("An immediate ordinary throw request produces one uncharged 20 HP snowball on its release marker.");

                spawned = 0;
                Require(driver.BeginPrepare(), "Preparation for the pre-release cancellation probe did not start.");
                foreach (object frame in Until(() => driver.HasSnowball, "The pre-release cancellation probe never held a snowball."))
                    yield return frame;
                Require(driver.RequestThrow() && spawned == 0, "The throw emitted a projectile before its release marker.");
                driver.CancelAction();
                float settledBy = Time.time + 1.1f;
                while (Time.time < settledBy) yield return null;
                Require(spawned == 0 && driver.CanInteract,
                    "Cancelling a throw before the release marker leaked a projectile or left controls locked.");

                Require(driver.BeginPrepare(), "Preparation for the interrupted throw probe did not start.");
                foreach (object frame in Until(() => driver.Charge01 >= 0.6f, "The interrupted throw probe never charged."))
                    yield return frame;
                float charge = driver.Charge01;
                Require(driver.RequestThrow() && spawned == 0 && player.TryDash(),
                    "Dash could not interrupt the unreleased throw.");
                player.SetMovement(Vector2.zero);
                foreach (object frame in Until(() => !player.IsDashing, "The interruption dash never ended."))
                    yield return frame;
                Require(spawned == 0 && driver.HasSnowball && driver.Charge01 >= charge - 0.02f,
                    "Dash released or discarded the in-hand snowball before its marker.");
                Require(driver.RequestThrow(), "The retained snowball could not be thrown again.");
                foreach (object frame in Until(() => spawned == 1, "The retained snowball did not reach its release marker."))
                    yield return frame;

                driver.CancelAction();
                settledBy = Time.time + 1.1f;
                while (Time.time < settledBy) yield return null;
                Require(spawned == 1 && driver.CanInteract,
                    "Cancelling after release duplicated the projectile or prevented locomotion.");
                report.passed.Add("Cancellation before release emits nothing. Dash retains an interrupted charged snowball. A released snowball is emitted exactly once.");
            }
            finally
            {
                thrower.ProjectileSpawned -= CountShot;
                thrower.settings.criticalChance = previousChance;
                thrower.ApplySettings();
                player.SetMovement(Vector2.zero);
            }
        }
    }
}

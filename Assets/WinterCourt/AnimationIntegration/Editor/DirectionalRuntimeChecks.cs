using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WinterCourtAnimation
{
    public static class DirectionalRuntimeChecks
    {
        [MenuItem("WinterCourt/Animation/Verify direction sectors")]
        public static void VerifyDirections()
        {
            var directions = (Direction8[])Enum.GetValues(typeof(Direction8));
            foreach (var facing in directions)
            {
                Vector2 vector = Heading((int)facing * 45);
                foreach (var previous in directions)
                {
                    Expect(facing, DirectionalActor.SelectDirection(vector, previous), "unit input");
                    Expect(facing, DirectionalActor.SelectDirection(vector * 100, previous), "scaled input");
                    Expect(previous, DirectionalActor.SelectDirection(Vector2.zero, previous), "idle input");
                }
            }

            Expect(Direction8.N, DirectionalActor.SelectDirection(Heading(24), Direction8.N), "northern hysteresis");
            Expect(Direction8.NE, DirectionalActor.SelectDirection(Heading(28), Direction8.N), "northern boundary crossing");
            Expect(Direction8.NE, DirectionalActor.SelectDirection(Heading(21), Direction8.NE), "diagonal hysteresis");
            Expect(Direction8.N, DirectionalActor.SelectDirection(Heading(17), Direction8.NE), "diagonal boundary crossing");
            Expect(Direction8.N, DirectionalActor.SelectDirection(Heading(336), Direction8.N), "hysteresis across zero");
            Expect(Direction8.NW, DirectionalActor.SelectDirection(Heading(332), Direction8.N), "boundary across zero");
            Debug.Log("[WinterCourt] Verified all eight directions, last heading at rest and boundary hysteresis.");
        }

        [MenuItem("WinterCourt/Animation/Verify playing Orbi")]
        public static void VerifyPlayingActor()
        {
            Scene scene = SceneManager.GetActiveScene();
            Require(Application.isPlaying && scene.name == "AnimationTest",
                "Open AnimationTest and enter Play Mode before checking the playing actor.");

            var source = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<DirectionalActor>(true))
                .Single(actor => actor.character == "Orbi");
            var clone = UnityEngine.Object.Instantiate(source.gameObject);
            try
            {
                clone.SetActive(true);
                var actor = clone.GetComponent<DirectionalActor>();
                var driver = clone.GetComponent<OrbiAnimationDriver>();
                if (driver != null) driver.enabled = false;

                var animator = actor.animator;
                animator.enabled = true;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                actor.SetPlaybackSpeed(1);
                animator.Rebind();
                animator.Update(0);

                Require(actor.RestartAction("Idle"), "Could not play Orbi idle.");
                var poses = new HashSet<Sprite>();
                foreach (Direction8 direction in Enum.GetValues(typeof(Direction8)))
                {
                    Require(actor.SetDirection(direction), $"Missing Orbi idle direction {direction}.");
                    actor.Seek(0);
                    Require(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle_" + direction),
                        $"Animator did not enter Orbi idle state {direction}.");
                    Require(actor.artwork.sprite != null && poses.Add(actor.artwork.sprite) && !actor.artwork.flipX,
                        $"Missing, duplicated or mirrored Orbi idle sprite at {direction}.");
                }

                Require(actor.SetDirection(Direction8.E) && actor.RestartAction("Walk"), "Could not play Orbi walk east.");
                actor.Seek(0.37f);
                int sequence = actor.Sequence;
                Require(actor.SetDirection(Direction8.NW), "Could not switch Orbi walk to northwest.");
                animator.Update(0);
                var state = animator.GetCurrentAnimatorStateInfo(0);
                Require(state.IsName("Base Layer.Walk_NW") && Mathf.Abs(state.normalizedTime - 0.37f) < 0.02f &&
                    sequence == actor.Sequence, "Switching Orbi walk direction changed the step phase or action sequence.");

                Require(actor.SetDirection(Direction8.S) && actor.RestartAction("Snowball_Throw"),
                    "Could not play a south-facing Orbi throw.");
                animator.Update(0);
                var clip = animator.GetCurrentAnimatorClipInfo(0).Single().clip;
                var release = clip.events.Single(signal => signal.stringParameter == "projectile_spawn");
                int releases = 0;
                actor.AnimationSignal += signal => { if (signal == "projectile_spawn") releases++; };
                animator.fireEvents = true;
                animator.Update(release.time + 0.5f / clip.frameRate);
                Require(releases == 1, "Orbi's imported throw event did not reach the live actor exactly once.");
                Require(actor.SetDirection(Direction8.NE), "Could not switch the active throw direction.");
                actor.OnAnimationSignal("release_snowball");
                Require(releases == 1, "A second projectile event was delivered for the same throw.");
                Require(actor.RestartAction("Snowball_Throw"), "Could not start a new throw sequence.");
                actor.OnAnimationSignal("projectile_spawn");
                Require(releases == 2, "A new throw could not deliver its own projectile event.");

                Debug.Log("[WinterCourt] Play Mode verified all eight Orbi sprites, step phase retention and throw event delivery.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clone);
            }
        }

        static Vector2 Heading(float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
        }

        static void Expect(Direction8 expected, Direction8 actual, string condition)
        {
            Require(actual == expected, $"Expected {expected} for {condition}, got {actual}.");
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}

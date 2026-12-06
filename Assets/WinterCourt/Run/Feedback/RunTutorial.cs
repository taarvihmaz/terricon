using UnityEngine;
using WinterCourtAnimation;

namespace WinterCourtRun
{
    [DisallowMultipleComponent]
    public sealed class RunTutorial : MonoBehaviour
    {
        public const int TotalSteps = 7;
        const float MovementDistance = 0.55f;

        OrbiWalker player;
        OrbiAnimationDriver driver;
        Vector2 entryPosition;
        const float PracticeCharge = .30f;
        int activeStep = TotalSteps + 1;

        public int Step => IsComplete ? 0 : activeStep;
        public bool IsComplete => activeStep > TotalSteps;
        public bool WasSkipped { get; private set; }
        public string ObjectiveKey => activeStep switch
        {
            1 => "stage9.tutorial.move",
            2 => "stage9.tutorial.sprint",
            3 => "stage9.tutorial.dash",
            4 => "stage9.tutorial.charge",
            5 => "stage9.tutorial.throw",
            6 => "stage9.tutorial.chest",
            7 => "stage9.tutorial.buy",
            _ => string.Empty
        };

        public string Objective => RunText.Get(ObjectiveKey);

        public void ResetRun(bool skip)
        {
            Unbind();
            activeStep = skip ? TotalSteps + 1 : 1;
            WasSkipped = skip;
        }

        public void Bind(OrbiWalker nextPlayer)
        {
            Unbind();
            player = nextPlayer;
            if (player == null) return;
            entryPosition = player.transform.position;
            driver = player.GetComponentInChildren<OrbiAnimationDriver>();
            if (driver != null) driver.ProjectileReleased += RecordRelease;
        }

        public void Unbind()
        {
            if (driver != null) driver.ProjectileReleased -= RecordRelease;
            player = null;
            driver = null;
        }

        public void Skip()
        {
            if (IsComplete) return;
            WasSkipped = true;
            activeStep = TotalSteps + 1;
        }

        void RecordRelease(Vector2 aim)
        {
            if (activeStep == 4 && driver.ReleasedCharge >= PracticeCharge)
                activeStep = 5;
        }

        void Update()
        {
            RunSession session = RunSession.Instance;
            if (IsComplete || player == null || session == null || !session.IsRunning) return;

            // Purchases may take place while the world is paused in the workshop.
            bool reached = activeStep switch
            {
                1 => ((Vector2)player.transform.position - entryPosition).sqrMagnitude >= MovementDistance * MovementDistance,
                2 => player.IsSprinting,
                3 => player.IsDashing,
                4 => driver != null && driver.Charge01 >= PracticeCharge,
                5 => session.Kills > 0 && session.Economy.CollectedCurrency > 0,
                6 => session.Economy.OpenedChests > 0,
                7 => session.Upgrades.PurchasedCount > 0,
                _ => false
            };
            if (reached) activeStep++;
        }

        void OnDestroy() => Unbind();
    }
}

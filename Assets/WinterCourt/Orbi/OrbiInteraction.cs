using System.Collections.Generic;
using UnityEngine;
using WinterCourtAnimation;
using WinterCourtCombat;
using WinterCourtRun;

[DisallowMultipleComponent]
public sealed class OrbiInteraction : MonoBehaviour
{
    [SerializeField, Min(0f)] float reach = 0.75f;

    readonly List<Collider2D> nearby = new List<Collider2D>(8);
    OrbiAnimationDriver driver;
    OrbiWalker walker;
    Health health;

    void Awake()
    {
        driver = GetComponentInChildren<OrbiAnimationDriver>();
        walker = GetComponent<OrbiWalker>();
        health = GetComponent<Health>();
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.E))
            TryInteract();
    }

    public bool TryInteract()
    {
        RunSession session = RunSession.Instance;
        if (driver == null || (health != null && health.IsDead) ||
            (session != null && session.GameplayBlocked))
            return false;
        bool canInteractWhileHolding = session != null && session.IsRunning &&
            driver.HasSnowball && driver.CanReleasePreparedSnowball;
        if (!driver.CanInteract && !canInteractWhileHolding)
            return false;
        if (session != null && session.Economy != null && session.Economy.TryInteract(walker))
        {
            driver.Perform("Interact");
            return true;
        }

        Vector2 origin = transform.position;
        OrbiMapExit closest = null;
        float closestDistance = reach * reach;
        var filter = new ContactFilter2D { useTriggers = true };
        Physics2D.OverlapCircle(origin, reach, filter, nearby);
        foreach (Collider2D candidate in nearby)
        {
            if (!candidate.TryGetComponent(out OrbiMapExit exit) || !exit.isActiveAndEnabled)
                continue;

            float distance = (candidate.ClosestPoint(origin) - origin).sqrMagnitude;
            if (distance > closestDistance)
                continue;

            closest = exit;
            closestDistance = distance;
        }

        return closest != null && closest.TryInteract() && driver.Perform("Interact");
    }
}

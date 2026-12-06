using UnityEngine;
using WinterCourtRun;

[DisallowMultipleComponent, RequireComponent(typeof(Collider2D))]
public sealed class OrbiMapExit : MonoBehaviour
{
    public bool TryInteract()
    {
        if (RunSession.Instance != null)
            return name == "nextlevel" && RunSession.Instance.TryGate();

        var tour = FindAnyObjectByType<WinterMapTour>();
        return tour != null && tour.gameObject.scene == gameObject.scene && tour.TryAdvance();
    }
}

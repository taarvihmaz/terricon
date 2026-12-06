using UnityEngine;

[RequireComponent(typeof(SpriteRenderer))]
public class OrbiLighting : MonoBehaviour
{
    SpriteRenderer artwork;
    ArchiveLamp[] lamps;

    void Awake()
    {
        artwork = GetComponent<SpriteRenderer>();
        lamps = FindObjectsByType<ArchiveLamp>();
    }

    void LateUpdate()
    {
        Color tint = new Color(0.83f, 0.88f, 0.98f);
        Vector2 chest = (Vector2)transform.position + Vector2.up * 0.8f;

        foreach (ArchiveLamp lamp in lamps)
        {
            if (lamp == null || lamp.gameObject.scene != gameObject.scene) continue;

            float distance = Vector2.Distance(chest, lamp.transform.position);
            if (distance >= 3.5f) continue;

            Color lightColor = lamp.LightColor;
            float strength = 1f - distance / 3.5f;
            float glow = strength * strength * (0.3f + lightColor.a);
            tint.r += lightColor.r * glow * 0.55f;
            tint.g += lightColor.g * glow * 0.38f;
            tint.b += lightColor.b * glow * 0.28f;
        }

        artwork.color = new Color(Mathf.Min(tint.r, 1f), Mathf.Min(tint.g, 1f), Mathf.Min(tint.b, 1f));
    }
}

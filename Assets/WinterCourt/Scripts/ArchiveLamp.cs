using UnityEngine;

[RequireComponent(typeof(SpriteRenderer))]
public sealed class ArchiveLamp : MonoBehaviour
{
    [Range(0f, 1f)] public float baseAlpha = 0.40f;
    [Range(0f, 1f)] public float amplitude = 0.08f;
    public float phase;

    private SpriteRenderer lamp;

    public Color LightColor => lamp.color;

    private void Awake()
    {
        lamp = GetComponent<SpriteRenderer>();
    }

    private void Update()
    {
        float t = Time.time;
        float drift = 2f * Mathf.PerlinNoise(1.81f + phase, 0.75f * t) - 1f;
        float pulse = Mathf.Sin(2.3f * t + phase);
        Color color = lamp.color;
        color.a = Mathf.Clamp01(baseAlpha + amplitude * (0.7f * drift + 0.3f * pulse));
        lamp.color = color;
    }
}

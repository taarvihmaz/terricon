using UnityEngine;

[RequireComponent(typeof(Camera)), DefaultExecutionOrder(100)]
public sealed class CourtCamera : MonoBehaviour
{
    public float halfHeight = 8.93023f;
    public float halfWidth = 16f;

    [SerializeField] bool followOrbi;
    [SerializeField] Rect mapBounds = Rect.MinMaxRect(-16, -26.94f, 16, 8.93f);
    [SerializeField, Min(.01f)] float followTime = .15f;
    [SerializeField] Vector2 deadZone = new Vector2(.60f, .45f);
    [SerializeField, Min(1)] float artworkPixelsPerUnit = 43;

    Camera view;
    Transform target;
    Vector2 followPosition;
    Vector2 velocity;

    public bool Cinematic { get; set; }

    void Awake() => view = GetComponent<Camera>();

    void Start()
    {
        if (!followOrbi) return;
        var player = FindAnyObjectByType<OrbiWalker>();
        target = player != null ? player.transform : null;
        ResetFollow();
    }

    public void ResetFollow()
    {
        followPosition = transform.position;
        velocity = Vector2.zero;
    }

    void LateUpdate()
    {
        if (target == null || Cinematic || Time.deltaTime <= 0f) return;

        Vector2 offset = (Vector2)target.position + Vector2.up * .8f - followPosition;
        Vector2 outside = new Vector2(Outside(offset.x, deadZone.x), Outside(offset.y, deadZone.y));
        Vector2 desired = ClampInside(followPosition + outside);
        followPosition = Vector2.SmoothDamp(followPosition, desired, ref velocity, followTime);
        Vector2 snapped = ClampInside(new Vector2(Mathf.Round(followPosition.x * artworkPixelsPerUnit),
            Mathf.Round(followPosition.y * artworkPixelsPerUnit)) / artworkPixelsPerUnit);
        transform.position = new Vector3(snapped.x, snapped.y, transform.position.z);
    }

    static float Outside(float distance, float radius) => Mathf.Sign(distance) * Mathf.Max(0, Mathf.Abs(distance) - radius);

    Vector2 ClampInside(Vector2 point) => new Vector2(
        halfWidth * 2 < mapBounds.width ? Mathf.Clamp(point.x, mapBounds.xMin + halfWidth, mapBounds.xMax - halfWidth) : mapBounds.center.x,
        halfHeight * 2 < mapBounds.height ? Mathf.Clamp(point.y, mapBounds.yMin + halfHeight, mapBounds.yMax - halfHeight) : mapBounds.center.y);

    void OnPreCull()
    {
        var targetTexture = view.targetTexture;
        float aspect = targetTexture ? (float)targetTexture.width / targetTexture.height : (float)Screen.width / Mathf.Max(1, Screen.height);
        float pictureAspect = halfWidth / halfHeight;
        float width = Mathf.Min(1f, pictureAspect / aspect);
        float height = Mathf.Min(1f, aspect / pictureAspect);
        view.rect = new Rect((1f - width) * .5f, (1f - height) * .5f, width, height);
        view.orthographicSize = halfHeight;
    }
}

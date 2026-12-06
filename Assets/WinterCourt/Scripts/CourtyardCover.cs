using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(SpriteRenderer))]
sealed class CourtyardCover : MonoBehaviour
{
    // Separate the cover silhouettes to sort them by ground contact.
    // Coordinates are source artwork pixels measured from the top left.
    static readonly Vector2[] Compressor =
    {
        new(493, 474), new(493, 411), new(504, 391), new(525, 377), new(586, 376),
        new(615, 393), new(621, 403), new(649, 401), new(662, 415), new(662, 489),
        new(635, 497), new(514, 498), new(493, 486)
    };
    static readonly Vector2[] Crates =
    {
        new(982, 636), new(982, 602), new(1005, 575), new(1031, 575), new(1030, 557),
        new(1057, 535), new(1102, 535), new(1121, 552), new(1120, 611), new(1100, 641)
    };

    readonly List<Sprite> overlays = new List<Sprite>(2);

    void Awake()
    {
        AddCover("Compressor", Compressor, new Vector2(572, 483), new Vector2(145, 38),
            new ushort[] {0,1,12, 1,2,12, 2,3,12, 3,4,12, 4,5,12, 5,6,12, 6,7,8, 6,8,9, 6,9,10, 6,10,12, 10,11,12});
        AddCover("Supply crates", Crates, new Vector2(1050, 625), new Vector2(128, 42),
            new ushort[] {0,1,2, 0,2,3, 0,3,9, 3,4,5, 3,5,6, 3,6,7, 3,7,8, 3,8,9});
    }

    void AddCover(string title, Vector2[] outline, Vector2 foot, Vector2 footprint, ushort[] triangles)
    {
        Sprite ground = GetComponent<SpriteRenderer>().sprite;
        var rect = ground.rect;
        var cover = Sprite.Create(ground.texture, rect, ground.pivot / rect.size, ground.pixelsPerUnit, 0, SpriteMeshType.FullRect);
        cover.name = title;
        var local = new Vector2[outline.Length];
        for (int i = 0; i < local.Length; i++) local[i] = new Vector2(outline[i].x, rect.height - outline[i].y);
        cover.OverrideGeometry(local, triangles);
        overlays.Add(cover);

        var art = new GameObject(title);
        art.transform.SetParent(transform, false);
        var renderer = art.AddComponent<SpriteRenderer>();
        renderer.sprite = cover;
        Vector2 localFoot = ToLocal(ground, foot);
        renderer.sortingOrder = Mathf.RoundToInt(2200 - 64 * transform.TransformPoint(localFoot).y);
        var blocker = art.AddComponent<BoxCollider2D>();
        blocker.offset = localFoot;
        blocker.size = footprint / ground.pixelsPerUnit;
    }

    static Vector2 ToLocal(Sprite ground, Vector2 pixelFromTop) =>
        (new Vector2(pixelFromTop.x, ground.rect.height - pixelFromTop.y) - ground.pivot) / ground.pixelsPerUnit;

    void OnDestroy()
    {
        foreach (Sprite sprite in overlays) Destroy(sprite);
    }
}

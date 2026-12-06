using UnityEngine;

namespace WinterCourtCombat
{
    internal sealed class KingAttackOutline
    {
        const int Segments = 64;
        const int SectorSegments = Segments / 3;
        readonly Vector3[] circlePoints = new Vector3[Segments];
        readonly Vector3[] sectorPoints = new Vector3[SectorSegments + 2];
        readonly Vector3[] lanePoints = new Vector3[4];
        readonly LineRenderer line;
        readonly float z;

        public KingAttackOutline(Transform parent, SpriteRenderer sprite, string name)
        {
            var visual = new GameObject(name);
            visual.layer = parent.gameObject.layer;
            visual.transform.SetParent(parent, false);
            line = visual.AddComponent<LineRenderer>();
            line.enabled = false;
            line.useWorldSpace = true;
            line.loop = true;
            line.alignment = LineAlignment.View;
            line.numCornerVertices = 2;
            z = parent.position.z;
            if (sprite != null) line.sharedMaterial = sprite.sharedMaterial;
            SetSorting(sprite);
        }

        public void SetSorting(SpriteRenderer sprite)
        {
            if (sprite == null) return;
            line.sortingLayerID = sprite.sortingLayerID;
            line.sortingOrder = Mathf.Min(short.MaxValue, sprite.sortingOrder + 1);
        }

        public void Circle(Vector2 center, float radius)
        {
            for (int i = 0; i < Segments; i++)
                circlePoints[i] = PointOnCircle(center, radius, i * (2f * Mathf.PI / Segments));
            SetPoints(circlePoints);
        }

        public void Sector(Vector2 center, Vector2 heading, float radius, float halfAngle)
        {
            float forward = Mathf.Atan2(heading.y, heading.x);
            float extent = halfAngle * Mathf.Deg2Rad;
            sectorPoints[0] = AtGround(center);
            for (int i = 0; i <= SectorSegments; i++)
            {
                float angle = forward - extent + (2f * extent * i / SectorSegments);
                sectorPoints[i + 1] = PointOnCircle(center, radius, angle);
            }
            SetPoints(sectorPoints);
        }

        public void Lane(Vector2 from, Vector2 heading, float distance, float halfWidth)
        {
            Vector2 right = new Vector2(heading.y, -heading.x) * halfWidth;
            Vector2 end = from + heading * distance;
            lanePoints[0] = AtGround(from - right);
            lanePoints[1] = AtGround(from + right);
            lanePoints[2] = AtGround(end + right);
            lanePoints[3] = AtGround(end - right);
            SetPoints(lanePoints);
        }

        public void Show(Color color, float width)
        {
            line.startColor = line.endColor = color;
            line.startWidth = line.endWidth = width;
            line.enabled = true;
        }

        public void Hide()
        {
            if (line != null) line.enabled = false;
        }

        public void Remove()
        {
            if (line == null) return;
            line.enabled = false;
            Object.Destroy(line.gameObject);
        }

        Vector3 AtGround(Vector2 point) => new Vector3(point.x, point.y, z);

        Vector3 PointOnCircle(Vector2 center, float radius, float angle) =>
            new Vector3(center.x + radius * Mathf.Cos(angle), center.y + radius * Mathf.Sin(angle), z);

        void SetPoints(Vector3[] points)
        {
            if (line.positionCount != points.Length) line.positionCount = points.Length;
            line.SetPositions(points);
        }
    }
}

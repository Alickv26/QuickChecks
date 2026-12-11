using UnityEngine;

namespace QuickChecks.Racing
{
    /// <summary>
    /// A solid wall created by the Trail Wall power-up. Spans from the kart's position at
    /// swipe-start to its position at swipe-end (stop). Blocks OTHER karts but NOT the creator
    /// (via Physics2D.IgnoreCollision).
    ///
    /// Geometry: LineRenderer (visual, hot pink, 0.3 width) + EdgeCollider2D (collision, 2 points,
    /// edgeRadius 0.15, isTrigger=false). Karts stop dead on collision (golf-feel).
    ///
    /// Lifetime: managed by RaceSceneController — destroyed when the creator's NEXT turn ends
    /// (one full round of play so opponents get a chance to be blocked).
    /// </summary>
    [RequireComponent(typeof(EdgeCollider2D))]
    public class TrailWall : MonoBehaviour
    {
        /// <summary>The player index of the kart that created this wall.</summary>
        public int CreatorPlayerIndex { get; private set; }

        /// <summary>
        /// Gate that prevents the wall from being destroyed on the same turn it was created.
        /// Set to true when the creator's NEXT turn starts. The wall is destroyed when the
        /// creator's turn ends AND this flag is true.
        /// </summary>
        public bool HasCreatorHadNextTurn { get; set; } = false;

        /// <summary>
        /// Factory: creates a TrailWall GameObject with LineRenderer + EdgeCollider2D.
        /// The creator's collider is excluded from collision so the creator can't trap themselves.
        /// </summary>
        public static TrailWall Create(Vector2 start, Vector2 end, int creatorPlayerIndex,
                                        Transform parent, Collider2D creatorCollider)
        {
            var go = new GameObject($"TrailWall_P{creatorPlayerIndex}_{Time.frameCount}");
            go.transform.SetParent(parent, false);
            go.transform.position = Vector3.zero;  // positions baked into points directly

            var wall = go.AddComponent<TrailWall>();
            wall.Initialize(start, end, creatorPlayerIndex, creatorCollider);
            return wall;
        }

        private void Initialize(Vector2 start, Vector2 end, int creatorPlayerIndex, Collider2D creatorCollider)
        {
            CreatorPlayerIndex = creatorPlayerIndex;

            // --- EdgeCollider2D (collision) ---
            var edge = gameObject.AddComponent<EdgeCollider2D>();
            edge.points = new Vector2[] { start, end };
            edge.edgeRadius = 0.15f;  // half-thickness 0.15 → total 0.3, matches LineRenderer width
            edge.isTrigger = false;   // solid — karts stop dead on collision

            // Exclude the creator's collider so they can't hit their own wall
            if (creatorCollider != null)
            {
                Physics2D.IgnoreCollision(creatorCollider, edge, true);
            }

            // --- LineRenderer (visual) ---
            var lr = gameObject.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, new Vector3(start.x, start.y, 0));
            lr.SetPosition(1, new Vector3(end.x, end.y, 0));
            lr.useWorldSpace = true;
            lr.alignment = LineAlignment.View;
            lr.numCornerVertices = 4;
            lr.numCapVertices = 4;
            lr.startWidth = 0.3f;
            lr.endWidth = 0.3f;
            lr.sortingOrder = 5;  // above track surface (0-4), below kart (10)
            lr.material = new Material(Shader.Find("Sprites/Default"));

            // Hot pink gradient (matches TrailWallPowerUp.effectColor)
            var pink = new Color(1f, 0.42f, 0.79f, 0.9f);
            lr.colorGradient = new Gradient
            {
                mode = GradientMode.Fixed,
                colorKeys = new GradientColorKey[]
                {
                    new GradientColorKey(pink, 0f),
                    new GradientColorKey(pink, 1f)
                },
                alphaKeys = new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.9f, 0f),
                    new GradientAlphaKey(0.9f, 1f)
                }
            };
        }

        /// <summary>Destroys this wall GameObject.</summary>
        public void DestroyWall()
        {
            if (gameObject != null) Destroy(gameObject);
        }
    }
}

using UnityEngine;

namespace QuickChecks.Track
{
    /// <summary>
    /// Defines a single handcrafted track: spline path, width, checkpoints,
    /// power-up spawn points, camera zoom hints, and visual style.
    ///
    /// Created by designers via the Track Builder editor tool (Tools > Track Builder).
    /// </summary>
    [CreateAssetMenu(menuName = "QuickChecks/Track Definition", fileName = "NewTrackDefinition")]
    public class TrackDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string trackId;
        public string displayName;
        public int difficultyStars = 1;
        public Sprite previewImage;

        [Header("Spline Path")]
        [Tooltip("Bezier control points. Layout: [p0, p1, p2, p3, p1, p2, p3, p1, p2, p3, ...] " +
                 "where the first segment uses 4 points (p0, p1, p2, p3) and each subsequent " +
                 "segment uses 3 (p0 is shared with previous segment's p3).")]
        public Vector2[] splinePoints = new Vector2[0];

        [Tooltip("If true, the track is a closed loop (last p3 = first p0). Required for lap racing.")]
        public bool isClosedLoop = true;

        [Tooltip("Track width in world units.")]
        public float trackWidth = 4f;

        [Tooltip("Total number of laps required to finish.")]
        public int lapCount = 1;

        [Header("Freemium Gating (Decision 16 — see DECISIONS.md)")]
        [Tooltip("If true, this track is available in the free demo. If false, requires IAP unlock.")]
        public bool isFree = false;

        [Header("Power-Up Spawns")]
        [Tooltip("Power-up spawn points along the track. Each entry places a PowerUpPickup at the " +
                 "given t-parameter (0-1, position along the spline). The powerUp field on the spawn " +
                 "determines which power-up is granted.")]
        public PowerUpSpawn[] powerUpSpawns = new PowerUpSpawn[0];

        [Header("Starting Power-Ups")]
        [Tooltip("Power-up IDs (e.g. 'boost','shield') the player starts each race with, already in inventory. " +
                 "Counts toward the inventory cap (5). Empty = no starting power-ups (default).")]
        public string[] startingPowerUpIds = new string[0];

        [Header("Obstacles")]
        [Tooltip("Obstacle spawn points. Walls, black holes, and gravel spots placed along the track.")]
        public ObstacleSpawn[] obstacleSpawns = new ObstacleSpawn[0];

        /// <summary>
        /// A power-up spawn point on the track.
        /// </summary>
        [System.Serializable]
        public struct PowerUpSpawn
        {
            [Tooltip("Position along the spline (0-1). 0 = start, 0.5 = halfway, 1 = end.")]
            [Range(0f, 1f)] public float t;

            [Tooltip("Lateral offset from centerline (in world units). Positive = left, negative = right.")]
            public float lateralOffset;

            [Tooltip("The power-up to grant when collected. Assign a PowerUpBase asset (e.g., PowerUp_Boost).")]
            public Racing.PowerUpBase powerUp;

            [Tooltip("If true, this pickup is one-time use (no respawn).")]
            public bool oneTimeUse;

            [Tooltip("If true, the spawn uses 'exactPosition' directly (no spline re-derivation). " +
                     "Used by the Custom Track Builder so items render exactly where the user clicked, " +
                     "not snapped to the spline. When false, position is computed from t + lateralOffset.")]
            public bool useExactPosition;

            [Tooltip("Exact world position for this spawn. Only used when useExactPosition = true. " +
                     "Otherwise the position is derived from the spline at parameter t + lateralOffset along the normal.")]
            public Vector2 exactPosition;
        }

        /// <summary>
        /// An obstacle placed on the track.
        /// </summary>
        [System.Serializable]
        public struct ObstacleSpawn
        {
            public enum ObstacleType { Wall, BlackHole, Gravel }

            [Tooltip("Type of obstacle: Wall (solid, stops kart), BlackHole (teleports kart back), Gravel (high friction trap).")]
            public ObstacleType type;

            [Tooltip("Position along the spline (0-1).")]
            [Range(0f, 1f)] public float t;

            [Tooltip("Lateral offset from centerline (positive = left, negative = right).")]
            public float lateralOffset;

            [Tooltip("Size of the obstacle in world units (width x height). " +
                     "For walls: must be narrower than trackWidth so player can go around. " +
                     "For black holes: radius of the trigger zone. " +
                     "For gravel: size of the gravel patch.")]
            public Vector2 size;

            [Tooltip("For BlackHole: how far back to teleport the kart (world units along the reverse direction).")]
            public float teleportDistance;

            [Tooltip("If true, the spawn uses 'exactPosition' directly (no spline re-derivation). " +
                     "Used by the Custom Track Builder so obstacles render exactly where the user clicked, " +
                     "not snapped to the spline. When false, position is computed from t + lateralOffset.")]
            public bool useExactPosition;

            [Tooltip("Exact world position for this obstacle. Only used when useExactPosition = true. " +
                     "Otherwise the position is derived from the spline at parameter t + lateralOffset along the normal.")]
            public Vector2 exactPosition;
        }

        [Header("Camera")]
        [Tooltip("Default ortho camera size when on this track.")]
        public float defaultZoom = 12f;

        [Tooltip("If true, segments can override the camera zoom (see segmentZoomHints).")]
        public bool useSegmentZoomHints = true;

        [Header("Style")]
        public Color trackColor = new Color(0.106f, 0.165f, 0.165f, 1f);
        public Color borderColor = new Color(0.247f, 0.878f, 0.760f, 1f);
        public Color backgroundColor = new Color(0.055f, 0.078f, 0.078f, 1f);

        [Header("Unlock")]
        [Tooltip("Track index (0-based) — track N is unlocked by completing track N-1 under target time.")]
        public int trackIndex = 0;

        [Tooltip("Time (seconds) required on previous track to unlock this one.")]
        public float unlockTimeOnPreviousTrack = 60f;

        [Header("Swipe Cap (Decision 1 — see DECISIONS.md)")]
        [Tooltip("Max swipes per player before DNF. Set to -1 to use formula: 30 + (difficultyStars * 10).")]
        public int maxSwipeCap = -1;

        [Tooltip("Par = theoretical minimum swipe count to finish. Used for star ratings + leaderboard comparison.")]
        public int parSwipeCount = 20;

        [Header("CPU AI (Decision 3 — see DECISIONS.md)")]
        [Tooltip("Optional: URL to a hand-authored 'optimal line' ghost. Hard CPU follows this with ±3° noise. Leave empty for v1 (uses heuristic).")]
        public string optimalLineGhostUrl = "";

        /// <summary>
        /// Resolves the effective max swipe cap. If designer set -1, falls back to formula.
        /// </summary>
        public int GetMaxSwipeCap()
        {
            return maxSwipeCap > 0 ? maxSwipeCap : 30 + (difficultyStars * 10);
        }

        /// <summary>
        /// Validates that the track is completable. Delegates to TrackValidator.
        /// </summary>
        public bool Validate(out string error)
        {
            return TrackValidator.Validate(this, out error);
        }
    }
}

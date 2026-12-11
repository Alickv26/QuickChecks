using System.Collections.Generic;
using UnityEngine;
using TMPro;

namespace QuickChecks.Track
{
    /// <summary>
    /// Takes a TrackDefinition and builds the runtime track GameObjects:
    ///   - Visual track surface (sliced sprite along the spline)
    ///   - Inner + outer boundary colliders (chain of BoxCollider2Ds)
    ///   - Checkpoints (trigger colliders at regular intervals)
    ///   - Finish line (trigger collider at t=0)
    ///
    /// Usage:
    ///   var builder = gameObject.AddComponent&lt;SplineTrackBuilder&gt;();
    ///   builder.Build(trackDefinition);
    /// </summary>
    public class SplineTrackBuilder : MonoBehaviour
    {
        [Header("Build Settings")]
        [Tooltip("Number of segments to subdivide the spline into when building boundary colliders. " +
                 "Higher = smoother curves but more colliders. 60 is a good default for 8-track games.")]
        [SerializeField] private int boundarySegmentCount = 60;

        [Tooltip("Number of checkpoints to place along the track. 6-12 is good per track.")]
        [SerializeField] private int checkpointCount = 8;

        [Header("Visual")]
        [SerializeField] private Color trackColor = new Color(0.18f, 0.18f, 0.19f, 1f);  // Asphalt gray
        [SerializeField] private Color borderColor = new Color(0.247f, 0.878f, 0.760f, 1f); // #3FE0C2
        [SerializeField] private Color finishLineColor = new Color(0.247f, 0.878f, 0.760f, 0.6f);
        [SerializeField] private int trackSortingOrder = 0;
        [SerializeField] private int borderSortingOrder = 1;
        [SerializeField] private int finishLineSortingOrder = 2;

        /// <summary>
        /// Builds the entire track as child GameObjects of this transform.
        /// Clears any existing children first.
        /// </summary>
        public TrackRuntimeData Build(TrackDefinition trackDefinition)
        {
            if (trackDefinition == null)
            {
                Debug.LogError("[SplineTrackBuilder] TrackDefinition is null!");
                return null;
            }

            if (!trackDefinition.Validate(out string error))
            {
                Debug.LogError($"[SplineTrackBuilder] Track '{trackDefinition.trackId}' is invalid: {error}");
                return null;
            }

            // Clear existing children
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                DestroyImmediate(transform.GetChild(i).gameObject);
            }

            var points = trackDefinition.splinePoints;
            bool closedLoop = true; // Tracks are closed loops for lap racing
            float halfWidth = trackDefinition.trackWidth * 0.5f;

            // Build visual track surface
            BuildTrackSurface(points, halfWidth, closedLoop);

            // Build inner + outer boundary colliders
            BuildBoundaries(points, halfWidth, closedLoop);

            // Build checkpoints
            var checkpoints = BuildCheckpoints(points, halfWidth, closedLoop, trackDefinition);

            // Build direction arrows (Week 6 polish — make track direction obvious)
            BuildDirectionArrows(points, halfWidth, closedLoop);

            // Build finish line
            var finishLine = BuildFinishLine(points, halfWidth, closedLoop);

            // Build power-up pickups (Week 5)
            BuildPowerUpPickups(points, halfWidth, closedLoop, trackDefinition);

            // Build obstacles (walls, black holes, gravel spots)
            BuildObstacles(points, halfWidth, closedLoop, trackDefinition);

            var data = new TrackRuntimeData
            {
                checkpoints = checkpoints,
                finishLine = finishLine,
                trackDefinition = trackDefinition
            };

            Debug.Log($"[SplineTrackBuilder] Built track '{trackDefinition.trackId}': " +
                      $"{BezierSpline.SegmentCount(points.Length, closedLoop)} segments, " +
                      $"{checkpoints.Count} checkpoints, " +
                      $"{BezierSpline.ApproximateLength(points, closedLoop):F1} units long.");
            return data;
        }

        private void BuildTrackSurface(IReadOnlyList<Vector2> points, float halfWidth, bool closedLoop)
        {
            var trackGo = new GameObject("TrackSurface");
            trackGo.transform.SetParent(transform, false);

            // Sample centerline + boundaries
            BezierSpline.SampleBoundaries(points, halfWidth, boundarySegmentCount, closedLoop,
                out var leftBoundary, out var rightBoundary);

            var meshFilter = trackGo.AddComponent<MeshFilter>();
            var meshRenderer = trackGo.AddComponent<MeshRenderer>();

            var mesh = new Mesh { name = "TrackSurface" };
            int vertexCount = boundarySegmentCount * 2;
            var vertices = new Vector3[vertexCount];
            var uvs = new Vector2[vertexCount];
            // 2 triangles per segment, 3 vertices per triangle = 6 indices per segment
            // For closed loop, we add one more segment to close the loop (last -> first)
            int segmentCount = closedLoop ? boundarySegmentCount : boundarySegmentCount - 1;
            var triangles = new int[segmentCount * 6];

            // Place vertices at z=1 (in front of camera at z=-10).
            // SpriteRenderer sortOrders handle 2D layering; mesh z is just to ensure visibility.
            for (int i = 0; i < boundarySegmentCount; i++)
            {
                vertices[i * 2]     = new Vector3(leftBoundary[i].x,  leftBoundary[i].y,  1f);
                vertices[i * 2 + 1] = new Vector3(rightBoundary[i].x, rightBoundary[i].y, 1f);
                uvs[i * 2]     = new Vector2(0, (float)i / (boundarySegmentCount - 1));
                uvs[i * 2 + 1] = new Vector2(1, (float)i / (boundarySegmentCount - 1));
            }

            // Build triangles. Winding: counter-clockwise when viewed from -Z (camera side)
            // so triangles face the camera. In Unity 2D, this means vertex order: left[i], right[i], left[i+1].
            int tri = 0;
            for (int i = 0; i < segmentCount; i++)
            {
                int next = (i + 1) % boundarySegmentCount;
                int v0 = i * 2;          // left[i]
                int v1 = i * 2 + 1;        // right[i]
                int v2 = next * 2;          // left[next]
                int v3 = next * 2 + 1;      // right[next]
                // Triangle 1: v0, v2, v1 (CCW from -Z)
                triangles[tri++] = v0;
                triangles[tri++] = v2;
                triangles[tri++] = v1;
                // Triangle 2: v1, v2, v3
                triangles[tri++] = v1;
                triangles[tri++] = v2;
                triangles[tri++] = v3;
            }

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            meshFilter.sharedMesh = mesh;

            // Create a solid-color material that works in URP + built-in pipeline.
            // URP/Unlit requires BOTH _BaseColor AND _BaseMap (texture) — without the texture
            // it shows magenta/pink (the default fallback). We create a 1x1 solid-color texture.
            Color32[] px = new Color32[1];
            px[0] = new Color32(
                (byte)(trackColor.r * 255),
                (byte)(trackColor.g * 255),
                (byte)(trackColor.b * 255),
                (byte)(trackColor.a * 255));
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var mat = new Material(shader);
            // Set the texture on ALL possible property names so it works regardless of shader
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", trackColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", trackColor);
            meshRenderer.sharedMaterial = mat;
            meshRenderer.sortingOrder = trackSortingOrder;

            Debug.Log($"[SplineTrackBuilder] TrackSurface built: {vertexCount} vertices, " +
                      $"{segmentCount} quads, color={trackColor}.");
        }

        private void BuildBoundaries(IReadOnlyList<Vector2> points, float halfWidth, bool closedLoop)
        {
            var innerGo = new GameObject("Boundary_Inner");
            innerGo.transform.SetParent(transform, false);
            var outerGo = new GameObject("Boundary_Outer");
            outerGo.transform.SetParent(transform, false);

            // Sample boundaries
            BezierSpline.SampleBoundaries(points, halfWidth, boundarySegmentCount, closedLoop,
                out var leftBoundary, out var rightBoundary);

            // For each consecutive pair of points on each boundary, create a thin BoxCollider2D.
            // This forms a chain of colliders that approximates the curve.
            // CRITICAL: the loop must WRAP to close the gap at the start/finish seam.
            // The old code used `boundarySegmentCount - 1` which left a gap between the last
            // segment and the first — karts could escape the track at the start/finish line.
            float colliderThickness = 0.2f;

            for (int i = 0; i < boundarySegmentCount; i++)
            {
                int next = (i + 1) % boundarySegmentCount;
                // Inner boundary (left)
                CreateBoundarySegment(innerGo.transform, $"Inner_{i}",
                    leftBoundary[i], leftBoundary[next], colliderThickness, borderColor);
                // Outer boundary (right)
                CreateBoundarySegment(outerGo.transform, $"Outer_{i}",
                    rightBoundary[i], rightBoundary[next], colliderThickness, borderColor);
            }
        }

        private void CreateBoundarySegment(Transform parent, string name, Vector2 p1, Vector2 p2, float thickness, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);

            Vector2 mid = (p1 + p2) * 0.5f;
            Vector2 delta = p2 - p1;
            float length = delta.magnitude;
            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

            go.transform.position = mid;
            go.transform.rotation = Quaternion.Euler(0, 0, angle);
            go.transform.localScale = Vector3.one;

            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(length, thickness);

            // F1-style curb: alternating white/red segments along the track edge
            // Split the segment into short alternating colored blocks
            int curbSegments = Mathf.Max(2, Mathf.RoundToInt(length / 1.5f));  // one block per ~1.5 units
            float blockLength = length / curbSegments;

            for (int i = 0; i < curbSegments; i++)
            {
                var blockGo = new GameObject($"Curb_{i}");
                blockGo.transform.SetParent(go.transform, false);

                // Position: offset along the segment's local X axis
                float localX = -length / 2f + blockLength * (i + 0.5f);
                blockGo.transform.localPosition = new Vector3(localX, 0, 0);

                var sr = blockGo.AddComponent<SpriteRenderer>();
                // Alternate: even = white, odd = red (classic F1 curb pattern)
                sr.color = (i % 2 == 0)
                    ? new Color(0.9f, 0.9f, 0.9f, 0.7f)   // white
                    : new Color(0.85f, 0.2f, 0.15f, 0.7f);   // red
                sr.sprite = CreateSquareSprite();
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = new Vector2(blockLength, 0.4f);
                sr.sortingOrder = 1;
            }
        }

        private List<Checkpoint> BuildCheckpoints(IReadOnlyList<Vector2> points, float halfWidth, bool closedLoop, TrackDefinition trackDefinition)
        {
            var container = new GameObject("Checkpoints");
            container.transform.SetParent(transform, false);

            var checkpoints = new List<Checkpoint>(checkpointCount);
            float trackWidth = trackDefinition.trackWidth;

            for (int i = 0; i < checkpointCount; i++)
            {
                // Place checkpoints evenly between t=0 and t=1, EXCLUDING both endpoints.
                // t=0 is the finish line (handled separately).
                // t=1 wraps to t=0 on closed loops (same position as finish line).
                // So we use: t = (i + 1) / (checkpointCount + 1)
                // For 8 checkpoints: t = 1/9, 2/9, 3/9, 4/9, 5/9, 6/9, 7/9, 8/9
                // This avoids placing a checkpoint at the finish line position.
                float t = (float)(i + 1) / (checkpointCount + 1);
                Vector2 center = BezierSpline.EvaluateSpline(points, t, closedLoop);
                Vector2 tangent = BezierSpline.EvaluateSplineTangent(points, t, closedLoop);
                Vector2 normal = new Vector2(-tangent.y, tangent.x);

                float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;

                var go = new GameObject($"Checkpoint_{i}");
                go.transform.SetParent(container.transform, false);
                go.transform.position = center;
                go.transform.rotation = Quaternion.Euler(0, 0, angle);
                go.transform.localScale = Vector3.one;

                var col = go.AddComponent<BoxCollider2D>();
                // CRITICAL: collider must be thick enough in the tangent direction that the kart
                // can't tunnel through it between physics steps.
                // At max speed 250 u/s and 50Hz physics (0.02s per step), the kart moves 5 units/step.
                // So the collider must be AT LEAST 5 units thick. Using 6 for safety margin.
                col.size = new Vector2(6f, trackWidth);  // 6 units thick in travel direction, full track width perpendicular
                col.isTrigger = true;

                var checkpoint = go.AddComponent<Checkpoint>();
                checkpoint.index = i;
                checkpoint.requiredCount = checkpointCount;

                Debug.Log($"[SplineTrackBuilder] Checkpoint {i} at t={t:F3} -> world pos ({center.x:F1}, {center.y:F1})");

                var sr = go.AddComponent<SpriteRenderer>();
                // INVISIBLE — no sprite color at all. Only collider matters.
                sr.color = new Color(0, 0, 0, 0);  // Fully transparent
                sr.sprite = CreateSquareSprite();
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = new Vector2(6f, trackWidth);  // Match collider size
                sr.sortingOrder = 5;

                // Optional: add a TextMeshPro component to show index above the checkpoint.
                // For prototype, the hue cycling + the [Checkpoint N] log is enough.

                checkpoints.Add(checkpoint);
            }

            return checkpoints;
        }

        private GameObject BuildFinishLine(IReadOnlyList<Vector2> points, float halfWidth, bool closedLoop)
        {
            Vector2 center = BezierSpline.EvaluateSpline(points, 0f, closedLoop);
            Vector2 tangent = BezierSpline.EvaluateSplineTangent(points, 0f, closedLoop);
            float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
            float trackWidth = halfWidth * 2f;

            var go = new GameObject("FinishLine");
            go.transform.SetParent(transform, false);
            go.transform.position = center;
            go.transform.rotation = Quaternion.Euler(0, 0, angle);
            go.transform.localScale = Vector3.one;

            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(6f, trackWidth);  // Thick enough to prevent tunneling at max speed
            col.isTrigger = true;

            try { go.tag = "FinishLine"; }
            catch (System.Exception) { /* tag not defined */ }

            // Visual: bright cyan-green, more opaque than before (was 0.4 alpha — easy to miss)
            var sr = go.AddComponent<SpriteRenderer>();
            sr.color = new Color(0.247f, 0.878f, 0.760f, 0.9f);  // Bright cyan-green, 90% alpha
            sr.sprite = CreateSquareSprite();
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = new Vector2(2f, trackWidth);  // Visual is thinner than collider for aesthetics
            sr.sortingOrder = finishLineSortingOrder;

            // Add "START / FINISH" text label next to the line for clarity
            CreateFinishLineLabel(go, center, tangent);

            return go;
        }

        private void CreateFinishLineLabel(GameObject parent, Vector2 center, Vector2 tangent)
        {
            var labelGo = new GameObject("FinishLineLabel");
            labelGo.transform.SetParent(parent.transform, false);

            // Position the label just past the finish line in the direction of travel
            Vector2 labelOffset = tangent.normalized * 3f;
            labelGo.transform.position = new Vector3(center.x + labelOffset.x, center.y + labelOffset.y, -0.5f);

            // Rotate label to face along the tangent direction
            float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
            labelGo.transform.rotation = Quaternion.Euler(0, 0, angle);

            // Try TextMeshPro (3D world-space text), fall back gracefully
            try
            {
                var text = labelGo.AddComponent<TMPro.TextMeshPro>();
                text.text = "START / FINISH";
                text.fontSize = 4;
                text.alignment = TMPro.TextAlignmentOptions.Center;
                text.color = new Color(0.247f, 0.878f, 0.760f, 1f);  // bright cyan
                text.sortingOrder = 10;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[SplineTrackBuilder] Failed to create finish line label: " + ex.Message);
            }
        }

        /// <summary>
        /// Places direction arrows along the track centerline at regular intervals.
        /// Arrows point in the direction of travel (along the spline tangent).
        /// Helps players see which way the track goes, especially on closed loops.
        /// </summary>
        private void BuildDirectionArrows(IReadOnlyList<Vector2> points, float halfWidth, bool closedLoop)
        {
            var container = new GameObject("DirectionArrows");
            container.transform.SetParent(transform, false);

            int arrowCount = 8;  // 8 arrows evenly spaced around the track
            int placed = 0;

            for (int i = 0; i < arrowCount; i++)
            {
                float t = (float)i / arrowCount;
                Vector2 center = BezierSpline.EvaluateSpline(points, t, closedLoop);
                Vector2 tangent = BezierSpline.EvaluateSplineTangent(points, t, closedLoop);
                float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;

                var go = new GameObject($"Arrow_{i}");
                go.transform.SetParent(container.transform, false);
                go.transform.position = new Vector3(center.x, center.y, 0.5f);  // slightly in front of track surface
                go.transform.rotation = Quaternion.Euler(0, 0, angle);
                go.transform.localScale = Vector3.one;

                // Visual: triangle pointing right (will be rotated to match tangent)
                var sr = go.AddComponent<SpriteRenderer>();
                sr.color = new Color(0.247f, 0.878f, 0.760f, 0.5f);  // cyan, 50% alpha (subtle)
                sr.sprite = CreateTriangleSprite();
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = new Vector2(1f, 1f);
                sr.sortingOrder = 3;  // Above track surface (0), below checkpoints (5)

                placed++;
            }

            Debug.Log($"[SplineTrackBuilder] Placed {placed} direction arrows.");
        }

        private Sprite _cachedTriangleSprite;
        private Sprite CreateTriangleSprite()
        {
            if (_cachedTriangleSprite == null)
            {
                // Create a simple right-pointing triangle texture
                const int size = 64;
                var texture = new Texture2D(size, size);
                var pixels = new Color32[size * size];
                // Default: transparent
                var transparent = new Color32(0, 0, 0, 0);
                var white = new Color32(255, 255, 255, 255);
                for (int i = 0; i < pixels.Length; i++) pixels[i] = transparent;

                // Draw a right-pointing triangle: apex at right, base at left
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        // Triangle vertices: (8, 8), (8, 55), (55, 32) — apex at right
                        float dy1 = y - 8;
                        float dy2 = y - 55;
                        float dx = x - 8;
                        float apexDy = y - 32;

                        // Inside triangle if: x >= 8 AND between the two slanted edges
                        if (x >= 8 && x <= 55)
                        {
                            // Left edge: y = 8 to apex y = 32, slope = (32-8)/(55-8) = 0.51
                            // Right edge: y = 55 to apex y = 32, slope = (32-55)/(55-8) = -0.49
                            float progress = (x - 8f) / (55f - 8f);  // 0 at left, 1 at apex
                            float topY = 8f + (32f - 8f) * progress;
                            float botY = 55f + (32f - 55f) * progress;
                            if (y >= topY && y <= botY)
                            {
                                pixels[y * size + x] = white;
                            }
                        }
                    }
                }
                texture.SetPixels32(pixels);
                texture.Apply();
                texture.filterMode = FilterMode.Point;
                _cachedTriangleSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
                _cachedTriangleSprite.name = "DirectionArrowTriangle";
            }
            return _cachedTriangleSprite;
        }

        private void BuildPowerUpPickups(IReadOnlyList<Vector2> points, float halfWidth, bool closedLoop, TrackDefinition trackDefinition)
        {
            if (trackDefinition.powerUpSpawns == null || trackDefinition.powerUpSpawns.Length == 0)
            {
                Debug.Log("[SplineTrackBuilder] No power-up spawns defined for this track.");
                return;
            }

            var container = new GameObject("PowerUps");
            container.transform.SetParent(transform, false);

            int placed = 0;
            foreach (var spawn in trackDefinition.powerUpSpawns)
            {
                if (spawn.powerUp == null)
                {
                    Debug.LogWarning($"[SplineTrackBuilder] Power-up spawn at t={spawn.t} has no powerUp assigned. Skipping.");
                    continue;
                }

                // Compute position: use exactPosition if set (Custom Track Builder places items
                // at the exact click position), otherwise derive from spline t + lateralOffset
                // (hand-authored tracks use this approach).
                Vector2 spawnPos;
                Vector2 tangent;
                if (spawn.useExactPosition)
                {
                    spawnPos = spawn.exactPosition;
                    // Approximate the tangent at the nearest spline point (used for orienting
                    // the pickup's sprite rotation, if any). Falls back to the spline at t=spawn.t.
                    tangent = BezierSpline.EvaluateSplineTangent(points, spawn.t, closedLoop);
                }
                else
                {
                    Vector2 center = BezierSpline.EvaluateSpline(points, spawn.t, closedLoop);
                    tangent = BezierSpline.EvaluateSplineTangent(points, spawn.t, closedLoop);
                    Vector2 normal = new Vector2(-tangent.y, tangent.x);
                    spawnPos = center + normal * spawn.lateralOffset;
                }

                var go = new GameObject($"PowerUp_{spawn.powerUp.powerUpId}_t{spawn.t:F2}");
                go.transform.SetParent(container.transform, false);
                go.transform.position = spawnPos;
                go.transform.localScale = Vector3.one;

                // Add visual sprite (colored circle)
                var sr = go.AddComponent<SpriteRenderer>();
                sr.color = spawn.powerUp.effectColor;
                sr.sprite = CreateSquareSprite();
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = new Vector2(1.2f, 1.2f);
                sr.sortingOrder = 8;

                // Add floating label above the power-up
                var labelGo = new GameObject("Label");
                labelGo.transform.SetParent(go.transform, false);
                labelGo.transform.localPosition = new Vector3(0, 1.5f, 0);
                var label = labelGo.AddComponent<TextMeshPro>();
                label.text = spawn.powerUp.displayName;
                label.fontSize = 14;
                label.alignment = TextAlignmentOptions.Center;
                label.color = new Color(spawn.powerUp.effectColor.r, spawn.powerUp.effectColor.g, spawn.powerUp.effectColor.b, 0.8f);
                label.raycastTarget = false;
                label.sortingOrder = 9;

                // Add trigger collider
                var col = go.AddComponent<CircleCollider2D>();
                col.radius = 1.2f;
                col.isTrigger = true;

                // Add PowerUpPickup component
                var pickup = go.AddComponent<Racing.PowerUpPickup>();
                pickup.powerUp = spawn.powerUp;
                pickup.oneTimeUse = spawn.oneTimeUse;

                placed++;
            }

            Debug.Log($"[SplineTrackBuilder] Placed {placed} power-up pickups.");
        }

        private void BuildObstacles(IReadOnlyList<Vector2> points, float halfWidth, bool closedLoop, TrackDefinition trackDefinition)
        {
            if (trackDefinition.obstacleSpawns == null || trackDefinition.obstacleSpawns.Length == 0)
            {
                Debug.Log("[SplineTrackBuilder] No obstacles defined for this track.");
                return;
            }

            var container = new GameObject("Obstacles");
            container.transform.SetParent(transform, false);

            int placed = 0;
            foreach (var obs in trackDefinition.obstacleSpawns)
            {
                // Compute position: use exactPosition if set (Custom Track Builder), otherwise
                // derive from spline t + lateralOffset (hand-authored tracks).
                Vector2 spawnPos;
                Vector2 tangent;
                if (obs.useExactPosition)
                {
                    spawnPos = obs.exactPosition;
                    // Use the spline tangent at the nearest t for orienting walls along the track.
                    tangent = BezierSpline.EvaluateSplineTangent(points, obs.t, closedLoop);
                }
                else
                {
                    Vector2 center = BezierSpline.EvaluateSpline(points, obs.t, closedLoop);
                    tangent = BezierSpline.EvaluateSplineTangent(points, obs.t, closedLoop);
                    Vector2 normal = new Vector2(-tangent.y, tangent.x);
                    spawnPos = center + normal * obs.lateralOffset;
                }

                switch (obs.type)
                {
                    case TrackDefinition.ObstacleSpawn.ObstacleType.Wall:
                        BuildObstacleWall(container.transform, spawnPos, obs.size, tangent);
                        break;
                    case TrackDefinition.ObstacleSpawn.ObstacleType.BlackHole:
                        BuildBlackHole(container.transform, spawnPos, obs.size.x, obs.teleportDistance);
                        break;
                    case TrackDefinition.ObstacleSpawn.ObstacleType.Gravel:
                        BuildGravelSpot(container.transform, spawnPos, obs.size, tangent);
                        break;
                }
                placed++;
            }

            Debug.Log($"[SplineTrackBuilder] Placed {placed} obstacles.");
        }

        private void BuildObstacleWall(Transform parent, Vector2 pos, Vector2 size, Vector2 tangent)
        {
            float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;

            var go = new GameObject($"ObstacleWall_{pos.x:F0}_{pos.y:F0}");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, 0, angle);
            go.transform.localScale = Vector3.one;

            // Solid collider (not trigger) — kart stops dead on collision
            var col = go.AddComponent<BoxCollider2D>();
            col.size = size;
            col.isTrigger = false;

            // Wall body: dark gray with a lighter top edge (brick-like look)
            var sr = go.AddComponent<SpriteRenderer>();
            sr.color = new Color(0.35f, 0.35f, 0.4f, 0.9f);  // dark gray-blue
            sr.sprite = CreateSquareSprite();
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = size;
            sr.sortingOrder = 4;

            // Top cap: lighter stripe along the top edge of the wall (visual depth)
            var capGo = new GameObject("WallCap");
            capGo.transform.SetParent(go.transform, false);
            var capSr = capGo.AddComponent<SpriteRenderer>();
            capSr.color = new Color(0.55f, 0.55f, 0.6f, 0.9f);  // lighter gray
            capSr.sprite = CreateSquareSprite();
            capSr.drawMode = SpriteDrawMode.Sliced;
            capSr.size = new Vector2(size.x, size.y * 0.2f);  // thin strip at top
            capSr.sortingOrder = 5;
            var capRect = capGo.GetComponent<RectTransform>();
            if (capRect != null)
            {
                capRect.anchorMin = new Vector2(0.5f, 1f);
                capRect.anchorMax = new Vector2(0.5f, 1f);
                capRect.pivot = new Vector2(0.5f, 1f);
                capRect.anchoredPosition = Vector2.zero;
            }
            else
            {
                capGo.transform.localPosition = new Vector3(0, size.y * 0.4f, 0);
                capGo.transform.localScale = Vector3.one;
            }

            var wall = go.AddComponent<Obstacles.ObstacleWall>();
            Debug.Log($"[SplineTrackBuilder] Obstacle wall at {pos} size {size} angle {angle:F0}°.");
        }

        private void BuildBlackHole(Transform parent, Vector2 pos, float radius, float teleportDistance)
        {
            var go = new GameObject($"BlackHole_{pos.x:F0}_{pos.y:F0}");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one;

            var col = go.AddComponent<CircleCollider2D>();
            col.radius = radius;
            col.isTrigger = true;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.color = new Color(0.15f, 0f, 0.2f, 0.9f);  // dark purple-black
            sr.sprite = CreateSquareSprite();
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = new Vector2(radius * 2, radius * 2);
            sr.sortingOrder = 7;

            var bh = go.AddComponent<Obstacles.BlackHole>();
            // Map the legacy 'teleportDistance' field to rewindSwipes — bigger distance = more swipes rewound.
            // Default 8 (the legacy fallback) maps to 3 swipes (the BlackHole default).
            // 0 (not set in track def) also maps to 3.
            bh.rewindSwipes = teleportDistance > 0 ? Mathf.Max(1, Mathf.RoundToInt(teleportDistance / 2.5f)) : 3;
            bh.visualRadius = radius;
            Debug.Log($"[SplineTrackBuilder] Black hole at {pos} radius {radius} rewindSwipes={bh.rewindSwipes}.");
        }

        private void BuildGravelSpot(Transform parent, Vector2 pos, Vector2 size, Vector2 tangent)
        {
            float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;

            var go = new GameObject($"Gravel_{pos.x:F0}_{pos.y:F0}");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, 0, angle);
            go.transform.localScale = Vector3.one;

            var col = go.AddComponent<BoxCollider2D>();
            col.size = size;
            col.isTrigger = true;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.color = new Color(0.6f, 0.5f, 0.3f, 0.4f);  // tan, semi-transparent
            sr.sprite = CreateSquareSprite();
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = size;
            sr.sortingOrder = 2;

            var gravel = go.AddComponent<Obstacles.GravelSpot>();
            Debug.Log($"[SplineTrackBuilder] Gravel spot at {pos} size {size}.");
        }

        private Sprite _cachedSquareSprite;
        private Sprite CreateSquareSprite()
        {
            if (_cachedSquareSprite == null)
            {
                const int size = 64;
                var texture = new Texture2D(size, size);
                var pixels = texture.GetPixels();
                for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
                texture.SetPixels(pixels);
                texture.Apply();
                texture.filterMode = FilterMode.Point;
                _cachedSquareSprite = Sprite.Create(
                    texture,
                    new Rect(0, 0, size, size),
                    new Vector2(0.5f, 0.5f),
                    size
                );
                _cachedSquareSprite.name = "SplineTrackBuilderSquare";
            }
            return _cachedSquareSprite;
        }
    }

    /// <summary>
    /// Runtime references to the built track elements. Returned by SplineTrackBuilder.Build()
    /// so callers can wire up checkpoint triggers, finish line detection, etc.
    /// </summary>
    public class TrackRuntimeData
    {
        public List<Checkpoint> checkpoints;
        public GameObject finishLine;
        public TrackDefinition trackDefinition;
    }
}

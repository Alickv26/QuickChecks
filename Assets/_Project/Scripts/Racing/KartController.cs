using UnityEngine;
using QuickChecks.Input;

namespace QuickChecks.Racing
{
    /// <summary>
    /// Applies swipe impulses to a Rigidbody2D and integrates friction.
    /// The kart does NOT have continuous control — each swipe is a discrete
    /// impulse that replaces the current velocity. Between swipes, the kart
    /// coasts and decelerates due to friction.
    ///
    /// Subscribes to SwipeEventSO to receive swipes.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class KartController : MonoBehaviour
    {
        [SerializeField] private KartStats stats;
        [SerializeField] private Core.GameEventSO<SwipeData> swipeEvent;

        /// <summary>
        /// Public setter for swipeEvent — used by SoloGhostPlayer to assign the ghost
        /// kart's swipe event at runtime. Triggers immediate subscription if the
        /// component is already enabled (skips the OnEnable race condition).
        /// </summary>
        public void SetSwipeEvent(Core.GameEventSO<SwipeData> newSwipeEvent)
        {
            // Unsubscribe from old event if we were subscribed
            if (swipeEvent != null && _isSubscribed)
            {
                swipeEvent.Unregister(OnSwipe);
                _isSubscribed = false;
            }

            swipeEvent = newSwipeEvent;

            // Immediately try to subscribe to the new event
            TrySubscribe(silent: true);
        }

        [Header("State (debug)")]
        [SerializeField] private Vector2 currentVelocity;
        [SerializeField] private bool isStopped = true;
        [SerializeField] private bool isOffTrack = false;

        [Header("Boost State")]
        [Tooltip("True while a boost power-up is active (boost timer still ticking).")]
        [SerializeField] private bool isBoosting = false;
        [Tooltip("Time at which the current boost expires (Time.time). 0 = no boost active.")]
        [SerializeField] private float boostEndTime = 0f;
        [Tooltip("Multiplier applied to maxSpeed during boost. Set by ApplyBoost().")]
        [SerializeField] private float boostMultiplier = 1f;

        public bool IsOffTrack => isOffTrack;
        public bool IsStopped => isStopped;
        public Vector2 Velocity => currentVelocity;
        public KartStats Stats => stats;
        public bool IsBoosting => isBoosting;
        public float BoostTimeRemaining => isBoosting ? Mathf.Max(0f, boostEndTime - Time.time) : 0f;

        private Rigidbody2D _rb;
        private UnityEngine.Camera _mainCam;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            _rb.gravityScale = 0f;       // Top-down game — no gravity.
            _rb.drag = 0f;                // We do friction manually for predictability.
            _rb.angularDrag = 0f;
            _rb.mass = 1f;                // Default mass, explicit for predictability.

            // DYNAMIC (not Kinematic) so collisions actually happen with static colliders (walls).
            // Kinematic bodies don't collide with static colliders — they pass through.
            // Dynamic bodies with gravityScale=0 + drag=0 behave like Kinematic for our purposes,
            // but DO generate collision responses when they hit BoxCollider2D walls.
            _rb.bodyType = RigidbodyType2D.Dynamic;

            // Freeze Z rotation so collisions don't spin the kart uncontrollably.
            // We control rotation manually via MoveRotation in FixedUpdate.
            _rb.constraints = RigidbodyConstraints2D.FreezeRotation;

            // Collision detection: Continuous prevents fast-moving kart from tunneling through thin walls.
            _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            // Sleep mode: Never sleep — we want responsive physics even when kart is idle.
            _rb.sleepMode = RigidbodySleepMode2D.NeverSleep;

            _mainCam = UnityEngine.Camera.main;
        }

        private void OnEnable()
        {
            // OnEnable fires immediately on AddComponent, before reflection-based wiring
            // sets the swipeEvent field. Don't warn here — Start() will retry and warn
            // if swipeEvent is STILL null at that point (which would indicate a real problem).
            TrySubscribe(silent: true);
        }

        private void Start()
        {
            // Re-attempt subscription (this is the reliable point — after all reflection
            // field assignment in the bootstrapper has completed).
            TrySubscribe(silent: false);
        }

        private void OnDisable()
        {
            if (swipeEvent != null && _isSubscribed)
            {
                swipeEvent.Unregister(OnSwipe);
                _isSubscribed = false;
            }
        }

        private bool _isSubscribed = false;

        private void TrySubscribe(bool silent = false)
        {
            if (swipeEvent != null && !_isSubscribed)
            {
                swipeEvent.Register(OnSwipe);
                _isSubscribed = true;
                Debug.Log($"[Kart] Subscribed to swipeEvent on {gameObject.name}");
            }
            else if (swipeEvent == null && !silent)
            {
                Debug.LogWarning($"[Kart] TrySubscribe called but swipeEvent is still null on {gameObject.name} " +
                                  "in Start(). Field was not wired via reflection. Check the bootstrapper.");
            }
        }

        private void OnSwipe(SwipeData swipe)
        {
            if (isOffTrack)
            {
                Debug.LogWarning("[Kart] Swipe received but kart is OFF_TRACK. Respawn needed.");
                return;
            }

            if (stats == null)
            {
                Debug.LogError("[Kart] Swipe received but stats is null! " +
                               "KartStats ScriptableObject not assigned. Check Inspector on " + gameObject.name);
                return;
            }

            // Convert screen-space direction to world-space (top-down: just rotate).
            Vector2 worldDir = ScreenDirectionToWorld(swipe.direction);

            float impulse = swipe.magnitude * stats.impulseMultiplier;
            // In gravel: reduce swipe impulse (each swipe moves the kart less)
            if (_inGravel) impulse *= _gravelSwipeMult;
            // Cap impulse so resulting velocity doesn't exceed maxSpeed.
            impulse = Mathf.Min(impulse, stats.maxSpeed);

            // SET velocity directly (billiards/golf model — replaces, not adds).
            // We use MovePosition in FixedUpdate which respects collisions because
            // the Rigidbody is Dynamic (not Kinematic).
            currentVelocity = worldDir * impulse;
            isStopped = false;

            // If Trail Wall is pending, record the start position for wall creation at stop.
            if (_trailWallPending)
            {
                _trailWallStartPos = _rb.position;
                _trailWallStartRecorded = true;
            }

            Debug.Log($"[Kart] Impulse applied: vel={currentVelocity}, mag={currentVelocity.magnitude:F0} " +
                      $"(impulse={impulse:F0}, mult={stats.impulseMultiplier}, maxSpeed={stats.maxSpeed})");
        }

        private void FixedUpdate()
        {
            // Always record position for rewind (even when stopped, so first swipe has history)
            RecordPositionForRewind();

            if (isStopped) return;

            if (stats == null)
            {
                Debug.LogError("[Kart] stats is null in FixedUpdate — cannot apply friction. Stopping kart.");
                isStopped = true;
                currentVelocity = Vector2.zero;
                return;
            }

            if (_rb == null)
            {
                Debug.LogError("[Kart] _rb is null in FixedUpdate — Rigidbody2D missing. Stopping kart.");
                isStopped = true;
                return;
            }

            // Apply friction (per-second rate, scaled by fixed deltaTime).
            float friction = Mathf.Clamp01(stats.frictionPerSecond * Time.fixedDeltaTime);
            // In gravel: apply MUCH more friction (kart decelerates faster)
            if (_inGravel) friction = Mathf.Clamp01(friction + (1f - _gravelFrictionMult) * Time.fixedDeltaTime * 5f);
            currentVelocity *= (1f - friction);

            // Stop if below threshold.
            if (currentVelocity.magnitude < stats.stopThreshold)
            {
                currentVelocity = Vector2.zero;
                isStopped = true;
                _rb.velocity = Vector2.zero;

                // --- Turn-end cleanup ---
                // The kart just transitioned moving → stopped. If the player has no extra move
                // available (Double Move power-up), the turn is over — clear turn-based power-up
                // state that lives on KartController (Boost + Bounce). PowerUpSystem separately
                // listens for this transition to expire its own active power-up effects.
                if (!HasExtraMove)
                {
                    ClearBoost();
                    ClearBounce();
                }

                // --- Trail Wall creation ---
                // If the player used Trail Wall before this swipe, build the wall now
                // (from swipe-start → current stop position).
                TryBuildTrailWall();
            }
            else
            {
                // Cap at maxSpeed — but if boosting, the cap is lifted to stats.maxSpeed * boostMultiplier.
                // Boost tick: check if boost expired this frame, and clear state if so.
                float effectiveMaxSpeed = stats.maxSpeed;
                if (isBoosting)
                {
                    if (Time.time >= boostEndTime)
                    {
                        // Boost expired this frame — clear state, fall back to normal cap.
                        isBoosting = false;
                        boostMultiplier = 1f;
                        // effectiveMaxSpeed stays at stats.maxSpeed — boost is over.
                    }
                    else
                    {
                        effectiveMaxSpeed = stats.maxSpeed * boostMultiplier;
                    }
                }

                if (currentVelocity.magnitude > effectiveMaxSpeed)
                    currentVelocity = currentVelocity.normalized * effectiveMaxSpeed;
            }

            // Drive the Rigidbody2D's velocity directly (Dynamic body — collisions still apply).
            // Setting .velocity on a Dynamic Rigidbody2D is the recommended way to drive it
            // while still respecting collision responses. Walls (BoxCollider2D) will stop the kart.
            _rb.velocity = currentVelocity;

            // Rotate kart to face velocity direction (for sprite flip / visual).
            if (currentVelocity.sqrMagnitude > 1f)
            {
                float angle = Mathf.Atan2(currentVelocity.y, currentVelocity.x) * Mathf.Rad2Deg;
                _rb.MoveRotation(angle);
            }
        }

        // Unity's collision callbacks — fired by Dynamic Rigidbody2D hitting BoxCollider2D walls.
        private void OnCollisionEnter2D(Collision2D collision)
        {
            // BOUNCE MODE: reflect velocity off the wall instead of stopping.
            // Threshold lowered to 2 u/s (was 5) for billiard-ball feel — even slow swipes bounce.
            // Below this, treat as a tap and stop normally (prevents in-place jitter).
            if (_bounceMode && currentVelocity.magnitude > 2f)
            {
                // Get the collision normal (direction the wall pushes back)
                Vector2 normal = collision.contacts[0].normal;
                // Reflect velocity: v' = v - 2(v·n)n, then scale by retention.
                // Retention is now 0.9 (set by BouncePowerUp) — feels like a billiard ball
                // bouncing off a cushion: most velocity preserved, slight energy loss.
                Vector2 reflected = Vector2.Reflect(currentVelocity, normal);
                currentVelocity = reflected * _bounceRetention;
                if (_rb != null) _rb.velocity = currentVelocity;
                isStopped = false;
                Debug.Log($"[Kart] BOUNCED off '{collision.gameObject.name}' — velocity reflected, " +
                          $"new direction ({currentVelocity.normalized.x:F2}, {currentVelocity.normalized.y:F2}), " +
                          $"speed {currentVelocity.magnitude:F0} u/s (retention {_bounceRetention:F2}).");
                return;
            }

            // PHASE DODGE: ignore this collision, pass through
            if (_phaseDodgeActive)
            {
                _phaseDodgeActive = false;
                Debug.Log($"[Kart] Phase Dodge consumed — passed through '{collision.gameObject.name}'.");
                return;
            }

            // Normal: stop the kart on wall impact (golf-feel: stop dead).
            currentVelocity = Vector2.zero;
            if (_rb != null) _rb.velocity = Vector2.zero;
            isStopped = true;

            // --- Turn-end cleanup (wall-stop path) ---
            // Same as FixedUpdate's stop transition: clear turn-based power-up state on the kart
            // (Boost + Bounce). PowerUpSystem.OnCollisionEnter path is handled separately by
            // PowerUpSystem's stop-transition detection.
            if (!HasExtraMove)
            {
                ClearBoost();
                ClearBounce();
            }

            // --- Trail Wall creation (wall-stop path) ---
            TryBuildTrailWall();

            // Determine if this is a track boundary (Inner/Outer) or an obstacle wall.
            // We only show "BUMP!" visual feedback for obstacle walls, not track boundaries.
            string colliderName = collision.gameObject.name;
            bool isObstacleWall = colliderName.StartsWith("ObstacleWall");

            // Play boundary hit SFX (always — for both track boundary + obstacle wall)
            if (QuickChecks.Audio.SfxPlayer.Instance != null)
            {
                QuickChecks.Audio.SfxPlayer.Instance.PlayBoundaryHit();
            }

            // Juice: shake + haptic — only for obstacle walls (not track boundaries)
            if (isObstacleWall)
            {
                float intensity = Mathf.Clamp01(collision.relativeVelocity.magnitude / 200f);
                if (JuiceManager.Instance != null)
                {
                    JuiceManager.Instance.Shake(0.15f + intensity * 0.2f, 0.2f);
                    JuiceManager.Instance.HapticBoundary();
                }

                // Visual feedback: red flash + "BUMP!" popup — ONLY for obstacle walls
                var visualFeedback = GetComponent<KartVisualFeedback>();
                if (visualFeedback != null) visualFeedback.OnWallHit();
            }

            Debug.Log($"[Kart] Collision with '{colliderName}' — kart stopped (golf-feel). " +
                      $"(obstacle wall: {isObstacleWall})");
        }

        private void OnCollisionStay2D(Collision2D collision)
        {
            // If we're somehow still moving while touching a wall, zero out velocity.
            if (!isStopped && currentVelocity.sqrMagnitude > 0.01f)
            {
                currentVelocity = Vector2.zero;
                if (_rb != null) _rb.velocity = Vector2.zero;
                isStopped = true;
            }
        }

        /// <summary>
        /// Converts a screen-space 2D direction to world-space 2D direction.
        /// For a top-down camera looking down -Z, this is identity if camera is orthographic
        /// and axis-aligned. If camera is rotated, adjust here.
        /// </summary>
        private Vector2 ScreenDirectionToWorld(Vector2 screenDir)
        {
            // Simple case: top-down ortho camera, no rotation.
            // Swipe up on screen = move +Y in world, swipe right = +X.
            return screenDir.normalized;
        }

        public void MarkOffTrack()
        {
            isOffTrack = true;
            currentVelocity = Vector2.zero;
            isStopped = true;
        }

        public void RespawnAt(Vector2 position)
        {
            _rb.position = position;
            currentVelocity = Vector2.zero;
            isStopped = true;
            isOffTrack = false;
        }

        /// <summary>
        /// Halts the kart immediately — velocity zeroed, isStopped = true. Used by BlackHole
        /// before starting its rewind animation so the kart doesn't drift mid-rewind.
        /// </summary>
        public void StopImmediately()
        {
            currentVelocity = Vector2.zero;
            isStopped = true;
            if (_rb != null)
            {
                _rb.velocity = Vector2.zero;
                _rb.angularVelocity = 0f;
            }
        }

        public void ApplyBoost(float multiplier, float durationSec)
        {
            // Initial impulse: multiply current velocity immediately.
            // (If kart was stopped, the multiply does nothing — but we set isStopped=false
            // so the next FixedUpdate won't bail out, and the player still benefits from the
            // lifted maxSpeed cap on their next swipe.)
            currentVelocity *= multiplier;
            isStopped = false;

            // Set boost state. Subsequent boosts REPLACE (do not stack) — simpler and matches GDD.
            isBoosting = true;
            boostMultiplier = multiplier;
            // durationSec <= 0 means turn-based expiry (no time limit). The boost state will
            // be cleared in FixedUpdate when the kart's turn ends (karts stops moving without
            // an extra move available). durationSec > 0 falls back to time-based expiry.
            boostEndTime = durationSec > 0f ? Time.time + durationSec : float.PositiveInfinity;

            Debug.Log($"[Kart] Boost applied: x{multiplier} " +
                      (durationSec > 0f ? $"for {durationSec:F2}s." : "(turn-based — expires at end of current turn).") +
                      $" New velocity mag {currentVelocity.magnitude:F0} u/s. " +
                      $"maxSpeed lifted to {(stats != null ? stats.maxSpeed * multiplier : 0f):F0}.");
        }

        /// <summary>
        /// Slingshot power-up: sets velocity to a specific vector (direction + magnitude).
        /// Used by SlingshotPowerUp to pull kart toward next checkpoint.
        /// </summary>
        public void ApplySlingshot(Vector2 newVelocity)
        {
            currentVelocity = newVelocity;
            isStopped = false;
            if (_rb != null) _rb.velocity = newVelocity;
            Debug.Log($"[Kart] Slingshot applied: new velocity {currentVelocity} (mag {currentVelocity.magnitude:F0}).");
        }

        /// <summary>
        /// Phase Dodge power-up: when active, next boundary exit doesn't stop the kart.
        /// The kart "phases through" one wall.
        /// </summary>
        private bool _phaseDodgeActive = false;
        public bool IsPhaseDodgeActive => _phaseDodgeActive;

        public void ActivatePhaseDodge()
        {
            _phaseDodgeActive = true;
            Debug.Log("[Kart] Phase Dodge activated — next boundary hit will be ignored.");
        }

        public void DeactivatePhaseDodge()
        {
            _phaseDodgeActive = false;
        }

        /// <summary>
        /// Rewind power-up: stores position history, rewinds 1 second on use.
        /// </summary>
        private readonly System.Collections.Generic.List<Vector2> _positionHistory = new();
        private const float REWIND_HISTORY_DURATION_SEC = 2f;
        private const float REWIND_SAMPLE_INTERVAL = 0.05f;
        private float _lastRewindSampleTime = 0f;

        public void RecordPositionForRewind()
        {
            if (Time.time - _lastRewindSampleTime >= REWIND_SAMPLE_INTERVAL)
            {
                _lastRewindSampleTime = Time.time;
                _positionHistory.Add(_rb != null ? _rb.position : (Vector2)transform.position);
                // Trim history to ~2 seconds worth of samples
                int maxSamples = Mathf.CeilToInt(REWIND_HISTORY_DURATION_SEC / REWIND_SAMPLE_INTERVAL);
                while (_positionHistory.Count > maxSamples)
                {
                    _positionHistory.RemoveAt(0);
                }
            }
        }

        public void Rewind(float secondsToRewind)
        {
            int samplesToRewind = Mathf.CeilToInt(secondsToRewind / REWIND_SAMPLE_INTERVAL);
            if (_positionHistory.Count == 0 || samplesToRewind <= 0)
            {
                Debug.Log("[Kart] Rewind: no history available.");
                return;
            }

            int targetIndex = Mathf.Max(0, _positionHistory.Count - samplesToRewind - 1);
            Vector2 rewindPos = _positionHistory[targetIndex];
            if (_rb != null)
            {
                _rb.position = rewindPos;
                _rb.velocity = Vector2.zero;
            }
            currentVelocity = Vector2.zero;
            isStopped = true;
            Debug.Log($"[Kart] Rewound {secondsToRewind}s to position {rewindPos}.");
        }

        // Note: FixedUpdate is defined earlier in this file. Rewind position recording
        // happens via RecordPositionForRewind() called from the existing FixedUpdate.

        // --- NEW POWER-UP FLAGS ---

        // Double Move: player gets an extra swipe before turn switches
        private bool _hasExtraMove = false;
        public bool HasExtraMove => _hasExtraMove;
        public void SetExtraMove(bool value)
        {
            _hasExtraMove = value;
        }
        public bool ConsumeExtraMove()
        {
            if (_hasExtraMove)
            {
                _hasExtraMove = false;
                return true;
            }
            return false;
        }

        // Bounce: kart bounces off walls instead of stopping
        private bool _bounceMode = false;
        private float _bounceRetention = 0.7f;
        public bool IsBounceMode => _bounceMode;
        public void SetBounceMode(bool enabled, float retention)
        {
            _bounceMode = enabled;
            _bounceRetention = retention;
        }

        /// <summary>Clears the bounce mode (called when the kart's turn ends).</summary>
        public void ClearBounce()
        {
            if (_bounceMode)
            {
                _bounceMode = false;
                _bounceRetention = 0.7f;  // reset to default
                Debug.Log("[Kart] Bounce mode cleared (turn end).");
            }
        }

        /// <summary>Clears the boost state (called when the kart's turn ends).</summary>
        public void ClearBoost()
        {
            if (isBoosting)
            {
                isBoosting = false;
                boostMultiplier = 1f;
                boostEndTime = 0f;
                Debug.Log("[Kart] Boost state cleared (turn end).");
            }
        }

        // Trail Wall: next swipe's trail becomes a barrier
        private bool _trailWallPending = false;
        public bool IsTrailWallPending => _trailWallPending;
        public void SetTrailWallPending(bool value)
        {
            _trailWallPending = value;
        }
        public bool ConsumeTrailWallPending()
        {
            if (_trailWallPending)
            {
                _trailWallPending = false;
                return true;
            }
            return false;
        }

        // --- Trail Wall creation state ---
        // Records the kart's world position at swipe-start so we can build a wall from
        // swipe-start → swipe-end when the kart stops.
        private Vector2 _trailWallStartPos;
        private bool _trailWallStartRecorded = false;
        // Parent Transform for wall GameObjects (set by RaceSceneController).
        private Transform _trailWallParent;
        public void SetTrailWallParent(Transform parent) { _trailWallParent = parent; }

        // Player index of this kart (used for wall creator exclusion + lifetime tracking).
        private int _playerIndex = 0;
        public int PlayerIndex => _playerIndex;
        public void SetPlayerIndex(int idx) { _playerIndex = idx; }

        /// <summary>Fires when a trail wall is created. RaceSceneController subscribes to
        /// register the wall for lifetime tracking.</summary>
        public event System.Action<TrailWall> OnTrailWallCreated;

        /// <summary>
        /// Called from both stop-transition paths (FixedUpdate friction + OnCollisionEnter2D wall).
        /// If TrailWall was pending + we recorded a start position, creates a wall from
        /// swipe-start → current position. Refunds the flag if the wall would be zero-length.
        /// </summary>
        private void TryBuildTrailWall()
        {
            if (!_trailWallStartRecorded) return;
            _trailWallStartRecorded = false;

            // Consume the pending flag — if it wasn't set (e.g., player didn't Use TrailWall),
            // bail out.
            if (!ConsumeTrailWallPending()) return;

            Vector2 endPos = _rb.position;
            float sqrLen = (endPos - _trailWallStartPos).sqrMagnitude;

            // Zero-length wall (< 0.2 units) — refund the flag so the player can try again
            if (sqrLen < 0.04f)
            {
                Debug.LogWarning("[Kart] Trail Wall: zero-length wall (kart didn't move). Refunding.");
                SetTrailWallPending(true);
                return;
            }

            // Create the wall
            Transform parent = _trailWallParent != null ? _trailWallParent : transform.root;
            var creatorCollider = GetComponent<Collider2D>();
            var wall = TrailWall.Create(_trailWallStartPos, endPos, _playerIndex, parent, creatorCollider);

            Debug.Log($"[Kart] Trail Wall created: P{_playerIndex} " +
                      $"({_trailWallStartPos.x:F1},{_trailWallStartPos.y:F1}) → ({endPos.x:F1},{endPos.y:F1}) " +
                      $"len={Mathf.Sqrt(sqrLen):F1}u.");

            // Particle burst at midpoint for visual feedback
            if (JuiceManager.Instance != null)
            {
                Vector2 mid = (_trailWallStartPos + endPos) * 0.5f;
                JuiceManager.Instance.Burst(mid, new Color(1f, 0.42f, 0.79f), 8, 3f, 0.3f);
            }

            // Fire event so RaceSceneController can register the wall for lifetime tracking
            try { OnTrailWallCreated?.Invoke(wall); }
            catch (System.Exception ex) { Debug.LogError($"[Kart] OnTrailWallCreated subscriber threw: {ex.Message}"); }
        }
        // Gravel mode: high friction + reduced swipe impulse
        private bool _inGravel = false;
        private float _gravelFrictionMult = 1f;
        private float _gravelSwipeMult = 1f;
        public bool IsInGravel => _inGravel;

        public void SetGravelMode(bool enabled, float frictionMult, float swipeMult)
        {
            _inGravel = enabled;
            _gravelFrictionMult = frictionMult;
            _gravelSwipeMult = swipeMult;
        }
    }
}

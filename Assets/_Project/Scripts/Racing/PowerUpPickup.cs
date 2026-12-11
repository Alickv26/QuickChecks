using UnityEngine;

namespace QuickChecks.Racing
{
    /// <summary>
    /// Trigger collider placed on the track. When a kart with a PowerUpSystem
    /// drives through, the assigned PowerUpBase ScriptableObject is collected.
    ///
    /// PowerUpPickup is purely a trigger — it doesn't apply effects itself.
    /// The kart's PowerUpSystem handles activation, duration, expiry.
    ///
    /// Spawn behavior:
    ///   - Respawn delay: after collection, the pickup respawns at the same
    ///     position after respawnDelaySec seconds (default 5s).
    ///   - Visual: pickup has a colored sprite (effectColor of the assigned power-up).
    ///   - Maximum 2 active pickups per track at once (per DECISIONS.md spec).
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class PowerUpPickup : MonoBehaviour
    {
        [Header("Power-Up Assignment")]
        [Tooltip("The power-up that this pickup grants when collected. " +
                 "Assign a PowerUpBase asset (e.g., PowerUp_Boost.asset).")]
        public PowerUpBase powerUp;

        [Header("Respawn")]
        [Tooltip("Seconds before this pickup respawns at the same position after collection.")]
        public float respawnDelaySec = 5f;

        [Tooltip("If true, the pickup is collected permanently (no respawn).")]
        public bool oneTimeUse = false;

        [Header("Visual")]
        [Tooltip("If true, the pickup's sprite rotates slowly for visibility.")]
        public bool rotateSprite = true;
        [Tooltip("Rotation speed (degrees/sec) for the visual sprite.")]
        public float rotationSpeed = 60f;

        private Collider2D _collider;
        private SpriteRenderer _spriteRenderer;
        private bool _isCollected = false;
        private float _respawnTimer = 0f;

        public bool IsCollected => _isCollected;

        private void Reset()
        {
            var col = GetComponent<Collider2D>();
            if (col != null) col.isTrigger = true;
        }

        private void Awake()
        {
            _collider = GetComponent<Collider2D>();
            if (_collider != null) _collider.isTrigger = true;
            _spriteRenderer = GetComponent<SpriteRenderer>();

            // Set sprite color to match the power-up's effectColor
            if (powerUp != null && _spriteRenderer != null)
            {
                _spriteRenderer.color = powerUp.effectColor;
            }
        }

        private void Update()
        {
            // Handle respawn timer
            if (_isCollected && !oneTimeUse)
            {
                _respawnTimer -= Time.deltaTime;
                if (_respawnTimer <= 0f)
                {
                    Respawn();
                }
            }

            // Rotate the sprite for visual flair
            if (rotateSprite && !_isCollected && _spriteRenderer != null)
            {
                _spriteRenderer.transform.Rotate(Vector3.forward, rotationSpeed * Time.deltaTime);
            }

            // MANUAL OVERLAP CHECK — fallback for fast-moving karts that skip physics triggers.
            // Even with Continuous collision detection, Unity's physics can miss trigger overlaps
            // when the kart moves via _rb.velocity (which bypasses interpolation for triggers).
            // This check runs every frame and manually checks distance to all karts.
            if (!_isCollected && powerUp != null)
            {
                CheckManualOverlap();
            }
        }

        /// <summary>
        /// Manually checks if any kart is within pickup range. Acts as a fallback for
        /// physics trigger misses on fast-moving karts.
        /// </summary>
        private void CheckManualOverlap()
        {
            // Find all KartControllers in the scene (there are usually only 1-4)
            var karts = FindObjectsOfType<KartController>();
            foreach (var kart in karts)
            {
                if (kart == null) continue;
                float dist = Vector2.Distance(transform.position, kart.transform.position);
                if (dist <= 1.5f)  // Same as the trigger radius (1.2 + some margin)
                {
                    // Simulate the OnTriggerEnter2D flow
                    TryCollect(kart.gameObject);
                    return;
                }
            }
        }

        /// <summary>Called by OnTriggerEnter2D OR CheckManualOverlap when a kart is in range.</summary>
        private void TryCollect(GameObject kartGo)
        {
            if (_isCollected || powerUp == null) return;

            var kart = kartGo.GetComponent<KartController>();
            if (kart == null) return;

            var powerUpSystem = kartGo.GetComponent<PowerUpSystem>();
            if (powerUpSystem == null)
            {
                Debug.LogWarning($"[PowerUpPickup] Kart {kartGo.name} has no PowerUpSystem — pickup ignored.");
                return;
            }

            // Collect! Returns false if inventory is full — in that case, leave the pickup
            // on track (don't hide it, don't play SFX, don't trigger juice) so the player
            // can come back later or it's available to opponents.
            bool collected = powerUpSystem.Collect(powerUp);
            if (!collected)
            {
                Debug.Log($"[PowerUpPickup] Inventory full — pickup '{powerUp.powerUpId}' left on track for {kartGo.name}.");
                return;
            }

            // Play power-up pickup SFX
            if (QuickChecks.Audio.SfxPlayer.Instance != null)
            {
                QuickChecks.Audio.SfxPlayer.Instance.PlayPowerUpPickup();
            }

            // Juice: particle burst in the power-up's color + haptic
            if (JuiceManager.Instance != null)
            {
                JuiceManager.Instance.Burst(transform.position, powerUp.effectColor, 8, 3f, 0.3f);
                JuiceManager.Instance.HapticPickup();
            }

            if (oneTimeUse)
            {
                Destroy(gameObject);
            }
            else
            {
                Collect();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            // Delegate to TryCollect (shared with the manual overlap check)
            TryCollect(other.gameObject);
        }

        private void Collect()
        {
            _isCollected = true;
            _respawnTimer = respawnDelaySec;
            if (_collider != null) _collider.enabled = false;
            if (_spriteRenderer != null) _spriteRenderer.enabled = false;
            Debug.Log($"[PowerUpPickup] Collected '{powerUp.powerUpId}'. Respawns in {respawnDelaySec}s.");
        }

        private void Respawn()
        {
            _isCollected = false;
            if (_collider != null) _collider.enabled = true;
            if (_spriteRenderer != null) _spriteRenderer.enabled = true;
            Debug.Log($"[PowerUpPickup] '{powerUp.powerUpId}' respawned at {transform.position}.");
        }
    }
}

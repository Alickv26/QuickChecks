using UnityEngine;

namespace QuickChecks.Racing.PowerUps
{
    /// <summary>
    /// SLINGSHOT — Speed/utility power-up.
    /// Effect: Pulls kart toward the next checkpoint, +50% velocity.
    ///
    /// HELD + InstantResolve: collected into inventory on pickup. Player taps to use.
    /// Effect resolves immediately in OnUse() — no ticking, no OnExpire.
    ///
    /// Strategy tip: Slingshot is best on long straights where the next checkpoint
    /// is far away. The pull direction is toward the checkpoint, not the spline tangent.
    /// </summary>
    [CreateAssetMenu(menuName = "QuickChecks/Power-Up/Slingshot", fileName = "PowerUp_Slingshot")]
    public class SlingshotPowerUp : PowerUpBase
    {
        public SlingshotPowerUp()
        {
            powerUpId = "slingshot";
            displayName = "Slingshot";
            effectColor = new Color(0.725f, 0.514f, 1f);  // #B983FF purple
            instantUse = false;
            durationSec = 0f;
            useTiming = UseTiming.InstantResolve;
        }

        public override void OnPickup(KartController kart)
        {
            // Pure notification — effect applies in OnUse().
        }

        public override void OnUse(KartController kart)
        {
            if (kart == null) return;

            // Find the next checkpoint (via CheckpointTracker on the kart).
            var tracker = kart.GetComponent<CheckpointTracker>();
            if (tracker == null)
            {
                Debug.LogWarning("[Slingshot] No CheckpointTracker on kart — slingshot has no target.");
                return;
            }

            var checkpoints = FindObjectsOfType<Track.Checkpoint>();
            Track.Checkpoint next = null;
            foreach (var cp in checkpoints)
            {
                if (cp.index == tracker.NextCheckpointIndex)
                {
                    next = cp;
                    break;
                }
            }

            if (next == null)
            {
                Debug.LogWarning($"[Slingshot] No checkpoint found for index {tracker.NextCheckpointIndex}.");
                return;
            }

            Vector2 toCheckpoint = (Vector2)(next.transform.position - kart.transform.position);
            float distance = toCheckpoint.magnitude;
            if (distance < 0.1f)
            {
                Debug.Log("[Slingshot] Already at checkpoint — no effect.");
                return;
            }

            Vector2 currentVel = kart.Velocity;
            float currentSpeed = currentVel.magnitude;
            float newSpeed = Mathf.Max(currentSpeed * 1.5f, kart.Stats.maxSpeed * 0.5f);
            Vector2 newVel = toCheckpoint.normalized * newSpeed;

            kart.ApplySlingshot(newVel);
            Debug.Log($"[Slingshot] Used by {kart.gameObject.name} — pulled toward checkpoint {next.index} at speed {newSpeed:F0}.");
        }
    }
}

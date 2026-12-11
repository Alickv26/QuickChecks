using UnityEngine;

namespace QuickChecks.Racing.PowerUps
{
    /// <summary>
    /// TRAIL WALL — Defensive/Offensive power-up.
    /// Effect: The player's NEXT trail segment becomes a solid wall that other karts
    /// collide with. When the player swipes after using this, a barrier is created along
    /// their path. Other karts that touch it stop dead (golf-feel).
    ///
    /// HELD + InstantResolve: collected into inventory on pickup. Player taps to use.
    /// On Use, sets IsTrailWallPending=true. The next swipe consumes the flag and creates
    /// the wall (wall creation is a separate workstream — TODO).
    /// </summary>
    [CreateAssetMenu(menuName = "QuickChecks/Power-Up/Trail Wall", fileName = "PowerUp_TrailWall")]
    public class TrailWallPowerUp : PowerUpBase
    {
        [Tooltip("How long the trail wall persists after creation (seconds). " +
                 "PLACEHOLDER — intended to be replaced with turn-based expiry when wall " +
                 "creation is implemented.")]
        public float wallDurationSec = 30f;

        public TrailWallPowerUp()
        {
            powerUpId = "trail_wall";
            displayName = "Trail Wall";
            effectColor = new Color(1f, 0.42f, 0.79f);  // hot pink
            instantUse = false;
            durationSec = 0f;
            expiresOnTurnEnd = false;
            useTiming = UseTiming.InstantResolve;
        }

        public override void OnPickup(KartController kart)
        {
            // Pure notification — effect applies in OnUse().
        }

        public override void OnUse(KartController kart)
        {
            if (kart == null) return;
            kart.SetTrailWallPending(true);
            Debug.Log($"[TrailWall] Used by {kart.gameObject.name}. " +
                      "Next swipe will create a wall along the trail path.");
        }

        public override void OnExpire(KartController kart)
        {
            if (kart == null) return;
            kart.SetTrailWallPending(false);
            Debug.Log("[TrailWall] Expired — trail wall pending flag cleared.");
        }
    }
}

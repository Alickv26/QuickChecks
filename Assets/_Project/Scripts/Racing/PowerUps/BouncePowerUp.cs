using UnityEngine;

namespace QuickChecks.Racing.PowerUps
{
    /// <summary>
    /// BOUNCE — Speed/Utility power-up.
    /// Effect: Instead of stopping dead when hitting a wall OR track boundary, the kart
    /// BOUNCES off at a reflected angle, preserving 90% of velocity. Billiard-ball feel.
    ///
    /// HELD + ActiveState: collected into inventory on pickup. Player taps to use.
    /// On Use, arms bounce mode for the rest of the current turn. Expires at turn end.
    /// </summary>
    [CreateAssetMenu(menuName = "QuickChecks/Power-Up/Bounce", fileName = "PowerUp_Bounce")]
    public class BouncePowerUp : PowerUpBase
    {
        [Tooltip("How much velocity is preserved on bounce (0.5 = half speed, 1.0 = full speed). " +
                 "0.9 = billiard-ball feel — most energy preserved, slight loss per bounce.")]
        public float bounceVelocityRetention = 0.9f;

        public BouncePowerUp()
        {
            powerUpId = "bounce";
            displayName = "Bounce";
            effectColor = new Color(0.3f, 0.9f, 0.5f);  // bright green
            instantUse = false;
            durationSec = 0f;
            expiresOnTurnEnd = true;
            useTiming = UseTiming.ActiveState;
        }

        public override void OnPickup(KartController kart)
        {
            // Pure notification — effect applies in OnUse().
        }

        public override void OnUse(KartController kart)
        {
            if (kart == null) return;
            kart.SetBounceMode(true, bounceVelocityRetention);
            Debug.Log($"[Bounce] Used by {kart.gameObject.name} — walls + track limits will bounce " +
                      $"the kart at {bounceVelocityRetention * 100:F0}% velocity until end of turn.");
        }

        public override void OnExpire(KartController kart)
        {
            if (kart == null) return;
            kart.SetBounceMode(false, 0f);
            Debug.Log("[Bounce] Expired (turn end) — kart stops dead on walls again.");
        }
    }
}

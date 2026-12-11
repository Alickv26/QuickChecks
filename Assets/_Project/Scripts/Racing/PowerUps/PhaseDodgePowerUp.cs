using UnityEngine;

namespace QuickChecks.Racing.PowerUps
{
    /// <summary>
    /// PHASE DODGE — Speed/utility power-up.
    /// Effect: Next boundary hit doesn't stop the kart (phases through walls once).
    ///
    /// HELD + ActiveState: collected into inventory on pickup. Player taps to use.
    /// On Use, arms phase dodge flag. Expires when used (wall hit) OR at turn end.
    /// </summary>
    [CreateAssetMenu(menuName = "QuickChecks/Power-Up/Phase Dodge", fileName = "PowerUp_PhaseDodge")]
    public class PhaseDodgePowerUp : PowerUpBase
    {
        public PhaseDodgePowerUp()
        {
            powerUpId = "phase_dodge";
            displayName = "Phase Dodge";
            effectColor = new Color(1f, 0.71f, 0.15f);  // #FFB627 amber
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
            kart.ActivatePhaseDodge();
            Debug.Log($"[PhaseDodge] Used by {kart.gameObject.name}. " +
                      "Next wall collision will be ignored, OR expires at end of turn.");
        }

        public override void OnExpire(KartController kart)
        {
            if (kart != null && kart.IsPhaseDodgeActive)
            {
                kart.DeactivatePhaseDodge();
                Debug.Log("[PhaseDodge] Expired (turn end) — phase dodge was unused, cleared.");
            }
            else
            {
                Debug.Log("[PhaseDodge] Expired (turn end) — phase dodge was already consumed.");
            }
        }
    }
}

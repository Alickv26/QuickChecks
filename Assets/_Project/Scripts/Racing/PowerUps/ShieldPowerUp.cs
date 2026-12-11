using UnityEngine;

namespace QuickChecks.Racing.PowerUps
{
    /// <summary>
    /// SHIELD — Defensive power-up.
    /// Effect: Negates the next offensive power-up effect (relevant in future PvP modes).
    ///
    /// HELD + InstantResolve: collected into inventory on pickup. Player taps to use.
    /// On Use, sets the shield flag. Persists across turns (NOT expiresOnTurnEnd).
    /// In v1 (no offensive power-ups), Shield is a placeholder — flag set, nothing reads it yet.
    /// </summary>
    [CreateAssetMenu(menuName = "QuickChecks/Power-Up/Shield", fileName = "PowerUp_Shield")]
    public class ShieldPowerUp : PowerUpBase
    {
        public ShieldPowerUp()
        {
            powerUpId = "shield";
            displayName = "Shield";
            effectColor = new Color(0.306f, 0.804f, 0.769f);  // #4ECDC4 mint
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
            // v1: Shield doesn't do anything mechanically (no offensive power-ups yet).
            // Future: kart.ShieldActive = true; kart.NegateNextOffensiveEffect()
            Debug.Log($"[Shield] Used by {kart.gameObject.name}. " +
                      "Persists across turns until consumed by an offensive effect. " +
                      "(Note: no offensive power-ups in v1, so shield has no mechanical effect yet.)");
        }

        public override void OnExpire(KartController kart)
        {
            Debug.Log("[Shield] Shield cleared (replaced or race ended).");
        }
    }
}

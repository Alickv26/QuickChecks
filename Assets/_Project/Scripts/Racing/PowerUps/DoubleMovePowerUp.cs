using UnityEngine;

namespace QuickChecks.Racing.PowerUps
{
    /// <summary>
    /// DOUBLE MOVE (2x) — Speed/Utility power-up.
    /// Effect: Player gets ONE additional swipe before the turn switches to the next player.
    ///
    /// HELD + InstantResolve: collected into inventory on pickup. Player taps to use.
    /// On Use, sets HasExtraMove=true. TurnManager checks this flag when the kart stops —
    /// if true, gives an extra swipe instead of switching turns.
    /// </summary>
    [CreateAssetMenu(menuName = "QuickChecks/Power-Up/Double Move", fileName = "PowerUp_DoubleMove")]
    public class DoubleMovePowerUp : PowerUpBase
    {
        public DoubleMovePowerUp()
        {
            powerUpId = "double_move";
            displayName = "2x Move";
            effectColor = new Color(1f, 0.84f, 0f);  // gold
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
            kart.SetExtraMove(true);
            Debug.Log($"[DoubleMove] Used by {kart.gameObject.name}. Next stop gives an extra swipe instead of ending turn.");
        }
    }
}

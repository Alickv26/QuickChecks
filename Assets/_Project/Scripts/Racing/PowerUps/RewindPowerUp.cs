using UnityEngine;

namespace QuickChecks.Racing.PowerUps
{
    /// <summary>
    /// REWIND — Defensive power-up.
    /// Effect: On use, kart rewinds 1 second of position history.
    ///
    /// HELD + InstantResolve: collected into inventory on pickup. Player taps to use.
    /// Effect resolves immediately in OnUse() — teleports kart back ~1 second.
    /// </summary>
    [CreateAssetMenu(menuName = "QuickChecks/Power-Up/Rewind", fileName = "PowerUp_Rewind")]
    public class RewindPowerUp : PowerUpBase
    {
        [Tooltip("How many seconds to rewind when Use() is called.")]
        public float rewindDurationSec = 1f;

        public RewindPowerUp()
        {
            powerUpId = "rewind";
            displayName = "Rewind";
            effectColor = new Color(0.42f, 0.792f, 0.467f);  // #6BCB77 green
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
            kart.Rewind(rewindDurationSec);
            Debug.Log($"[Rewind] Used by {kart.gameObject.name}: rewound {rewindDurationSec}s.");
        }
    }
}

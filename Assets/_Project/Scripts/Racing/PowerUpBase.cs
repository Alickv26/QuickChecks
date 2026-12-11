using UnityEngine;

namespace QuickChecks.Racing
{
    /// <summary>
    /// Abstract base for all power-ups. Subclasses implement specific effects.
    ///
    /// REFACTORED DESIGN (turn-based inventory):
    ///   - ALL power-ups are HELD on pickup (collected into inventory, no auto-activate).
    ///   - Player taps an inventory slot to USE a power-up.
    ///   - OnPickup() is a pure notification (sound, particle, log) — never applies the effect.
    ///   - OnUse() applies the actual effect.
    ///   - useTiming determines whether OnUse arms a ticking active state (ActiveState) or
    ///     resolves immediately (InstantResolve).
    ///
    /// Concrete subclasses (in Scripts/Racing/PowerUps/):
    ///   - BoostPowerUp      (ActiveState, expiresOnTurnEnd — lifts maxSpeed cap for the turn)
    ///   - SlingshotPowerUp  (InstantResolve — replaces velocity toward next checkpoint)
    ///   - PhaseDodgePowerUp (ActiveState, expiresOnTurnEnd — next wall hit phases through)
    ///   - ShieldPowerUp     (InstantResolve — sets flag, persists across turns)
    ///   - RewindPowerUp     (InstantResolve — teleports kart back 1s)
    ///   - MagnetPowerUp     (ActiveState, expiresOnTurnEnd — pulls nearby pickups)
    ///   - BouncePowerUp     (ActiveState, expiresOnTurnEnd — walls bounce the kart)
    ///   - DoubleMovePowerUp (InstantResolve — extra swipe this turn)
    ///   - TrailWallPowerUp  (InstantResolve — next swipe creates a wall)
    /// </summary>
    public abstract class PowerUpBase : ScriptableObject
    {
        [Header("Identity")]
        public string powerUpId;
        public string displayName;
        [Tooltip("Brief one-line effect description shown in the pickup toast. " +
                 "e.g. 'Velocity boosted x1.8 for 1.5s'.")]
        [TextArea(1, 3)]
        public string effectDescription = "";
        public Sprite icon;

        [Header("Visual")]
        [Tooltip("Color used for the pickup sprite on track + UI icon background.")]
        public Color effectColor = Color.white;

        [Header("Behavior")]
        [Tooltip("If true, effect applies immediately on pickup. If false, kart holds it and uses on tap.\n" +
                 "DEPRECATED: after the inventory refactor, ALL power-ups are held (instantUse is " +
                 "ignored by Collect()). Kept for backwards compat with existing .asset files.")]
        public bool instantUse = false;

        [Tooltip("Duration of effect in seconds. 0 = no time-based expiry (turn-based or until-used).")]
        public float durationSec = 0f;

        [Tooltip("If true, this power-up stays active until the kart's turn ends (kart stops moving " +
                 "without an extra move available). When the turn ends, OnExpire() is called. " +
                 "Use this for power-ups that should NOT use a time-based duration in this " +
                 "turn-based game. Examples: Boost, Bounce, Magnet, Phase Dodge.\n\n" +
                 "If false, the power-up uses durationSec for time-based expiry (legacy behavior).")]
        public bool expiresOnTurnEnd = false;

        /// <summary>
        /// Determines how OnUse() is tracked by PowerUpSystem:
        ///   - InstantResolve: effect resolves entirely inside OnUse() — no ticking, no OnExpire.
        ///     Examples: Slingshot (replaces velocity), Rewind (teleports), DoubleMove (sets flag).
        ///   - ActiveState: OnUse() arms a flag/mode that ticks until expiry. PowerUpSystem sets
        ///     _activePowerUp so OnUpdate + OnExpire fire. Examples: Boost, Bounce, Magnet, PhaseDodge.
        /// </summary>
        public enum UseTiming
        {
            InstantResolve,
            ActiveState
        }

        [Tooltip("InstantResolve: effect applies fully in OnUse (e.g. Rewind teleports). " +
                 "ActiveState: OnUse arms a mode that ticks until expiry (e.g. Bounce persists until turn end).")]
        public UseTiming useTiming = UseTiming.InstantResolve;

        /// <summary>
        /// Called when the kart picks up this power-up. REFACTORED: this is now a PURE NOTIFICATION
        /// (sound, particle, log) — never applies the effect. The effect is applied in OnUse().
        /// Required to be abstract so every subclass explicitly acknowledges the pickup moment.
        /// </summary>
        public abstract void OnPickup(KartController kart);

        /// <summary>
        /// Called when the player taps the power-up's inventory slot. THIS applies the actual effect.
        /// For InstantResolve power-ups, the effect resolves entirely here.
        /// For ActiveState power-ups, this arms the flag/mode; PowerUpSystem tracks _activePowerUp
        /// so OnUpdate + OnExpire fire as appropriate.
        /// </summary>
        public virtual void OnUse(KartController kart) { }

        /// <summary>Called every frame while the power-up effect is active (for ticking effects like Magnet).</summary>
        public virtual void OnUpdate(KartController kart, float elapsedSec) { }

        /// <summary>Called when the effect duration expires (cleanup — reset kart state, etc.).</summary>
        public virtual void OnExpire(KartController kart) { }
    }
}

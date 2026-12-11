using System;
using System.Collections.Generic;
using UnityEngine;

namespace QuickChecks.Racing
{
    /// <summary>
    /// Manages the power-up inventory + active effect on a kart.
    ///
    /// REFACTORED DESIGN (turn-based inventory):
    ///   - ALL power-ups are HELD on pickup — Collect() just adds to inventory, never auto-activates.
    ///   - Inventory: List of up to MaxSlots (5) PowerUpBase entries. Persists across turns.
    ///   - Player taps an inventory slot to USE a power-up: Use(slotIndex) → OnUse(kart).
    ///   - Active effect: a separate single slot (_activePowerUp) that ticks (OnUpdate) and
    ///     expires (OnExpire) based on expiresOnTurnEnd or durationSec. Only ONE active
    ///     effect at a time — using a new active-state power-up replaces the current one.
    ///   - A kart can have an active effect AND a full inventory simultaneously.
    /// </summary>
    public class PowerUpSystem : MonoBehaviour
    {
        [SerializeField] private KartController kart;
        [SerializeField] private int maxSlots = 5;

        // --- Inventory (held power-ups, not yet activated) ---
        private readonly List<PowerUpBase> _inventory = new();

        // --- Active effect (currently ticking, e.g. Bounce for this turn) ---
        private PowerUpBase _activePowerUp;
        private float _effectTimer = 0f;        // seconds remaining for time-based expiry (0 = none)
        private float _effectElapsed = 0f;      // seconds since effect started (for OnUpdate)

        // Turn-end detection: track the kart's isStopped state from the previous frame.
        private bool _wasStoppedLastFrame = false;

        // --- Public API ---
        public int MaxSlots => maxSlots;
        public int InventoryCount => _inventory.Count;
        public IReadOnlyList<PowerUpBase> Inventory => _inventory;
        public bool IsInventoryFull => _inventory.Count >= maxSlots;
        public PowerUpBase GetSlot(int index) => (index >= 0 && index < _inventory.Count) ? _inventory[index] : null;

        public PowerUpBase ActivePowerUp => _activePowerUp;
        public bool HasActiveEffect => _effectTimer > 0f || (_activePowerUp != null && _activePowerUp.expiresOnTurnEnd);
        public float EffectTimeRemaining => _effectTimer;

        // --- Events ---
        public event Action<PowerUpBase> OnCollected;       // pickup toast
        public event Action<PowerUpBase> OnEffectStarted;   // visual feedback tint
        public event Action<PowerUpBase> OnEffectExpired;   // visual feedback restore
        public event Action OnInventoryChanged;             // HUD re-render

        private void Update()
        {
            // --- Turn-end expiry check ---
            if (kart != null && _activePowerUp != null && _activePowerUp.expiresOnTurnEnd)
            {
                bool isStoppedNow = kart.IsStopped;
                if (!_wasStoppedLastFrame && isStoppedNow && !kart.HasExtraMove)
                {
                    ExpireActivePowerUp("turn end");
                }
                _wasStoppedLastFrame = isStoppedNow;
            }
            else if (kart != null)
            {
                _wasStoppedLastFrame = kart.IsStopped;
            }

            // --- Effect tick (runs for both time-based and turn-based active power-ups) ---
            if (_activePowerUp != null && kart != null)
            {
                if (_effectTimer > 0f)
                {
                    _effectTimer -= Time.deltaTime;
                    _effectElapsed += Time.deltaTime;
                }
                else if (_activePowerUp.expiresOnTurnEnd)
                {
                    _effectElapsed += Time.deltaTime;
                }

                try { _activePowerUp.OnUpdate(kart, _effectElapsed); }
                catch (Exception ex) { Debug.LogError($"[PowerUpSystem] OnUpdate threw: {ex.Message}"); }

                // Time-based expiry only (turn-based handled above by stop transition)
                if (_effectTimer <= 0f && !_activePowerUp.expiresOnTurnEnd && _effectTimer != 0f)
                {
                    // _effectTimer != 0f guards against the case where timer was never set (turn-based)
                    ExpireActivePowerUp("duration elapsed");
                }
                else if (_effectTimer <= 0f && _activePowerUp.durationSec > 0f && !_activePowerUp.expiresOnTurnEnd)
                {
                    // Had a positive duration that elapsed
                    ExpireActivePowerUp("duration elapsed");
                }
            }
        }

        /// <summary>
        /// Adds the power-up to the inventory. Never auto-activates.
        /// Returns false (and leaves pickup on track) if inventory is full.
        /// </summary>
        public bool Collect(PowerUpBase powerUp)
        {
            if (powerUp == null) return false;
            if (_inventory.Count >= maxSlots)
            {
                Debug.Log($"[PowerUpSystem] Inventory full ({maxSlots}) — pickup ignored on {kart?.gameObject.name}.");
                return false;
            }
            _inventory.Add(powerUp);

            // Fire OnCollected so the UI notifier can show a toast.
            try { OnCollected?.Invoke(powerUp); }
            catch (Exception ex) { Debug.LogError($"[PowerUpSystem] OnCollected subscriber threw: {ex.Message}"); }

            try { OnInventoryChanged?.Invoke(); }
            catch (Exception ex) { Debug.LogError($"[PowerUpSystem] OnInventoryChanged subscriber threw: {ex.Message}"); }

            Debug.Log($"[PowerUpSystem] Collected '{powerUp.powerUpId}' on {kart?.gameObject.name}. Inventory: {_inventory.Count}/{maxSlots}.");
            return true;
        }

        /// <summary>Activates the power-up at the given slot index. Removes from inventory.</summary>
        public void Use(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _inventory.Count)
            {
                Debug.LogWarning($"[PowerUpSystem] Use({slotIndex}) — index out of range (inventory has {_inventory.Count}).");
                return;
            }
            if (kart == null)
            {
                Debug.LogWarning("[PowerUpSystem] Use() called but kart is null.");
                return;
            }

            var powerUp = _inventory[slotIndex];
            _inventory.RemoveAt(slotIndex);

            // Apply the effect via OnUse
            try { powerUp.OnUse(kart); }
            catch (Exception ex) { Debug.LogError($"[PowerUpSystem] OnUse threw: {ex.Message}"); }

            // If this is an ActiveState power-up, set up ticking + expiry tracking
            if (powerUp.useTiming == PowerUpBase.UseTiming.ActiveState)
            {
                // Expire any existing active effect first (replace behavior — only one active at a time)
                if (_activePowerUp != null && HasActiveEffect)
                {
                    try { _activePowerUp.OnExpire(kart); }
                    catch (Exception ex) { Debug.LogError($"[PowerUpSystem] OnExpire (replace) threw: {ex.Message}"); }
                    Debug.Log($"[PowerUpSystem] Replacing active effect '{_activePowerUp.powerUpId}' with '{powerUp.powerUpId}'.");
                }

                _activePowerUp = powerUp;
                _effectTimer = powerUp.expiresOnTurnEnd ? 0f : powerUp.durationSec;
                _effectElapsed = 0f;

                try { OnEffectStarted?.Invoke(powerUp); }
                catch (Exception ex) { Debug.LogError($"[PowerUpSystem] OnEffectStarted subscriber threw: {ex.Message}"); }
            }
            // InstantResolve power-ups: no ticking, no _activePowerUp tracking. Effect already applied in OnUse.

            try { OnInventoryChanged?.Invoke(); }
            catch (Exception ex) { Debug.LogError($"[PowerUpSystem] OnInventoryChanged subscriber threw: {ex.Message}"); }

            Debug.Log($"[PowerUpSystem] Used '{powerUp.powerUpId}' (slot {slotIndex}) on {kart.gameObject.name}. " +
                      (powerUp.useTiming == PowerUpBase.UseTiming.ActiveState ? "(active state)" : "(instant resolve)") +
                      $" Inventory: {_inventory.Count}/{maxSlots}.");
        }

        /// <summary>Convenience overload — finds first matching slot by powerUpId.</summary>
        public void Use(PowerUpBase powerUp)
        {
            if (powerUp == null) return;
            int idx = _inventory.FindIndex(p => p == powerUp);
            if (idx >= 0) Use(idx);
        }

        /// <summary>Legacy single-Use() entry point — uses the first slot.</summary>
        public void Use()
        {
            if (_inventory.Count > 0) Use(0);
        }

        /// <summary>Shared expiry path — calls OnExpire, fires OnEffectExpired event, clears state.</summary>
        private void ExpireActivePowerUp(string reason)
        {
            if (_activePowerUp != null && kart != null)
            {
                try { _activePowerUp.OnExpire(kart); }
                catch (Exception ex) { Debug.LogError($"[PowerUpSystem] OnExpire threw: {ex.Message}"); }
                Debug.Log($"[PowerUpSystem] Effect '{_activePowerUp.powerUpId}' expired on {kart.gameObject.name} ({reason}).");

                try { OnEffectExpired?.Invoke(_activePowerUp); }
                catch (Exception ex) { Debug.LogError($"[PowerUpSystem] OnEffectExpired subscriber threw: {ex.Message}"); }
            }
            _activePowerUp = null;
            _effectTimer = 0f;
            _effectElapsed = 0f;
        }

        /// <summary>Clears all power-up state (used on race reset).</summary>
        public void Clear()
        {
            if (_activePowerUp != null && (_effectTimer > 0f || _activePowerUp.expiresOnTurnEnd) && kart != null)
            {
                try { _activePowerUp.OnExpire(kart); }
                catch (Exception ex) { Debug.LogError($"[PowerUpSystem] OnExpire (Clear) threw: {ex.Message}"); }
            }
            _inventory.Clear();
            _activePowerUp = null;
            _effectTimer = 0f;
            _effectElapsed = 0f;
            try { OnInventoryChanged?.Invoke(); }
            catch (Exception ex) { Debug.LogError($"[PowerUpSystem] OnInventoryChanged (Clear) threw: {ex.Message}"); }
        }
    }
}

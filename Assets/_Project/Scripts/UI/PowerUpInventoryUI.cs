using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using QuickChecks.Racing;

namespace QuickChecks.UI
{
    /// <summary>
    /// In-race power-up inventory UI. Renders a horizontal row of tappable slot icons at the
    /// bottom-center of the screen. Each filled slot shows the power-up's effectColor.
    /// Tapping a filled slot calls powerUpSystem.Use(slotIndex).
    ///
    /// Also shows the currently active effect (if any) above the slot row.
    ///
    /// Built + wired in RaceSceneController.BuildHUD(). Subscribes to PowerUpSystem events:
    ///   - OnInventoryChanged → re-render slots
    ///   - OnEffectStarted / OnEffectExpired → update active-effect indicator
    /// </summary>
    public class PowerUpInventoryUI : MonoBehaviour
    {
        [Header("References (wired by RaceSceneController)")]
        [SerializeField] private PowerUpSystem powerUpSystem;
        [SerializeField] private Transform slotContainer;          // HorizontalLayoutGroup parent
        [SerializeField] private TMP_Text activeEffectLabel;       // Shows "Active: BOUNCE" etc.

        [Header("Slot Visual")]
        [SerializeField] private float slotSize = 90f;
        [SerializeField] private float slotSpacing = 12f;
        [SerializeField] private Color emptySlotColor = new Color(0.05f, 0.08f, 0.08f, 0.6f);
        [SerializeField] private Color activeSlotBorderColor = new Color(1f, 0.82f, 0.4f, 1f);

        // Cached slot UI elements (one per max-slots)
        private readonly List<GameObject> _slotObjects = new();
        private readonly List<Image> _slotImages = new();
        private readonly List<Button> _slotButtons = new();

        // Track which slot's power-up is currently the active effect (for highlight)
        private int _activeSlotIndex = -1;

        private bool _isBuilt = false;

        private void Start()
        {
            if (powerUpSystem == null)
            {
                Debug.LogWarning("[PowerUpInventoryUI] powerUpSystem not wired — UI will be inactive.");
                return;
            }

            BuildSlots();
            Subscribe();
            Refresh();
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        private void Subscribe()
        {
            if (powerUpSystem == null) return;
            powerUpSystem.OnInventoryChanged += OnInventoryChanged;
            powerUpSystem.OnEffectStarted += OnEffectStarted;
            powerUpSystem.OnEffectExpired += OnEffectExpired;
        }

        private void Unsubscribe()
        {
            if (powerUpSystem == null) return;
            powerUpSystem.OnInventoryChanged -= OnInventoryChanged;
            powerUpSystem.OnEffectStarted -= OnEffectStarted;
            powerUpSystem.OnEffectExpired -= OnEffectExpired;
        }

        private void BuildSlots()
        {
            if (slotContainer == null || powerUpSystem == null) return;
            if (_isBuilt) return;

            int maxSlots = powerUpSystem.MaxSlots;
            for (int i = 0; i < maxSlots; i++)
            {
                var slot = CreateSlot(i);
                slot.transform.SetParent(slotContainer, false);
                _slotObjects.Add(slot);
                _slotImages.Add(slot.GetComponent<Image>());
                _slotButtons.Add(slot.GetComponent<Button>());
            }
            _isBuilt = true;
        }

        private GameObject CreateSlot(int index)
        {
            var go = new GameObject($"PowerUpSlot_{index}");
            go.AddComponent<RectTransform>();

            // Background image (the slot itself is the button)
            var img = go.AddComponent<Image>();
            img.color = emptySlotColor;
            img.raycastTarget = true;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;

            // Size the slot
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(slotSize, slotSize);

            // Label (power-up name, hidden when empty)
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(go.transform, false);
            var label = labelGo.AddComponent<TextMeshProUGUI>();
            label.text = "";
            label.fontSize = 18;
            label.alignment = TextAlignmentOptions.Center;
            label.color = new Color(0.055f, 0.078f, 0.078f);  // dark text on colored bg
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            var labelR = labelGo.GetComponent<RectTransform>();
            labelR.anchorMin = Vector2.zero; labelR.anchorMax = Vector2.one;
            labelR.pivot = new Vector2(0.5f, 0.5f);
            labelR.offsetMin = Vector2.zero; labelR.offsetMax = Vector2.zero;

            // Wire button click → Use this slot
            int capturedIndex = index;  // capture for closure
            btn.onClick.AddListener(() =>
            {
                if (powerUpSystem == null) return;
                if (QuickChecks.Audio.SfxPlayer.Instance != null)
                    QuickChecks.Audio.SfxPlayer.Instance.PlayMenuClick();
                powerUpSystem.Use(capturedIndex);
            });

            return go;
        }

        // =====================================================================
        // Event handlers
        // =====================================================================

        private void OnInventoryChanged()
        {
            Refresh();
        }

        private void OnEffectStarted(Racing.PowerUpBase powerUp)
        {
            RefreshActiveEffect();
        }

        private void OnEffectExpired(Racing.PowerUpBase powerUp)
        {
            RefreshActiveEffect();
        }

        // =====================================================================
        // Rendering
        // =====================================================================

        private void Refresh()
        {
            if (!_isBuilt || powerUpSystem == null) return;

            var inventory = powerUpSystem.Inventory;
            int maxSlots = powerUpSystem.MaxSlots;

            for (int i = 0; i < maxSlots; i++)
            {
                if (i >= _slotObjects.Count) break;

                var img = _slotImages[i];
                var btn = _slotButtons[i];
                var label = _slotObjects[i].GetComponentInChildren<TextMeshProUGUI>();

                if (i < inventory.Count)
                {
                    var pu = inventory[i];
                    // Filled slot — show power-up color
                    img.color = pu.effectColor;
                    btn.interactable = true;
                    if (label != null)
                    {
                        // Use short abbreviation instead of truncation (was Substring(0,6) —
                        // "Trail Wall" became "Trail " with trailing space, "PhaseDodge" became "PhaseD")
                        label.text = GetPowerUpAbbreviation(pu.powerUpId);
                        label.gameObject.SetActive(true);
                    }
                    // Apply rounded corners + shadow for visual polish
                    Phase2UiPalette.ApplyRounded(img);
                    Phase2UiPalette.AddShadow(_slotObjects[i]);
                }
                else
                {
                    // Empty slot
                    img.color = emptySlotColor;
                    btn.interactable = false;
                    if (label != null) label.gameObject.SetActive(false);
                    // Apply rounded to empty slots too for consistent look
                    Phase2UiPalette.ApplyRounded(img);
                }
            }

            RefreshActiveEffect();
        }

        private void RefreshActiveEffect()
        {
            if (activeEffectLabel == null || powerUpSystem == null) return;

            if (powerUpSystem.HasActiveEffect && powerUpSystem.ActivePowerUp != null)
            {
                activeEffectLabel.text = $"ACTIVE: {powerUpSystem.ActivePowerUp.displayName.ToUpper()}";
                activeEffectLabel.color = powerUpSystem.ActivePowerUp.effectColor;
                activeEffectLabel.gameObject.SetActive(true);
            }
            else
            {
                activeEffectLabel.gameObject.SetActive(false);
            }
        }

        /// <summary>Short abbreviation for each power-up — fits in a 90x90 slot without truncation.</summary>
        private static string GetPowerUpAbbreviation(string powerUpId)
        {
            return powerUpId switch
            {
                "boost"       => "BOOST",
                "shield"      => "SHIELD",
                "magnet"      => "MAGNET",
                "double_move" => "2X",
                "trail_wall"  => "WALL",
                "bounce"      => "BOUNCE",
                "slingshot"   => "SLING",
                "phase_dodge" => "PHASE",
                "rewind"      => "REWIND",
                _ => powerUpId.Length > 6 ? powerUpId.Substring(0, 6).ToUpperInvariant() : powerUpId.ToUpperInvariant()
            };
        }
    }
}

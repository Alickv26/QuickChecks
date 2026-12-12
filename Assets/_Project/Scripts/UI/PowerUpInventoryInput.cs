using UnityEngine;
using QuickChecks.Racing;

namespace QuickChecks.UI
{
    /// <summary>
    /// Keyboard input for the power-up inventory. Press 1-5 to use the power-up in that slot.
    /// Desktop testing convenience — mobile uses the on-screen tappable slots (PowerUpInventoryUI).
    ///
    /// Attached to the kart GameObject alongside PowerUpSystem.
    /// </summary>
    public class PowerUpInventoryInput : MonoBehaviour
    {
        [SerializeField] private PowerUpSystem powerUpSystem;

        private void Update()
        {
            if (powerUpSystem == null) return;

            // Number keys 1-5 → Use slot 0-4
            // Use UnityEngine.Input explicitly because there's a QuickChecks.Input namespace
            // that would otherwise shadow the global Input class.
            if (UnityEngine.Input.GetKeyDown(KeyCode.Alpha1)) powerUpSystem.Use(0);
            else if (UnityEngine.Input.GetKeyDown(KeyCode.Alpha2)) powerUpSystem.Use(1);
            else if (UnityEngine.Input.GetKeyDown(KeyCode.Alpha3)) powerUpSystem.Use(2);
            else if (UnityEngine.Input.GetKeyDown(KeyCode.Alpha4)) powerUpSystem.Use(3);
            else if (UnityEngine.Input.GetKeyDown(KeyCode.Alpha5)) powerUpSystem.Use(4);
        }
    }
}

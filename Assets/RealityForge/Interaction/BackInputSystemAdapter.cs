using RealityForge.Core;
using UnityEngine.InputSystem;

namespace RealityForge.Interaction
{
    /// <summary>
    /// Reads the system back action through the Input System. The Android back button and back gesture
    /// arrive as the Escape key, so the same code works on the phone and in the editor.
    /// </summary>
    public sealed class BackInputSystemAdapter : IBackInput
    {
        public bool WasPressedThisFrame()
        {
            var keyboard = Keyboard.current;
            return keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
        }
    }
}

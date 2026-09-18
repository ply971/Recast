namespace RealityForge.Core
{
    /// <summary>
    /// The system back action (Android back button or gesture, Escape in the editor).
    /// Abstracted so the app flow never depends on a specific input source or platform.
    /// </summary>
    public interface IBackInput
    {
        bool WasPressedThisFrame();
    }
}

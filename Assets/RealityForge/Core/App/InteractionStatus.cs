namespace RealityForge.Core
{
    /// <summary>What the settings screen and the debug overlay may know about input, without depending on the input layer.</summary>
    public interface IInteractionStatus
    {
        /// <summary>False when no hand pose provider works on this device. The setting is then greyed out.</summary>
        bool HandTrackingSupported { get; }

        /// <summary>Short human-readable state, for example "touch", "hand tracking 0.82" or "hand grab".</summary>
        string Describe();
    }
}

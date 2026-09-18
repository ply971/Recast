using System;

namespace RealityForge.Core
{
    /// <summary>
    /// Loads and unloads mode content. The Unity implementation swaps additive scenes.
    /// Tests use a mock so the flow can be exercised without scenes.
    /// A completion callback may fire synchronously or on a later frame.
    /// </summary>
    public interface IModeLoader
    {
        event Action<GameMode> Loaded;
        event Action<GameMode, string> Failed;

        /// <summary>Unloads whatever is showing and loads the given mode. Fires Loaded or Failed.</summary>
        void LoadMode(GameMode mode);

        /// <summary>Unloads the current mode and shows the main menu.</summary>
        void LoadMenu();
    }
}

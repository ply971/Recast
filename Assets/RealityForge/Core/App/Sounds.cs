namespace RealityForge.Core
{
    /// <summary>The game's sound effects (S7-T04). Every one is generated in code; there are no audio files.</summary>
    public enum SoundId
    {
        Tap,
        Place,
        MarkerFound,
        MarkerLost,
        Fire,
        Hit,
        Win,
        Lose,
    }

    /// <summary>Plays a sound effect. Registered by the app root; absent in tests and tools.</summary>
    public interface ISoundPlayer
    {
        void Play(SoundId id);
    }

    /// <summary>Shortcut for callers that do not care whether a sound player exists.</summary>
    public static class Sounds
    {
        public static void Play(SoundId id)
        {
            if (Services.Current.TryGet(out ISoundPlayer player)) player.Play(id);
        }
    }
}

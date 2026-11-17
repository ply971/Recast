namespace RealityForge.Gameplay.Defense
{
    /// <summary>How reading the Defense progress file went.</summary>
    public enum ProgressLoadStatus
    {
        /// <summary>Not read yet.</summary>
        NotLoaded,

        Ok,

        /// <summary>No file yet: a fresh install. Records start at zero.</summary>
        Empty,

        /// <summary>The file was damaged. Records start at zero and the damaged file is kept beside the new one.</summary>
        Corrupt,

        /// <summary>A newer app wrote the file. It is left untouched and nothing is saved over it.</summary>
        NewerVersion,

        /// <summary>The file exists but could not be read. Records start at zero for this session.</summary>
        ReadFailed,
    }
}

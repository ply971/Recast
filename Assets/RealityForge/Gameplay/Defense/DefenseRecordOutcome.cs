namespace RealityForge.Gameplay.Defense
{
    /// <summary>What recording a finished session did to the local records.</summary>
    public struct DefenseRecordOutcome
    {
        public bool NewBestWave;
        public bool NewBestScore;

        /// <summary>The file was written. False when saving failed or a newer app's file is protected.</summary>
        public bool Saved;
    }
}

namespace RealityForge.Gameplay.TinyWorld
{
    /// <summary>Speed and size of the robot relative to the table. Data, so a level can change it without code.</summary>
    [System.Serializable]
    public sealed class RobotTuning
    {
        /// <summary>Uniform scale of the robot model. 1 is about 11 cm tall and 5 cm wide.</summary>
        public float Scale = 1f;

        /// <summary>Walking speed in meters per second.</summary>
        public float Speed = 0.08f;

        /// <summary>Turning speed in degrees per second.</summary>
        public float TurnSpeed = 360f;

        /// <summary>The goal counts as reached within this distance, in meters.</summary>
        public float ArriveRadius = 0.02f;

        /// <summary>Paths are recomputed at most this often while obstacles keep moving, in seconds.</summary>
        public float MinRepathInterval = 0.25f;

        /// <summary>How far the robot searches for free space when an obstacle appears under it, in meters.</summary>
        public float PushOutRadius = 0.2f;

        /// <summary>How long the goal animation plays, in seconds.</summary>
        public float ArriveSeconds = 1.2f;
    }
}
